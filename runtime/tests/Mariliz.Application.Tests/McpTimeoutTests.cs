using System.Diagnostics;
using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Iac;
using Mariliz.Application.Integrations;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure.Mcp;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// R7 da auditoria de integração: spock_context_bootstrap com foco falhou na primeira chamada com "An error occurred invoking", sem [CODE].
// A causa: o tempo do HttpClient do runtime de IA estoura como cancelamento, e nenhuma camada o traduzia.
public sealed class McpTimeoutTests : IDisposable
{
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly MemoryAudit _audit = new();
    private readonly FakeClock _clock = new() { UtcNow = new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero) };

    // Servidor de mentira: /health responde, a busca só responde depois de bem mais que os 10 s do cliente.
    private const string SlowServer = """
        import sys, time
        from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

        port = int(sys.argv[sys.argv.index("--port") + 1])

        class Handler(BaseHTTPRequestHandler):
            def do_GET(self):
                self.send_response(200)
                self.send_header("Content-Length", "2")
                self.end_headers()
                self.wfile.write(b"ok")

            def do_POST(self):
                time.sleep(60)
                self.send_response(200)
                self.send_header("Content-Length", "2")
                self.end_headers()
                self.wfile.write(b"{}")

            def log_message(self, *args):
                pass

        ThreadingHTTPServer(("127.0.0.1", port), Handler).serve_forever()
        """;

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private static JsonObject Call(McpServer server, string tool, JsonObject arguments) =>
        McpWire.Exchange(server, McpWire.Initialize(client: "claude-code"), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments }))[^1];

    [Fact]
    public void Tempo_que_estoura_dentro_de_uma_leitura_vira_erro_com_codigo_e_nao_erro_generico_do_SDK()
    {
        var info = new McpToolInfo("lenta", "Lenta", "Leitura que estoura o tempo.", new JsonObject { ["type"] = "object", ["additionalProperties"] = false });
        var server = new McpServer("1.2.3", [new McpTool(info, (McpCall _) => throw new TaskCanceledException("HttpClient.Timeout"))]);

        var reply = Call(server, "lenta", new JsonObject());

        Assert.Null(reply["error"]);
        var result = reply["result"]!;
        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.StartsWith("[TIMEOUT]", result["content"]![0]!["text"]!.GetValue<string>());
        Assert.Equal("TIMEOUT", result["_meta"]![McpDispatcher.ErrorCodeMeta]!.GetValue<string>());
    }

    [Fact]
    public void Primeira_chamada_do_contexto_com_foco_cujo_indice_estoura_o_tempo_devolve_TIMEOUT()
    {
        _project.Write("src/Orders/OrderService.cs", "public class OrderService {}\n");
        Workspace().Authorize(_project.Root);
        using var composition = new EngineComposition(_project.DataDir, _clock, _audit, new SystemProcessRunner(), IacDistributionPolicy.Unrestricted);
        var files = new TestFilesFactory();
        var hub = new IntegrationHub(new FileIntegrationStore(_project.DataDir), new FileSyncedDataStore(_project.DataDir), new MemoryVault(), new ConnectorRegistry([]),
            Workspace(), _clock, _audit);
        var search = new TimingOutSearch();
        var server = new McpServer("1.2.3", new ProjectContextTools(Workspace, files, _clock, new FileTechnologyProfileStore(_project.DataDir),
            new FileDecisionStore(_project.DataDir), _project.Root, McpScope.For(_project.Root), search, _project.DataDir, _audit,
            context: workspace => new ContextEngine(workspace, new HarnessStatusService(workspace, files, _clock), new FileTechnologyProfileStore(_project.DataDir),
                new TiktokenTokenizers(), _clock, sources: composition.ContextSources(workspace, hub, search, files))).Tools());

        var result = Call(server, ContextBootstrapTool.Name, new JsonObject { ["intent"] = "development", ["focus"] = "src/Orders/OrderService.cs" })["result"]!;

        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.StartsWith("[TIMEOUT]", result["content"]![0]!["text"]!.GetValue<string>());
    }

    [Fact]
    public async Task Busca_que_passa_dos_10_s_do_cliente_do_runtime_vira_AI_RUNTIME_UNAVAILABLE_e_nao_cancelamento()
    {
        var script = Path.Combine(_project.DataDir, "slow.py");
        File.WriteAllText(script, SlowServer);
        var python = PythonRuntimeLayout.Candidates(AppContext.BaseDirectory, null, null, Environment.GetEnvironmentVariable("PATH")).First();
        var runtime = new LoopbackAiRuntime(scriptPath: script, pythonPath: python);
        try
        {
            var watch = Stopwatch.StartNew();

            var failure = await Assert.ThrowsAsync<EngineException>(() => runtime.SearchKnowledgeAsync(new JsonObject { ["query"] = "x" }, CancellationToken.None));

            Assert.Equal("AI_RUNTIME_UNAVAILABLE", failure.Code);
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), $"esperou {watch.Elapsed.TotalSeconds:F1}s");
        }
        finally
        {
            await runtime.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Cancelamento_pedido_pelo_chamador_continua_sendo_cancelamento()
    {
        var script = Path.Combine(_project.DataDir, "slow.py");
        File.WriteAllText(script, SlowServer);
        var python = PythonRuntimeLayout.Candidates(AppContext.BaseDirectory, null, null, Environment.GetEnvironmentVariable("PATH")).First();
        var runtime = new LoopbackAiRuntime(scriptPath: script, pythonPath: python);
        try
        {
            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(3));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runtime.SearchKnowledgeAsync(new JsonObject { ["query"] = "x" }, cancel.Token));
        }
        finally
        {
            await runtime.ShutdownAsync();
        }
    }

    private sealed class TimingOutSearch : IKnowledgeSearchRuntime
    {
        public Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct) =>
            throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout of 10 seconds elapsing.");
    }
}
