using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Mcp;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;
using Mariliz.Infrastructure.Mcp;

namespace Mariliz.Application.Tests;

// De ponta a ponta, com o Python de verdade: o cliente e as ferramentas spock_brain_* leem o que o motor que montou o índice devolve, sem fixture entre os dois.
public class ProjectAttentionEndToEndTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
    private const string Frete = "export function calcular(valor) {\n  return valor * 2;\n}\n";
    private const string Pedido = "import { calcular } from './frete';\n\nexport const total = (valor) => calcular(valor) + 1;\n";
    private const string Fatura = "import { total } from './pedido';\n\nexport const fatura = (valor) => total(valor);\n";

    private sealed class Setup : IDisposable
    {
        public TempProject Project { get; } = new();
        public LoopbackAiRuntime Runtime { get; } = new();
        public string ProjectId { get; }
        private readonly LocalEngine _engine;

        public Setup()
        {
            _engine = LocalEngine.Create(Project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
            Project.Write("src/frete.js", Frete);
            Project.Write("src/pedido.js", Pedido);
            Project.Write("src/fatura.js", Fatura);
            Project.Write("tests/frete.test.js", "import { calcular } from '../src/frete';\ntest('dobra', () => calcular(2));\n");
            Project.Git("init", "-b", "main");
            Project.Git("add", "-A");
            Project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
            ProjectId = _engine.Workspace.Authorize(Project.Root).Project!.ProjectId;
        }

        public Task Index() => new KnowledgeRefreshService(_engine.Workspace, new KnowledgeFeed(_engine.Files), Runtime, Runtime, new FileKnowledgeRefreshStore(Project.DataDir),
            Project.DataDir, new FakeClock { UtcNow = Now }).RefreshAsync(ProjectId, CancellationToken.None);

        public Task<AttentionMap?> Attention(AttentionQuery? query = null, IEnumerable<string>? paths = null) =>
            new ProjectStructureMap(Runtime, Project.DataDir).AttentionAsync(ProjectId, CancellationToken.None, query, paths);

        public JsonObject Tool(string tool, JsonObject arguments)
        {
            WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(Project.DataDir));
            Workspace().Authorize(Project.Root);
            var server = new McpServer("1.2.3", new ProjectContextTools(
                Workspace, new TestFilesFactory(), new FakeClock { UtcNow = Now }, new FileTechnologyProfileStore(Project.DataDir),
                new FileDecisionStore(Project.DataDir), Project.Root, McpScope.For(Project.Root), Runtime, Project.DataDir, new MemoryAudit()).Tools());
            return McpWire.Exchange(server, McpWire.Initialize(), McpWire.Initialized,
                McpWire.Request(1, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments }))[^1]["result"]!.AsObject();
        }

        public void Dispose()
        {
            Runtime.ShutdownAsync().GetAwaiter().GetResult();
            Project.Dispose();
        }
    }

    [ToolFact("git")]
    public async Task O_motor_real_responde_ao_cliente_com_faixas_sinais_regras_e_pontos_cegos()
    {
        using var s = new Setup();
        Assert.Null(await s.Attention());
        await s.Index();

        var map = await s.Attention();

        Assert.NotNull(map);
        Assert.NotEmpty(map.BlindSpots);
        Assert.Contains(map.BlindSpots, spot => spot.Kind == AttentionBlindSpotKinds.Dependencies);
        Assert.All(map.Entries, entry => Assert.Contains(entry.Band, AttentionBands.All));
        Assert.All(map.Entries.SelectMany(entry => entry.Signals), signal => Assert.Contains(signal.Name, AttentionSignals.All));
        Assert.All(map.Entries.SelectMany(entry => entry.Signals), signal => Assert.False(string.IsNullOrWhiteSpace(signal.Value)));
        Assert.NotEmpty(map.Rules.Bands);
        Assert.Equal(map.Entries.Count, map.Cut.Total - map.Cut.Omitted);
    }

    [ToolFact("git")]
    public async Task Os_arquivos_pedidos_chegam_pelo_caminho_e_o_modulo_inexistente_vira_ponto_cego()
    {
        using var s = new Setup();
        await s.Index();

        var asked = await s.Attention(paths: ["src/pedido.js", "src/frete.js"]);
        var unknown = await s.Attention(new AttentionQuery(Module: "nao/existe"));

        Assert.NotNull(asked);
        Assert.Equal(["src/frete.js", "src/pedido.js"], asked.Entries.Select(entry => entry.File).Order(StringComparer.Ordinal));
        Assert.NotNull(unknown);
        Assert.Empty(unknown.Entries);
        Assert.Contains(unknown.BlindSpots, spot => spot.Kind == AttentionBlindSpotKinds.UnknownModule);
    }

    [ToolFact("git")]
    public async Task As_duas_ferramentas_respondem_no_contrato_com_o_motor_real_e_o_impacto_traz_a_atencao()
    {
        using var s = new Setup();
        await s.Index();

        foreach (var tool in new[] { BrainAttentionTools.CriticalName, BrainAttentionTools.DebtName })
        {
            var result = s.Tool(tool, new JsonObject());

            Assert.False(result["isError"]!.GetValue<bool>(), result["content"]![0]!["text"]!.GetValue<string>());
            McpContracts.AssertValid(tool, result["structuredContent"]);
            var structured = result["structuredContent"]!;
            Assert.NotEmpty(structured["blindSpots"]!.AsArray());
            Assert.NotNull(structured["graphRevision"]);
            McpBrainAttentionTests.AssertNoProbability(structured, "$");
        }

        var impact = s.Tool(ImpactTool.Name, new JsonObject { ["target"] = "src/frete.js", ["include"] = new JsonArray("attention") });
        Assert.False(impact["isError"]!.GetValue<bool>(), impact["content"]![0]!["text"]!.GetValue<string>());
        McpContracts.AssertValid(ImpactTool.Name, impact["structuredContent"]);
        Assert.NotEmpty(impact["structuredContent"]!["attention"]!.AsArray());
    }
}
