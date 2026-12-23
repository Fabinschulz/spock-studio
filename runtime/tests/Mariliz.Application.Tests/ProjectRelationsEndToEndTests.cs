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

// De ponta a ponta, com o Python de verdade: caminhos, ciclos, sentidos da travessia e as duas ferramentas MCP sobre o motor que montou o índice.
public class ProjectRelationsEndToEndTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

    private sealed class Setup : IDisposable
    {
        public TempProject Project { get; } = new();
        public LoopbackAiRuntime Runtime { get; } = new();
        public string ProjectId { get; }
        private readonly LocalEngine _engine;

        public Setup()
        {
            _engine = LocalEngine.Create(Project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
            Project.Write("src/frete.js", "export function calcular(valor) {\n  return valor * 2;\n}\n");
            Project.Write("src/pedido.js", "import { calcular } from './frete';\n\nexport const total = (valor) => calcular(valor) + 1;\n");
            Project.Write("src/fatura.js", "import { total } from './pedido';\n\nexport const fatura = (valor) => total(valor);\n");
            Project.Write("src/sobe.js", "import { desce } from './desce';\n\nexport const sobe = () => desce();\n");
            Project.Write("src/desce.js", "import { sobe } from './sobe';\n\nexport const desce = () => sobe();\n");
            Project.Write("tests/frete.test.js", "import { calcular } from '../src/frete';\ntest('dobra', () => calcular(2));\n");
            Project.Git("init", "-b", "main");
            Project.Git("add", "-A");
            Project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
            ProjectId = _engine.Workspace.Authorize(Project.Root).Project!.ProjectId;
        }

        public ProjectStructureMap Map => new(Runtime, Project.DataDir);

        public Task Index() => new KnowledgeRefreshService(_engine.Workspace, new KnowledgeFeed(_engine.Files), Runtime, Runtime, new FileKnowledgeRefreshStore(Project.DataDir),
            Project.DataDir, new FakeClock { UtcNow = Now }).RefreshAsync(ProjectId, CancellationToken.None);

        public JsonObject Call(string tool, JsonObject arguments)
        {
            WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(Project.DataDir));
            Workspace().Authorize(Project.Root);
            var server = new McpServer("1.2.3", new ProjectContextTools(
                Workspace, new TestFilesFactory(), new FakeClock { UtcNow = Now }, new FileTechnologyProfileStore(Project.DataDir),
                new FileDecisionStore(Project.DataDir), Project.Root, McpScope.For(Project.Root), Runtime, Project.DataDir, new MemoryAudit()).Tools());
            return McpWire.Exchange(server, McpWire.Initialize(), McpWire.Initialized,
                McpWire.Request(1, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments }))[^1]["result"]!.AsObject();
        }

        public JsonObject Tool(string tool, JsonObject arguments)
        {
            var result = Call(tool, arguments);
            Assert.False(result["isError"]!.GetValue<bool>(), result["content"]![0]!["text"]!.GetValue<string>());
            McpContracts.AssertValid(tool, result["structuredContent"]);
            McpBrainAttentionTests.AssertNoProbability(result["structuredContent"], "$");
            Assert.NotEmpty(result["structuredContent"]!["blindSpots"]!.AsArray());
            return result["structuredContent"]!.AsObject();
        }

        public void Dispose()
        {
            Runtime.ShutdownAsync().GetAwaiter().GetResult();
            Project.Dispose();
        }
    }

    [ToolFact("git")]
    public async Task O_motor_real_responde_os_sentidos_os_caminhos_e_os_ciclos_ao_cliente()
    {
        using var s = new Setup();
        Assert.Null(await s.Map.BetweenAsync(s.ProjectId, "src/fatura.js", "src/frete.js", CancellationToken.None));
        await s.Index();

        var reach = await s.Map.ReachAsync(s.ProjectId, ["src/pedido.js"], CancellationToken.None, new ReachQuery(1, Direction: RelationDirections.Both), s.Project.Root);
        var paths = await s.Map.BetweenAsync(s.ProjectId, "src/fatura.js", "src/frete.js", CancellationToken.None, projectRoot: s.Project.Root);
        var cycles = await s.Map.CyclesAsync(s.ProjectId, ["src/sobe.js"], CancellationToken.None);

        Assert.NotNull(reach);
        Assert.Equal(["src/fatura.js"], reach.Affected.Select(item => item.File));
        Assert.Equal(["src/frete.js"], reach.Dependencies!.Select(item => item.File));
        Assert.NotNull(paths);
        Assert.Equal(2, paths.Shortest);
        var path = Assert.Single(paths.Paths);
        Assert.Equal((RelationDirections.Out, "src/fatura.js", "src/frete.js"), (path.Direction, path.Files[0], path.Files[^1]));
        Assert.All(path.Links, link => Assert.NotNull(link.Evidence));
        Assert.True(paths.Stale.Checked);
        Assert.NotNull(cycles);
        var group = Assert.Single(cycles.Components);
        Assert.Equal((2, "src/sobe.js"), (group.Size, group.Example[0]));
    }

    [ToolFact("git")]
    public async Task As_duas_ferramentas_respondem_no_contrato_com_o_motor_real()
    {
        using var s = new Setup();
        await s.Index();

        var file = s.Tool(BrainRelationTools.DependenciesName, new JsonObject { ["target"] = "src/pedido.js" });
        var symbol = s.Tool(BrainRelationTools.DependenciesName, new JsonObject { ["target"] = "calcular", ["direction"] = "in" });
        var module = s.Tool(BrainRelationTools.DependenciesName, new JsonObject { ["target"] = "tests" });
        var cycle = s.Tool(BrainRelationTools.DependenciesName, new JsonObject { ["target"] = "src/sobe.js", ["direction"] = "out" });
        var linked = s.Tool(BrainRelationTools.ExplainName, new JsonObject { ["from"] = "src/frete.js", ["to"] = "src/fatura.js" });
        var apart = s.Tool(BrainRelationTools.ExplainName, new JsonObject { ["from"] = "src/frete.js", ["to"] = "src/sobe.js" });

        var edges = file["result"]!["edges"]!.AsArray();
        Assert.Equal(["in:src/fatura.js>src/pedido.js", "out:src/pedido.js>src/frete.js"],
            edges.Select(edge => $"{edge!["side"]}:{edge["source"]}>{edge["target"]}").Order(StringComparer.Ordinal));
        Assert.All(edges, edge => Assert.Equal(edge!["source"]!.GetValue<string>(), edge["evidence"]!["file"]!.GetValue<string>()));
        Assert.Equal("symbol", symbol["result"]!["mode"]!.GetValue<string>());
        Assert.Contains(symbol["result"]!["edges"]!.AsArray(), edge => edge!["source"]!.GetValue<string>() == "src/pedido.js");
        Assert.Equal("module", module["result"]!["mode"]!.GetValue<string>());
        Assert.Contains(module["result"]!["edges"]!.AsArray(), edge => edge!["target"]!.GetValue<string>() == "src/frete.js");
        Assert.Equal(1, cycle["result"]!["cyclesTotal"]!.GetValue<int>());
        // "to" depende de "from": o caminho sai no sentido in.
        Assert.Equal(2, linked["result"]!["shortest"]!.GetValue<int>());
        Assert.Equal("in", Assert.Single(linked["result"]!["paths"]!.AsArray())!["direction"]!.GetValue<string>());
        Assert.Null(apart["result"]!["shortest"]);
        Assert.Contains(apart["blindSpots"]!.AsArray(), spot => spot!["kind"]!.GetValue<string>() == BlindSpotKinds.NoKnownPath);
    }

    [ToolFact("git")]
    public async Task O_nome_de_um_modulo_vale_antes_de_um_nome_de_codigo_igual()
    {
        using var s = new Setup();
        s.Project.Write("src/nome.js", "export function tests() {\n  return 1;\n}\n");
        await s.Index();

        var result = s.Tool(BrainRelationTools.DependenciesName, new JsonObject { ["target"] = "tests" });

        Assert.Equal("module", result["result"]!["mode"]!.GetValue<string>());
        Assert.Equal(["tests/frete.test.js"], result["result"]!["files"]!.AsArray().Select(seed => seed!["file"]!.GetValue<string>()));
    }

    private static string TextOf(JsonObject result) => result["content"]![0]!["text"]!.GetValue<string>();

    [ToolFact("git")]
    public async Task Arquivo_que_as_regras_passaram_a_barrar_nao_e_citado_nem_como_meio_de_caminho()
    {
        using var s = new Setup();
        await s.Index();
        s.Project.Write(".gitignore", "src/pedido.js\n");

        var dependencies = s.Call(BrainRelationTools.DependenciesName, new JsonObject { ["target"] = "src/frete.js", ["depth"] = 2 });
        var explain = s.Call(BrainRelationTools.ExplainName, new JsonObject { ["from"] = "src/fatura.js", ["to"] = "src/frete.js" });

        foreach (var result in new[] { dependencies, explain })
        {
            Assert.False(result["isError"]!.GetValue<bool>(), TextOf(result));
            Assert.DoesNotContain("src/pedido.js", result["structuredContent"]!.ToJsonString());
            Assert.DoesNotContain("src/pedido.js", TextOf(result));
            Assert.True(result["structuredContent"]!["result"]!["withheld"]!.GetValue<int>() > 0);
        }
        Assert.Empty(explain["structuredContent"]!["result"]!["paths"]!.AsArray());
        Assert.Contains("não deixam mostrar", TextOf(explain));
    }

    [ToolFact("git")]
    public void Sem_indice_a_resposta_e_o_estado_e_nao_um_erro()
    {
        using var s = new Setup();

        var file = s.Tool(BrainRelationTools.DependenciesName, new JsonObject { ["target"] = "src/frete.js" });
        var name = s.Tool(BrainRelationTools.DependenciesName, new JsonObject { ["target"] = "calcular" });
        var explain = s.Tool(BrainRelationTools.ExplainName, new JsonObject { ["from"] = "src/frete.js", ["to"] = "src/pedido.js" });

        foreach (var structured in new[] { file, name, explain })
        {
            Assert.Equal("not_indexed", structured["indexState"]!.GetValue<string>());
            Assert.Null(structured["graphRevision"]);
            Assert.Contains(structured["blindSpots"]!.AsArray(), spot => spot!["kind"]!.GetValue<string>() == BlindSpotKinds.NotIndexed);
        }
    }

    [ToolFact("git")]
    public async Task Alvo_desconhecido_vira_estado_e_pedido_errado_vira_erro()
    {
        using var s = new Setup();
        s.Project.Write("src/outro.js", "export const calcular = () => 0;\n");
        await s.Index();

        var unknown = s.Tool(BrainRelationTools.DependenciesName, new JsonObject { ["target"] = "NaoExiste" });

        Assert.Equal("none", unknown["result"]!["mode"]!.GetValue<string>());
        Assert.Contains(unknown["blindSpots"]!.AsArray(), spot => spot!["kind"]!.GetValue<string>() == "unknown_target");
        foreach (var (tool, arguments, expected) in new (string, string, string)[]
                 {
                     (BrainRelationTools.DependenciesName, """{}""", "target"),
                     (BrainRelationTools.DependenciesName, """{"target":"src/frete.js","direction":"up"}""", "direction"),
                     (BrainRelationTools.DependenciesName, """{"target":"src/frete.js","depth":7}""", "depth"),
                     (BrainRelationTools.DependenciesName, """{"target":"src/frete.js","kinds":["calls"]}""", "kinds"),
                     (BrainRelationTools.DependenciesName, """{"target":"src/frete.js","minConfidence":"ambiguous"}""", "minConfidence"),
                     (BrainRelationTools.DependenciesName, """{"target":"../fora.js"}""", "target"),
                     (BrainRelationTools.ExplainName, """{"from":"src/frete.js","to":"src/frete.js"}""", "mesmo arquivo"),
                     (BrainRelationTools.ExplainName, """{"from":"src/frete.js","to":"NaoExiste"}""", "'to'"),
                     (BrainRelationTools.ExplainName, """{"from":"calcular","to":"src/pedido.js"}""", "declarado em 2 arquivos")
                 })
        {
            var result = s.Call(tool, JsonNode.Parse(arguments)!.AsObject());

            Assert.True(result["isError"]!.GetValue<bool>(), arguments);
            Assert.Contains(expected, TextOf(result));
        }
    }

    [ToolFact("git")]
    public async Task A_resposta_cabe_no_teto_e_diz_o_que_ficou_de_fora()
    {
        using var s = new Setup();
        for (var i = 0; i < 120; i++)
            s.Project.Write($"src/consumidores/faturamento_do_pedido_com_nome_bem_comprido_{i:D3}.js",
                $"import {{ calcular }} from '../frete';\nexport const v{i} = calcular({i});\n");
        await s.Index();

        var result = s.Call(BrainRelationTools.DependenciesName, new JsonObject { ["target"] = "src/frete.js", ["direction"] = "in" });

        var structured = result["structuredContent"]!;
        var shown = structured["result"]!["edges"]!.AsArray().Count;
        Assert.True(TextOf(result).Length <= BrainRelationTools.MaxChars, $"{TextOf(result).Length} caracteres");
        Assert.InRange(shown, 1, 99);
        Assert.Equal(100 - shown, structured["cut"]!["byOutput"]!.GetValue<int>());
        Assert.True(structured["cut"]!["byDepth"]![0]!["omitted"]!.GetValue<int>() >= 20);
        Assert.Contains("Cortado", TextOf(result));
        // O resumo conta quem o motor achou, e não só os 100 que ele listou: 120 consumidores, o pedido e o teste.
        Assert.Contains("122 arquivo(s) dependem do alvo", TextOf(result));
        McpContracts.AssertValid(BrainRelationTools.DependenciesName, structured);
    }

    [ToolFact("git")]
    public async Task As_duas_ferramentas_so_leem_o_projeto()
    {
        using var s = new Setup();
        await s.Index();
        var before = s.Project.Fingerprint();

        s.Tool(BrainRelationTools.DependenciesName, new JsonObject { ["target"] = "src/pedido.js" });
        s.Tool(BrainRelationTools.ExplainName, new JsonObject { ["from"] = "src/pedido.js", ["to"] = "src/frete.js" });

        Assert.Equal(before, s.Project.Fingerprint());
        Assert.True(BrainRelationTools.Dependencies.ReadOnly && BrainRelationTools.Explain.ReadOnly);
    }
}
