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

// De ponta a ponta, com o Python de verdade: spock_brain_overview e spock_brain_revision sobre o motor que montou o índice.
public class ProjectStateEndToEndTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

    private sealed class Setup : IDisposable
    {
        public TempProject Project { get; } = new();
        public LoopbackAiRuntime Runtime { get; } = new();
        public string ProjectId { get; }
        private readonly LocalEngine _engine;

        public Setup()
        {
            _engine = LocalEngine.Create(Project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
            Project.Write("src/Loja.Domain/Loja.Domain.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>""");
            Project.Write("src/Loja.Domain/Frete.cs", "namespace Loja.Domain;\n\npublic class Frete\n{\n    public int Valor() => 1;\n}\n");
            Project.Write("src/Loja.App/Loja.App.csproj",
                """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup><ItemGroup><ProjectReference Include="..\Loja.Domain\Loja.Domain.csproj" /><PackageReference Include="Newtonsoft.Json" Version="13.0.3" /></ItemGroup></Project>""");
            Project.Write("src/Loja.App/Pedido.cs", "using Loja.Domain;\n\nnamespace Loja.App;\n\npublic class Pedido\n{\n    public int Total(Frete frete) => frete.Valor();\n}\n");
            Project.Write("web/package.json", """{ "name": "web", "dependencies": { "react": "^18.2.0" } }""");
            Project.Write("web/src/a.js", "import { b } from './b';\nexport const a = () => b();\n");
            Project.Write("web/src/b.js", "export const b = () => 1;\n");
            Project.Write("tools/gerar.go", "package main\n\nfunc main() {}\n");
            Project.Git("init", "-b", "main");
            Project.Git("add", "-A");
            Project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
            ProjectId = _engine.Workspace.Authorize(Project.Root).Project!.ProjectId;
        }

        public Task Index() => new KnowledgeRefreshService(_engine.Workspace, new KnowledgeFeed(_engine.Files), Runtime, Runtime, new FileKnowledgeRefreshStore(Project.DataDir),
            Project.DataDir, new FakeClock { UtcNow = Now }).RefreshAsync(ProjectId, CancellationToken.None);

        public JsonObject Call(string tool, JsonObject arguments)
        {
            WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(Project.DataDir));
            Workspace().Authorize(Project.Root);
            var server = new McpServer("1.2.3", new ProjectContextTools(
                Workspace, new TestFilesFactory(), new FakeClock { UtcNow = Now }, new FileTechnologyProfileStore(Project.DataDir),
                new FileDecisionStore(Project.DataDir), Project.Root, McpScope.For(Project.Root), Runtime, Project.DataDir, new MemoryAudit(),
                reports: new FileArchitectureReportStore(Project.DataDir)).Tools());
            return McpWire.Exchange(server, McpWire.Initialize(), McpWire.Initialized,
                McpWire.Request(1, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments }))[^1]["result"]!.AsObject();
        }

        // Toda resposta: no contrato, sem probabilidade, com ponto cego, dentro do teto e dizendo o próprio tamanho.
        public (JsonObject Structured, string Text) Tool(string tool, JsonObject? arguments = null)
        {
            var result = Call(tool, arguments ?? new JsonObject());
            var text = result["content"]![0]!["text"]!.GetValue<string>();
            Assert.False(result["isError"]!.GetValue<bool>(), text);
            var structured = result["structuredContent"]!.AsObject();
            McpContracts.AssertValid(tool, structured);
            McpBrainAttentionTests.AssertNoProbability(structured, "$");
            Assert.NotEmpty(structured["blindSpots"]!.AsArray());
            Assert.True(text.Length <= BrainOverviewTools.MaxChars, $"{text.Length} caracteres");
            Assert.Equal(text.Length, structured["result"]!["size"]!["textChars"]!.GetValue<int>());
            return (structured, text);
        }

        public void Dispose()
        {
            Runtime.ShutdownAsync().GetAwaiter().GetResult();
            Project.Dispose();
        }
    }

    private static IEnumerable<string> Values(JsonNode node, string list, string field) =>
        node["result"]![list]!.AsArray().Select(item => item![field]!.GetValue<string>());

    private static bool HasSpot(JsonNode node, string kind) => node["blindSpots"]!.AsArray().Any(spot => spot!["kind"]!.GetValue<string>() == kind);

    [ToolFact("git")]
    public async Task A_visao_do_sistema_junta_modulos_pacotes_saude_e_cobertura()
    {
        using var s = new Setup();
        await s.Index();

        var (overview, text) = s.Tool(BrainOverviewTools.Name);
        var (again, _) = s.Tool(BrainOverviewTools.Name);

        var result = overview["result"]!;
        Assert.Equal("index", result["source"]!.GetValue<string>());
        Assert.Equal("computed", result["origin"]!.GetValue<string>());
        Assert.Equal("persisted", again["result"]!["origin"]!.GetValue<string>());
        Assert.Superset(new HashSet<string> { "Loja.Domain", "Loja.App", "web", "tools" }, Values(overview, "modules", "id").ToHashSet());
        var domain = result["modules"]!.AsArray().Single(module => module!["id"]!.GetValue<string>() == "Loja.Domain")!;
        Assert.Equal("domain", domain["layer"]!.GetValue<string>());
        Assert.Equal(1, result["coverage"]!["unmappedFiles"]!.GetValue<int>());
        Assert.Contains("go 1 sem extrator", text);
        Assert.True(HasSpot(overview, "unmapped_languages"));
        Assert.Superset(new HashSet<string> { "Newtonsoft.Json", "react" }, Values(overview, "externalDependencies", "name").ToHashSet());
        Assert.NotEmpty(result["technologies"]!.AsArray());
        Assert.Contains(result["links"]!.AsArray(), link => link!["source"]!.GetValue<string>() == "Loja.App" && link["target"]!.GetValue<string>() == "Loja.Domain");
        Assert.NotEmpty(result["relations"]!.AsArray());
        Assert.True(result["health"]!["cyclesChecked"]!.GetValue<bool>());
        Assert.Contains(overview["evidence"]!.AsArray(), item => item!["file"]!.GetValue<string>() == "src/Loja.App/Loja.App.csproj");
        Assert.True(overview["graphRevision"]!.GetValue<int>() >= 1);
    }

    [ToolFact("git")]
    public async Task O_nivel_module_fica_no_modulo_e_pedido_errado_vira_erro()
    {
        using var s = new Setup();
        await s.Index();

        var (module, _) = s.Tool(BrainOverviewTools.Name, new JsonObject { ["module"] = "Loja.App" });
        var (folder, _) = s.Tool(BrainOverviewTools.Name, new JsonObject { ["module"] = "src/Loja.App/" });
        var (unknown, _) = s.Tool(BrainOverviewTools.Name, new JsonObject { ["level"] = "module", ["module"] = "nada" });

        Assert.Equal(["Loja.App"], Values(module, "modules", "id").ToList());
        Assert.Equal(["Loja.App"], Values(folder, "modules", "id").ToList());
        Assert.Equal(["Newtonsoft.Json"], Values(module, "externalDependencies", "name").ToList());
        Assert.All(module["result"]!["links"]!.AsArray(), link => Assert.Contains("Loja.App", new[] { link!["source"]!.GetValue<string>(), link["target"]!.GetValue<string>() }));
        Assert.Empty(unknown["result"]!["modules"]!.AsArray());
        Assert.True(HasSpot(unknown, "unknown_target"));
        foreach (var (arguments, expected) in new (string, string)[]
                 {
                     ("""{"level":"module"}""", "module"), ("""{"level":"system","module":"web"}""", "module"), ("""{"level":"file"}""", "level")
                 })
        {
            var result = s.Call(BrainOverviewTools.Name, JsonNode.Parse(arguments)!.AsObject());

            Assert.True(result["isError"]!.GetValue<bool>(), arguments);
            Assert.Contains(expected, result["content"]![0]!["text"]!.GetValue<string>());
        }
    }

    [ToolFact("git")]
    public async Task A_revisao_diz_o_estado_e_o_que_entrou_e_saiu_desde_uma_revisao()
    {
        using var s = new Setup();
        await s.Index();
        var (first, text) = s.Tool(BrainRevisionTool.Name);
        var revision = first["result"]!["current"]!["revision"]!.GetValue<int>();

        s.Project.Write("web/src/c.js", "import { b } from './b';\nexport const c = () => b();\n");
        s.Project.Write("web/src/a.js", "export const a = () => 1;\n");
        await s.Index();
        var (changed, _) = s.Tool(BrainRevisionTool.Name, new JsonObject { ["since"] = revision });
        var (future, _) = s.Tool(BrainRevisionTool.Name, new JsonObject { ["since"] = 999 });

        Assert.Null(first["result"]!["changes"]);
        Assert.Contains($"'since': {revision}", text);
        Assert.NotEmpty(first["result"]!["layers"]!.AsArray());
        Assert.True(first["result"]!["documents"]!.GetValue<int>() > 0);
        Assert.Equal(0, first["result"]!["outdated"]!.GetValue<int>());
        var changes = changed["result"]!["changes"]!;
        Assert.True(changes["complete"]!.GetValue<bool>());
        Assert.Contains(changes["added"]!.AsArray(), edge => edge!["source"]!.GetValue<string>() == "web/src/c.js");
        Assert.Contains(changes["removed"]!.AsArray(), edge => edge!["source"]!.GetValue<string>() == "web/src/a.js");
        Assert.Contains(changed["evidence"]!.AsArray(), item => item!["file"]!.GetValue<string>() == "web/src/c.js");
        Assert.True(HasSpot(changed, "timeline_scope"));
        Assert.Null(future["result"]!["changes"]);
        Assert.True(HasSpot(future, "unknown_revision"));
    }

    [ToolFact("git")]
    public async Task Arquivo_que_as_regras_passaram_a_barrar_nao_e_citado()
    {
        using var s = new Setup();
        await s.Index();
        var revision = s.Tool(BrainRevisionTool.Name).Structured["result"]!["current"]!["revision"]!.GetValue<int>();
        s.Project.Write("web/src/interno.js", "import { b } from './b';\nexport const i = () => b();\n");
        await s.Index();
        s.Project.Write(".gitignore", "web/src/interno.js\nweb/package.json\n");

        var (changed, changedText) = s.Tool(BrainRevisionTool.Name, new JsonObject { ["since"] = revision });
        var (overview, overviewText) = s.Tool(BrainOverviewTools.Name);

        Assert.DoesNotContain("interno.js", changed.ToJsonString());
        Assert.DoesNotContain("interno.js", changedText);
        Assert.True(changed["result"]!["withheld"]!.GetValue<int>() > 0);
        Assert.DoesNotContain("react", Values(overview, "externalDependencies", "name"));
        Assert.DoesNotContain("web/package.json", overview.ToJsonString());
        Assert.DoesNotContain("web/package.json", overviewText);
    }

    [ToolFact("git")]
    public void Sem_indice_a_resposta_e_o_estado_e_nao_um_erro()
    {
        using var s = new Setup();

        var (overview, text) = s.Tool(BrainOverviewTools.Name);
        var (revision, _) = s.Tool(BrainRevisionTool.Name, new JsonObject { ["since"] = 1 });

        foreach (var structured in new[] { overview, revision })
        {
            Assert.Equal("not_indexed", structured["indexState"]!.GetValue<string>());
            Assert.Null(structured["graphRevision"]);
        }
        Assert.Equal("fallback", overview["result"]!["source"]!.GetValue<string>());
        Assert.Null(overview["result"]!["coverage"]);
        Assert.False(overview["result"]!["health"]!["cyclesChecked"]!.GetValue<bool>());
        Assert.Contains("Ciclos: Sem dado", text);
        var domain = overview["result"]!["modules"]!.AsArray().Single(module => module!["id"]!.GetValue<string>() == "Loja.Domain")!;
        Assert.Null(domain["files"]);
        Assert.Contains("Newtonsoft.Json", Values(overview, "externalDependencies", "name"));
        Assert.Null(revision["result"]!["current"]);
        Assert.True(HasSpot(revision, BlindSpotKinds.NotIndexed));
    }

    [ToolFact("git")]
    public async Task A_resposta_cabe_no_teto_e_diz_o_que_ficou_de_fora()
    {
        using var s = new Setup();
        for (var i = 0; i < 60; i++)
        {
            var folder = $"pacotes/servico_de_faturamento_com_nome_bem_comprido_{i:D2}";
            var packages = string.Join(",", Enumerable.Range(0, 3).Select(n => $"\"biblioteca-externa-de-nome-longo-{i:D2}-{n}\": \"^1.0.0\""));
            s.Project.Write($"{folder}/package.json", $"{{ \"name\": \"p{i}\", \"dependencies\": {{ {packages} }} }}");
            s.Project.Write($"{folder}/index.js", "export const x = 1;\n");
        }
        await s.Index();

        var (overview, text) = s.Tool(BrainOverviewTools.Name);

        var omitted = overview["result"]!["omitted"]!;
        Assert.True(omitted["modules"]!.GetValue<int>() >= 20);
        Assert.True(omitted["externalDependencies"]!.GetValue<int>() >= 150);
        Assert.Equal(overview["cut"]!["omitted"]!.GetValue<int>(), omitted.AsObject().Sum(pair => pair.Value!.GetValue<int>()));
        Assert.Contains("Fora da resposta", text);
        // Os pontos cegos nunca são o que sai.
        Assert.Contains("## Pontos cegos", text);
    }

    [ToolFact("git")]
    public async Task As_duas_ferramentas_so_leem_o_projeto()
    {
        using var s = new Setup();
        await s.Index();
        var before = s.Project.Fingerprint();

        s.Tool(BrainOverviewTools.Name);
        s.Tool(BrainRevisionTool.Name, new JsonObject { ["since"] = 0 });

        Assert.Equal(before, s.Project.Fingerprint());
        Assert.True(BrainOverviewTools.Overview.ReadOnly && BrainRevisionTool.Revision.ReadOnly);
    }
}
