using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;

namespace Mariliz.Application.Tests;

// De ponta a ponta, com o git e o Python de verdade: o mapa estrutural, o histórico, as versões (tags) e as âncoras do Spock chegam ao índice
// e a contagem que a tela lê (engineering.knowledge.map) sai dele. A fixture é o que o motor devolve, lida pelo Zod da interface.
public class ProjectMapEndToEndTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private const string Author = "Fulano de Tal";
    private const string AuthorMail = "fulano.de.tal@example.com";

    private static void Commit(TempProject project, string message)
    {
        project.Git("add", "-A");
        project.Git("-c", $"user.name={Author}", "-c", $"user.email={AuthorMail}", "-c", "commit.gpgsign=false", "commit", "-q", "-m", message);
    }

    private static void WriteProject(TempProject project)
    {
        project.Write("src/Loja/Frete/Tabela.cs", "namespace Loja.Frete;\n\npublic class Tabela\n{\n    public int Padrao => 1;\n}\n");
        project.Write("src/Loja/Pedidos/Fechamento.cs",
            "using Loja.Frete;\n\nnamespace Loja.Pedidos;\n\npublic class Fechamento\n{\n    public int Total() => new Tabela().Padrao;\n}\n");
        project.Write("tests/Loja.Tests/FechamentoTests.cs",
            "using Loja.Pedidos;\n\nnamespace Loja.Tests;\n\npublic class FechamentoTests\n{\n    public void Fecha() { new Fechamento().Total(); }\n}\n");
        project.Write("web/src/servico/frete.ts", "export const frete = 1;\n");
        project.Write("web/src/pedido/tela.ts", "import { frete } from '../servico/frete';\nexport const tela = frete;\n");
        project.Write("legado/relatorio.go", "package main\n\nfunc Relatorio() {}\n");
    }

    private sealed class Setup : IDisposable
    {
        public TempProject Project { get; } = new();
        public LoopbackAiRuntime Runtime { get; } = new();
        public string ProjectId { get; }
        public FileKnowledgeRefreshStore Store { get; }
        public KnowledgeRefreshService Service { get; }
        public EngineSession Session { get; }
        public FileRunStore Runs { get; }
        public FileReviewStore Reviews { get; }
        public string Index => Path.Combine(Project.DataDir, "projects", ProjectId, "knowledge", "index.sqlite");

        public Setup()
        {
            var engine = LocalEngine.Create(Project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
            ProjectId = engine.Workspace.Authorize(Project.Root).Project!.ProjectId;
            Store = new FileKnowledgeRefreshStore(Project.DataDir);
            Runs = new FileRunStore(Project.DataDir);
            Reviews = new FileReviewStore(Project.DataDir);
            var clock = new FakeClock { UtcNow = Now };
            var feed = new KnowledgeFeed(engine.Files, work: new SpockWorkMemory(engine.Workspace, Runs, Reviews), releases: new ReleaseDocuments(engine.Runner));
            Service = new KnowledgeRefreshService(engine.Workspace, feed, Runtime, Runtime, Store, Project.DataDir, clock, Store,
                new GitTrackedReader(engine.Runner), new GitHistoryReader(engine.Runner));
            var map = new ProjectMapService(engine.Workspace, Runtime, new ProjectStructureMap(Runtime, Project.DataDir), Store);
            var profiles = new TechnologyProfileService(engine.Configure, null!, engine.Workspace, null!, clock);
            Session = new EngineSession("test", profiles: profiles, knowledgeMap: map);
        }

        public JsonObject Map() =>
            Session.Handle(new JsonObject
            {
                ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = ProtocolMethods.EngineeringKnowledgeMap,
                ["params"] = new JsonObject { ["projectId"] = ProjectId }
            }.ToJsonString()).Response["result"]!.AsObject();

        public JsonObject Graph(string? module = null) => GraphResponse(module)["result"]!.AsObject();

        public JsonObject GraphResponse(string? module = null)
        {
            var args = new JsonObject { ["projectId"] = ProjectId };
            if (module is not null) args["module"] = module;
            return Session.Handle(new JsonObject
            {
                ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = ProtocolMethods.EngineeringKnowledgeGraph, ["params"] = args
            }.ToJsonString()).Response;
        }

        public void Dispose()
        {
            Runtime.ShutdownAsync().GetAwaiter().GetResult();
            Project.Dispose();
        }
    }

    [ToolFact("git")]
    public async Task O_mapa_o_historico_as_versoes_e_as_ancoras_chegam_ao_indice_e_a_contagem_da_tela_sai_dele()
    {
        using var s = new Setup();
        WriteProject(s.Project);
        s.Project.Git("init", "-q", "-b", "main");
        s.Project.Git("config", "core.autocrlf", "false");
        Commit(s.Project, "Cria o fechamento de pedidos");
        s.Project.Git("tag", "v1.0.0");
        s.Project.Write("src/Loja/Pedidos/Fechamento.cs",
            "using Loja.Frete;\n\nnamespace Loja.Pedidos;\n\npublic class Fechamento\n{\n    public int Total() => new Tabela().Padrao + 1;\n}\n");
        Commit(s.Project, "Soma a taxa no total");
        // Anotada, com e-mail na mensagem da tag: o que a tag diz de quem a fez nunca é lido.
        s.Project.Git("-c", $"user.name={Author}", "-c", $"user.email={AuthorMail}", "tag", "-a", "v1.1.0", "-m", $"Versão de {Author} <{AuthorMail}>");

        var changed = new[] { "src/Loja/Pedidos/Fechamento.cs" };
        s.Runs.SaveJournal(new RunJournal
        {
            RunId = "ex-0123456789ab", ProjectId = s.ProjectId, Kind = RunKinds.Apply, State = RunStates.Completed, StartedAt = Now.AddDays(-1), FinishedAt = Now.AddDays(-1),
            ChangesApplied = true,
            Ops = [.. changed.Select(path => new JournalOp { Path = path, Op = "modify", Status = OpStatus.Applied }),
                new JournalOp { Path = "deploy/id_rsa_loja", Op = "modify", Status = OpStatus.Applied }]
        });
        s.Reviews.Save(new ReviewRecord(ReviewContract.Version, "rev-0123456789ab", s.ProjectId, ReviewModes.Branch, "feat/frete", "main", "feat/frete",
            "0123456789abcdef0123456789abcdef01234567", Now.AddHours(-3), Now.AddHours(-3).AddSeconds(20), ReviewVerdicts.Approved, "Resumo do motor.",
            new ReviewCounts(2, 1, 0, 0, 0, 0, new Dictionary<string, int>()),
            [new ReviewFile("src/Loja/Pedidos/Fechamento.cs", null, "modified", 1, 1, true, null), new ReviewFile("web/src/servico/frete.ts", null, "modified", 1, 0, false, "generated")],
            [], [], [], [], [], []));

        var refreshed = await s.Service.RefreshAsync(s.ProjectId, CancellationToken.None);
        Assert.Equal(0, refreshed.Pending);

        var map = s.Map();
        Assert.Equal("read", map["state"]!.GetValue<string>());
        Assert.Equal(6, map["files"]!.GetValue<int>());
        Assert.Equal((1, 1, 1), (map["relations"]!["imports"]!.GetValue<int>(), map["relations"]!["uses"]!.GetValue<int>(), map["relations"]!["tests"]!.GetValue<int>()));
        Assert.Equal("go", map["unmapped"]![0]!["language"]!.GetValue<string>());
        Assert.Equal(2, map["history"]!["commits"]!.GetValue<int>());
        Assert.Equal(2, map["releases"]!.GetValue<int>());
        Assert.Equal((1, 1), (map["runs"]!.GetValue<int>(), map["reviews"]!.GetValue<int>()));
        // A chave privada fica fora das âncoras; só o arquivo analisado da revisão entra.
        Assert.Equal(2, map["links"]!["anchors"]!.GetValue<int>());
        Assert.Equal(2, map["links"]!["includes"]!.GetValue<int>());
        var head = s.Project.GitOutput("rev-parse", "HEAD").Trim();
        Assert.Equal(head[..10], map["history"]!["head"]!.GetValue<string>());
        Assert.Equal(Now, DateTimeOffset.Parse(map["history"]!["readAt"]!.GetValue<string>()));

        // Nada de pessoa no índice: nem o autor do commit, nem o que a tag diz de quem a fez.
        var raw = Encoding.UTF8.GetString(File.ReadAllBytes(s.Index));
        foreach (var personal in new[] { "Fulano", "example.com" }) Assert.DoesNotContain(personal, raw);
        Assert.DoesNotContain("id_rsa_loja", raw);

        // Uma segunda atualização sem nada novo não mexe na data da leitura do histórico.
        var again = await s.Service.RefreshAsync(s.ProjectId, CancellationToken.None);
        Assert.Equal("upToDate", again.Outcome);

        Golden("knowledge-map.json", map, s.ProjectId, head[..10]);

        // O mapa da tela sai do mesmo índice: os módulos, o que liga um ao outro e a evidência de cada um.
        var overview = s.Graph();
        Assert.Equal("read", overview["state"]!.GetValue<string>());
        Assert.Null(overview["module"]);
        var modules = overview["overview"]!["modules"]!.AsArray().ToDictionary(item => item!["id"]!.GetValue<string>(), item => item!.AsObject());
        Assert.Equal(["legado", "src/Loja", "tests", "web/src"], modules.Keys.Order());
        Assert.Equal((2, 1), (modules["src/Loja"]["files"]!.GetValue<int>(), modules["src/Loja"]["internal"]!.GetValue<int>()));
        Assert.Equal(1, modules["legado"]["unmapped"]!.GetValue<int>());
        Assert.Equal(2, modules["src/Loja"]["commits"]!.GetValue<int>());
        Assert.Equal(2, modules["src/Loja"]["anchored"]!.GetValue<int>());
        var link = Assert.Single(overview["overview"]!["links"]!.AsArray());
        Assert.Equal(("tests", "src/Loja", "tests", 1), (link!["source"]!.GetValue<string>(), link["target"]!.GetValue<string>(), link["kind"]!.GetValue<string>(), link["count"]!.GetValue<int>()));
        Golden("knowledge-graph-overview.json", overview, s.ProjectId, head[..10]);

        var detail = s.Graph("src/Loja");
        Assert.Equal("read", detail["state"]!.GetValue<string>());
        var module = detail["module"]!.AsObject();
        Assert.Equal((2, false), (module["members"]!.GetValue<int>(), module["truncated"]!.GetValue<bool>()));
        Assert.Equal(["src/Loja/Pedidos/Fechamento.cs", "src/Loja/Frete/Tabela.cs"], module["files"]!.AsArray().Select(item => item!["path"]!.GetValue<string>()));
        Assert.Equal(2, module["files"]![0]!["commits"]!.GetValue<int>());
        var arriving = Assert.Single(module["external"]!.AsArray());
        Assert.Equal(("tests", "in"), (arriving!["module"]!.GetValue<string>(), arriving["direction"]!.GetValue<string>()));
        Golden("knowledge-graph-module.json", detail, s.ProjectId, head[..10]);

        // Nada de pessoa no que a tela lê: o mapa não traz texto de arquivo, autor nem a chave privada que ficou de fora.
        var graphText = overview.ToJsonString() + detail.ToJsonString();
        foreach (var personal in new[] { "Fulano", "example.com", "id_rsa_loja" }) Assert.DoesNotContain(personal, graphText);
    }

    [Fact]
    public void Sem_a_inteligencia_local_ligada_o_mapa_da_tela_diz_indisponivel_e_nao_liga_o_python()
    {
        using var s = new Setup();

        foreach (var graph in new[] { s.Graph(), s.Graph("src") })
        {
            Assert.Equal("unavailable", graph["state"]!.GetValue<string>());
            Assert.Null(graph["overview"]);
            Assert.Null(graph["module"]);
        }

        Assert.NotEqual("ready", s.Runtime.Probe());
    }

    [Fact]
    public void O_modulo_pedido_e_recusado_quando_sai_do_projeto()
    {
        using var s = new Setup();

        foreach (var bad in new[] { "..", "a/../b", "a\\b", new string('x', 501) })
        {
            var response = s.GraphResponse(bad);
            Assert.Equal("INVALID_ARGUMENT", response["error"]!["code"]!.GetValue<string>());
        }
    }

    [Fact]
    public void Sem_a_inteligencia_local_ligada_a_contagem_diz_indisponivel_e_nao_liga_o_python()
    {
        using var s = new Setup();

        var map = s.Map();

        Assert.Equal("unavailable", map["state"]!.GetValue<string>());
        Assert.Equal(0, map["files"]!.GetValue<int>());
        Assert.NotEqual("ready", s.Runtime.Probe());
    }

    private static void Golden(string name, JsonObject result, string projectId, string head)
    {
        var text = result.ToJsonString().Replace(projectId, "p-000000000001").Replace(head, "0123456789");
        text = Regex.Replace(text, "\"readAt\":\"[^\"]+\"", "\"readAt\":\"2026-12-04T09:00:00+00:00\"");
        // O índice grava a hora real da indexação: na fixture ela é fixa, para a comparação não depender do relógio.
        text = Regex.Replace(text, "\"indexedAt\":\"[^\"]+\"", "\"indexedAt\":\"2026-12-04T09:00:00+00:00\"");
        var pretty = JsonNode.Parse(text)!.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).ReplaceLineEndings("\n");
        var path = ContractFiles.Path_("fixtures", "engineering", name);
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, pretty + "\n");
            return;
        }

        Assert.True(pretty == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            $"{name}: a resposta mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1 e ajuste o Zod da interface.");
    }
}
