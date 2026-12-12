using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Mcp;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

public sealed class McpPromptBriefTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private const string Frete = "public class Frete\n{\n    // calculo de frete do carrinho\n}\n";
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly MemoryAudit _audit = new();

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private string Authorize() => Workspace().Authorize(_project.Root).Project!.ProjectId;

    private McpServer Server(IKnowledgeSearchRuntime? search) => new("1.2.3", new ProjectContextTools(
        Workspace, new TestFilesFactory(), new FakeClock { UtcNow = Now }, new FileTechnologyProfileStore(_project.DataDir),
        new FileDecisionStore(_project.DataDir), _project.Root, McpScope.For(_project.Root), search, _project.DataDir, _audit).Tools());

    private static JsonObject Call(McpServer server, JsonObject arguments, string client = "cursor") =>
        McpWire.Exchange(server, McpWire.Initialize(client: client), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = PromptBriefTool.Name, ["arguments"] = arguments }))[^1]["result"]!.AsObject();

    private static JsonObject Hit(string path, string hash, string body, int line = 1, string heading = "") =>
        new() { ["filePath"] = path, ["hash"] = hash, ["heading"] = heading, ["startLine"] = line, ["kind"] = "code", ["body"] = body };

    [Fact]
    public void Esta_no_catalogo_fix_com_schema_de_contrato()
    {
        Assert.Contains(PromptBriefTool.Name, McpCatalog.Fixed.Select(info => info.Name));
        Assert.Equal("object", PromptBriefTool.Info.OutputSchema!["type"]!.GetValue<string>());
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("mcp", "spock_prompt_brief.output.schema.json"),
            PromptBriefTool.Structured(PromptBriefComposer.Compose("p-1", "loja", "pedido", new IndexSearchResult(true, 0, [], 0)))));
    }

    [Fact]
    public void Devolve_original_inalterado_evidencia_e_trilha_sem_o_pedido()
    {
        var projectId = Authorize();
        _project.Write("src/Frete.cs", Frete);
        var request = "melhorar o calculo de frete urgente";
        var result = Call(Server(new FakeSearch(Hit("src/Frete.cs", Hashing.Sha256(Frete), Frete, 3, "Frete"))),
            new JsonObject { ["request"] = request, ["limit"] = 3 });

        Assert.False(result["isError"]!.GetValue<bool>());
        var structured = result["structuredContent"]!;
        Assert.Equal(request, structured["originalText"]!.GetValue<string>());
        Assert.Equal(projectId, structured["projectId"]!.GetValue<string>());
        Assert.Contains("Pedido original", structured["clarifiedBrief"]!.GetValue<string>());
        var evidence = Assert.Single(structured["evidence"]!.AsArray())!;
        Assert.Equal("src/Frete.cs", evidence["path"]!.GetValue<string>());
        Assert.Equal(3, evidence["startLine"]!.GetValue<int>());
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("mcp", "spock_prompt_brief.output.schema.json"), structured), structured.ToJsonString());

        var (action, detail) = Assert.Single(_audit.Entries);
        Assert.Equal(ProjectContextTools.ReadAction, action);
        Assert.Contains("src/Frete.cs", detail);
        Assert.Contains("cursor", detail);
        Assert.DoesNotContain("urgente", detail);
        Assert.DoesNotContain(request, detail);
    }

    [Fact]
    public void Sem_match_nao_inventa_evidencia()
    {
        Authorize();
        var structured = Call(Server(new FakeSearch()), new JsonObject { ["request"] = "xyzzy inexistente" })["structuredContent"]!;
        Assert.Empty(structured["evidence"]!.AsArray());
        Assert.Contains(structured["limitations"]!.AsArray(), item => item!.GetValue<string>().Contains("Nada no índice", StringComparison.Ordinal));
    }

    [Fact]
    public void Saida_mcp_nao_expoe_estado_de_modelo()
    {
        Authorize();
        _project.Write("src/Frete.cs", Frete);
        var structured = Call(Server(new FakeSearch(Hit("src/Frete.cs", Hashing.Sha256(Frete), Frete, 3, "Frete"))),
            new JsonObject { ["request"] = "melhorar frete" })["structuredContent"]!.AsObject();

        Assert.False(structured.ContainsKey("modelState"));
        Assert.False(structured.ContainsKey("modelReading"));
        Assert.False(structured.ContainsKey("modelFailureCode"));
        Assert.False(structured.ContainsKey("claims"));
        Assert.False(structured.ContainsKey("openQuestions"));
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("mcp", "spock_prompt_brief.output.schema.json"), structured));
    }


    private sealed class FakeSearch(params JsonObject[] hits) : IKnowledgeSearchRuntime
    {
        public bool Indexed { get; init; } = true;
        public JsonObject? Request { get; private set; }

        public Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct)
        {
            if (request["graph"] is null) Request = request;
            return Task.FromResult(new JsonObject
            {
                ["schema"] = "ai.knowledge.search.ack.v1",
                ["indexed"] = Indexed,
                ["hits"] = new JsonArray(hits.Select(hit => (JsonNode)hit.DeepClone()).ToArray())
            });
        }
    }
}
