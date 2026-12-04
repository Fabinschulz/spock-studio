using System.IO.Pipelines;
using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;
using ModelContextProtocol.Protocol;

namespace Mariliz.Application.Tests;

// Resources MCP: pacote bootstrap anexável + invalidação por contextVersion (notifications/resources/list_changed).
public sealed class McpContextResourcesTests : IDisposable
{
    private const string StableId = "spk-01M7GTEK00ABCDEFGHJKMNPQRS";
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly MemoryAudit _audit = new();
    private readonly FakeClock _clock = new() { UtcNow = new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero) };

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private ContextEngine Engine(WorkspaceAuthorizer workspace) =>
        new(workspace, new HarnessStatusService(workspace, new TestFilesFactory(), _clock),
            new FileTechnologyProfileStore(_project.DataDir), new TiktokenTokenizers(), _clock, deliveries: new FileContextDeliveryStore(_project.DataDir));

    private McpContextResources Catalog() =>
        new(Workspace, Engine, _project.Root, McpScope.For(_project.Root));

    private McpServer Server(IMcpResources? resources = null) => new(
        "1.2.3",
        new ProjectContextTools(Workspace, new TestFilesFactory(), _clock, new FileTechnologyProfileStore(_project.DataDir),
            new FileDecisionStore(_project.DataDir), _project.Root, McpScope.For(_project.Root), audit: _audit, context: Engine).Tools(),
        _audit,
        resources: resources ?? Catalog(),
        watchInterval: TimeSpan.FromMilliseconds(30));

    private string Authorize()
    {
        _project.Write("spock.yaml", $"schema: 1\nproject:\n  id: {StableId}\n  name: loja\nimplementationModel: mariliz\naiEnvironment: claude-code\n");
        return Workspace().Authorize(_project.Root).Project!.ProjectId;
    }

    [Fact]
    public void Initialize_anuncia_resources_com_listChanged()
    {
        var hello = McpWire.Exchange(Server(), McpWire.Initialize())[0]["result"]!;

        Assert.True(hello["capabilities"]!["resources"]!["listChanged"]!.GetValue<bool>());
        Assert.Contains("spock://project/", hello["instructions"]!.GetValue<string>());
    }

    [Fact]
    public void Sem_resources_o_initialize_nao_anuncia_a_capacidade()
    {
        var hello = McpWire.Exchange(new McpServer("1.2.3", [new McpTool(
            new McpToolInfo("list_projects", "x", "x", new JsonObject { ["type"] = "object", ["properties"] = new JsonObject(), ["additionalProperties"] = false }),
            _ => "ok")]), McpWire.Initialize())[0]["result"]!;

        Assert.True(hello["capabilities"]!["resources"] is null);
    }

    [Fact]
    public void Lista_e_le_o_contexto_do_projeto_com_contextVersion_na_trilha()
    {
        var projectId = Authorize();
        var uri = McpContextResources.UriFor(projectId);
        var server = Server();

        var listed = McpWire.Exchange(server, McpWire.Initialize(client: "cursor"), McpWire.Initialized,
            McpWire.Request(1, "resources/list"))[^1]["result"]!["resources"]!.AsArray();
        Assert.Contains(listed, item => item!["uri"]!.GetValue<string>() == uri);
        Assert.False(string.IsNullOrWhiteSpace(listed.First(item => item!["uri"]!.GetValue<string>() == uri)!["_meta"]?["contextVersion"]?.GetValue<string>()));
        // PB-5: listar só pergunta a versão; nada foi entregue ainda.
        var deliveries = new FileContextDeliveryStore(_project.DataDir);
        Assert.Empty(deliveries.List(projectId));

        var read = McpWire.Exchange(server, McpWire.Initialize(client: "cursor"), McpWire.Initialized,
            McpWire.Request(2, "resources/read", new JsonObject { ["uri"] = uri }))[^1]["result"]!;
        var text = read["contents"]![0]!["text"]!.GetValue<string>();
        var version = read["contents"]![0]!["_meta"]!["contextVersion"]!.GetValue<string>();
        Assert.StartsWith("# Contexto do projeto", text);
        Assert.StartsWith("ctx-", version);

        var entry = _audit.Entries.Last(item => item.Detail.Contains(uri, StringComparison.Ordinal));
        Assert.Equal(ProjectContextTools.ReadAction, entry.Action);
        Assert.Contains(version, entry.Detail);
        Assert.Contains("cursor", entry.Detail);
        Assert.Contains("durationMs", entry.Detail);
        var delivery = Assert.Single(deliveries.List(projectId));
        Assert.Equal((new ContextDestination(ContextChannels.McpResource), version), (delivery.Destination, delivery.ContextVersion));
    }

    [Fact]
    public void Uri_desconhecida_volta_erro_de_protocolo()
    {
        Authorize();
        var reply = McpWire.Exchange(Server(), McpWire.Initialize(), McpWire.Initialized,
            McpWire.Request(1, "resources/read", new JsonObject { ["uri"] = "spock://project/p-x/profile" }))[^1];

        Assert.Equal(-32602, reply["error"]!["code"]!.GetValue<int>());
        Assert.Contains(McpErrorCodes.InvalidArgument, reply["error"]!["message"]!.GetValue<string>());
    }

    [Fact]
    public async Task Avisa_a_IDE_quando_o_contextVersion_muda()
    {
        var live = new FakeResources
        {
            Items =
            [
                new Resource
                {
                    Uri = "spock://project/p-a/context", Name = "context", MimeType = "text/plain",
                    Meta = new JsonObject { ["contextVersion"] = "ctx-1" }
                }
            ],
            Sign = "spock://project/p-a/context@ctx-1"
        };
        await using var session = new ResourceSession(new McpServer("1.2.3",
            [new McpTool(new McpToolInfo("list_projects", "x", "x", new JsonObject { ["type"] = "object", ["properties"] = new JsonObject(), ["additionalProperties"] = false }), _ => "ok")],
            resources: live, watchInterval: TimeSpan.FromMilliseconds(30)));
        await session.OpenAsync();
        await session.RequestAsync(McpWire.Request(1, "resources/list"), 1);

        Assert.Null(await session.NextAsync(TimeSpan.FromMilliseconds(400)));

        live.Sign = "spock://project/p-a/context@ctx-2";
        live.Items =
        [
            new Resource
            {
                Uri = "spock://project/p-a/context", Name = "context", MimeType = "text/plain",
                Meta = new JsonObject { ["contextVersion"] = "ctx-2" }
            }
        ];
        var notice = await session.NextAsync(TimeSpan.FromSeconds(8));
        Assert.Equal("notifications/resources/list_changed", notice?["method"]?.GetValue<string>());
        Assert.False(notice!.ContainsKey("id"));
    }

    private sealed class FakeResources : IMcpResources
    {
        public IReadOnlyList<Resource> Items { get; set; } = [];
        public string Sign { get; set; } = "";

        public IReadOnlyList<Resource> List() => Items;
        public string Signature() => Sign;
        public Task<McpResourceRead> ReadAsync(string? uri, CancellationToken ct) =>
            Task.FromResult(new McpResourceRead("p-a", "ctx-1", new ReadResourceResult
            {
                Contents = [new TextResourceContents { Uri = uri ?? "", MimeType = "text/plain", Text = "ok" }]
            }));
    }

    private sealed class ResourceSession : IAsyncDisposable
    {
        private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
        private readonly Pipe _toServer = new();
        private readonly Pipe _fromServer = new();
        private readonly CancellationTokenSource _stop = new(Wait * 3);
        private readonly Task _running;
        private readonly StreamReader _reader;
        private Task<string?>? _pending;

        public ResourceSession(McpServer server)
        {
            _running = server.RunAsync(_toServer.Reader.AsStream(), _fromServer.Writer.AsStream(), _stop.Token);
            _reader = new StreamReader(_fromServer.Reader.AsStream(), Encoding.UTF8);
        }

        public async Task OpenAsync()
        {
            await RequestAsync(McpWire.Initialize(id: 0), 0);
            await SendAsync(McpWire.Initialized);
        }

        public async Task<JsonObject> RequestAsync(string line, int id)
        {
            await SendAsync(line);
            while (await NextAsync(Wait) is { } message)
                if (message["id"]?.GetValue<int>() == id) return message;
            throw new InvalidOperationException("O servidor não respondeu.");
        }

        public async Task SendAsync(string line)
        {
            var input = _toServer.Writer.AsStream();
            await input.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), _stop.Token);
            await input.FlushAsync(_stop.Token);
        }

        public async Task<JsonObject?> NextAsync(TimeSpan timeout)
        {
            _pending ??= _reader.ReadLineAsync(_stop.Token).AsTask();
            if (await Task.WhenAny(_pending, Task.Delay(timeout)) != _pending) return null;
            var line = await _pending;
            _pending = null;
            return line is null ? null : JsonNode.Parse(line)!.AsObject();
        }

        public async ValueTask DisposeAsync()
        {
            await _toServer.Writer.CompleteAsync();
            await _stop.CancelAsync();
            try { await _running; } catch (OperationCanceledException) { }
        }
    }
}
