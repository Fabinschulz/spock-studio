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
        public ProjectMapService MapService { get; }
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
            var map = new ProjectMapService(engine.Workspace, Runtime, new ProjectStructureMap(Runtime, Project.DataDir), new ProjectImpact(engine.Files, Runtime, Project.DataDir), Store);
            MapService = map;
            var profiles = new TechnologyProfileService(engine.Configure, null!, engine.Workspace, null!, clock);
            Session = new EngineSession("test", profiles: profiles, knowledgeMap: map);
        }

        public JsonObject Series() =>
            Session.Handle(new JsonObject
            {
                ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = ProtocolMethods.EngineeringKnowledgeSeries,
                ["params"] = new JsonObject { ["projectId"] = ProjectId }
            }.ToJsonString()).Response["result"]!.AsObject();

        public JsonObject Map() =>
            Session.Handle(new JsonObject
            {
                ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = ProtocolMethods.EngineeringKnowledgeMap,
                ["params"] = new JsonObject { ["projectId"] = ProjectId }
            }.ToJsonString()).Response["result"]!.AsObject();

        public JsonObject Reach(string target, int? depth = null) => ReachResponse(target, depth)["result"]!.AsObject();

        public JsonObject ReachResponse(string target, int? depth = null)
        {
            var args = new JsonObject { ["projectId"] = ProjectId, ["target"] = target };
            if (depth is not null) args["depth"] = depth;
            return Session.Handle(new JsonObject
            {
                ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = ProtocolMethods.EngineeringKnowledgeReach, ["params"] = args
            }.ToJsonString()).Response;
        }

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

    [ToolFact("git")]
    public async Task Uma_chave_que_leva_a_mais_de_um_arquivo_chega_a_tela_como_ambigua_com_os_candidatos_e_nunca_como_resolvida()
    {
        using var s = new Setup();
        s.Project.Write("src/Loja/Frete/Tabela.Regras.cs", "namespace Loja.Frete;\n\npublic partial class Tabela\n{\n    public int Padrao => 1;\n}\n");
        s.Project.Write("src/Loja/Frete/Tabela.Cache.cs", "namespace Loja.Frete;\n\npublic partial class Tabela\n{\n    public int Guardado => 2;\n}\n");
        s.Project.Write("src/Loja/Pedidos/Fechamento.cs",
            "using Loja.Frete;\n\nnamespace Loja.Pedidos;\n\npublic class Fechamento\n{\n    public int Total() => new Tabela().Padrao;\n}\n");
        s.Project.Git("init", "-q", "-b", "main");
        s.Project.Git("config", "core.autocrlf", "false");
        Commit(s.Project, "Cria o frete em duas partes");

        await s.Service.RefreshAsync(s.ProjectId, CancellationToken.None);

        var detail = s.Graph("src/Loja")["module"]!.AsObject();
        var ambiguous = detail["links"]!.AsArray().Select(item => item!.AsObject()).Where(item => item["confidence"]!.GetValue<string>() == "ambiguous").ToList();
        Assert.NotEmpty(ambiguous);
        // Um link por arquivo que a chave alcança, e cada um diz a lista toda: a tela mostra "pode ser A, B" em qualquer dos dois.
        var uses = ambiguous.Where(item => item["kind"]!.GetValue<string>() == "uses").ToList();
        Assert.Equal(["src/Loja/Frete/Tabela.Cache.cs", "src/Loja/Frete/Tabela.Regras.cs"], uses.Select(item => item["target"]!.GetValue<string>()).Order());
        foreach (var link in uses)
        {
            Assert.Equal("src/Loja/Pedidos/Fechamento.cs", link["source"]!.GetValue<string>());
            Assert.Equal(["src/Loja/Frete/Tabela.Cache.cs", "src/Loja/Frete/Tabela.Regras.cs"], link["candidates"]!.AsArray().Select(item => item!.GetValue<string>()).Order());
            Assert.Equal(2, link["candidatesTotal"]!.GetValue<int>());
        }
        Assert.DoesNotContain("resolved", detail.ToJsonString());
        Assert.True(s.Map()["ambiguous"]!.GetValue<int>() >= 1);
    }

    // O módulo de cada arquivo deste projeto de teste, como o índice o guarda: a conferência contra o git não pode usar o próprio índice.
    private static string? ModuleOf(string path) =>
        new[] { "src/Loja", "tests", "web/src", "legado" }.FirstOrDefault(module => path.StartsWith(module + "/", StringComparison.Ordinal));

    [ToolFact("git")]
    public async Task A_serie_de_commits_por_mes_bate_com_o_git_e_nao_leva_mensagem_sha_nem_arquivo()
    {
        using var s = new Setup();
        WriteProject(s.Project);
        s.Project.Git("init", "-q", "-b", "main");
        s.Project.Git("config", "core.autocrlf", "false");
        void At(string day, string message, params string[] extra)
        {
            s.Project.Git("add", "-A");
            s.Project.GitAt($"{day}T12:00:00Z", [.. extra, "commit", "-q", "-m", message]);
        }

        At("2026-01-10", "Cria o projeto de pedidos");
        s.Project.Write("src/Loja/Pedidos/Fechamento.cs", "using Loja.Frete;\n\nnamespace Loja.Pedidos;\n\npublic class Fechamento\n{\n    public int Total() => 2;\n}\n");
        At("2026-01-25", "Segredo do frete");
        s.Project.Write("web/src/servico/frete.ts", "export const frete = 2;\n");
        s.Project.Write("web/src/pedido/tela.ts", "import { frete } from '../servico/frete';\nexport const tela = frete + 1;\n");
        At("2026-03-05", "Ajusta a tela");
        // Um arquivo que existiu e foi apagado: o commit conta no projeto, mas já não conta em módulo nenhum.
        s.Project.Write("web/src/temporario.ts", "export const t = 1;\n");
        At("2026-03-20", "Cria o temporario");
        File.Delete(Path.Combine(s.Project.Root, "web", "src", "temporario.ts"));
        At("2026-03-21", "Apaga o temporario");
        // Um merge sem arquivos próprios: não é commit da série; o commit da ramificação é.
        s.Project.Git("checkout", "-q", "-b", "feat/legado");
        s.Project.Write("legado/util.go", "package main\n\nfunc Util() {}\n");
        At("2026-03-25", "Acrescenta o util");
        s.Project.Git("checkout", "-q", "main");
        s.Project.GitAt("2026-03-27T12:00:00Z", "merge", "--no-ff", "-m", "Junta o legado", "feat/legado");

        var refreshed = await s.Service.RefreshAsync(s.ProjectId, CancellationToken.None);
        Assert.Equal(0, refreshed.Pending);

        var expectedProject = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var expectedModules = new Dictionary<string, SortedDictionary<string, int>>(StringComparer.Ordinal);
        var tracked = s.Project.GitOutput("ls-files").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Trim()).ToHashSet(StringComparer.Ordinal);
        foreach (var record in s.Project.GitOutput("log", "--no-merges", "--name-only", "--format=%x1e%cs").Split('\u001e', StringSplitOptions.RemoveEmptyEntries))
        {
            var lines = record.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Trim()).ToList();
            var month = lines[0][..7];
            expectedProject[month] = expectedProject.GetValueOrDefault(month) + 1;
            foreach (var module in lines.Skip(1).Where(tracked.Contains).Select(ModuleOf).OfType<string>().Distinct())
            {
                var months = expectedModules.TryGetValue(module, out var found) ? found : expectedModules[module] = new SortedDictionary<string, int>(StringComparer.Ordinal);
                months[month] = months.GetValueOrDefault(month) + 1;
            }
        }
        var gitCommits = int.Parse(s.Project.GitOutput("rev-list", "--no-merges", "--count", "HEAD").Trim());

        var series = s.Series();

        Assert.Equal("read", series["state"]!.GetValue<string>());
        Assert.Equal("month", series["granularity"]!.GetValue<string>());
        Assert.Equal(("2026-01", "2026-03", 0, false), (series["from"]!.GetValue<string>(), series["to"]!.GetValue<string>(), series["undated"]!.GetValue<int>(), series["atCeiling"]!.GetValue<bool>()));
        Assert.Equal(gitCommits, series["commits"]!.GetValue<int>());
        Assert.Equal(gitCommits, series["project"]!.AsArray().Sum(item => item!["commits"]!.GetValue<int>()));
        Assert.Equal(expectedProject, series["project"]!.AsArray().ToDictionary(item => item!["month"]!.GetValue<string>(), item => item!["commits"]!.GetValue<int>()));
        var modules = series["modules"]!.AsArray().ToDictionary(item => item!["id"]!.GetValue<string>(), item => item!.AsObject());
        Assert.Equal(expectedModules.Keys.Order(), modules.Keys.Order());
        foreach (var (module, months) in expectedModules)
        {
            Assert.Equal(months.Values.Sum(), modules[module]["total"]!.GetValue<int>());
            Assert.Equal(months, modules[module]["months"]!.AsArray().ToDictionary(item => item!["month"]!.GetValue<string>(), item => item!["commits"]!.GetValue<int>()));
        }
        Assert.Equal(0, series["modulesCut"]!.GetValue<int>());
        // Só o que a tela pede: nenhum texto de commit, sha ou arquivo sai dele.
        var shas = s.Project.GitOutput("log", "--format=%H").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Trim()).ToList();
        foreach (var forbidden in new[] { "Segredo", "temporario", "util.go", "teste@example.com" }.Concat(shas)) Assert.DoesNotContain(forbidden, series.ToJsonString());

        // O teto da leitura do git: com o índice no tamanho dele, pode haver commits mais antigos fora.
        Assert.True((await s.MapService.SeriesAsync(s.ProjectId, CancellationToken.None, ceiling: gitCommits)).AtCeiling);
        Assert.False((await s.MapService.SeriesAsync(s.ProjectId, CancellationToken.None, ceiling: gitCommits + 1)).AtCeiling);

        Golden("knowledge-series.json", series, s.ProjectId, shas[0][..10]);
    }

    [Fact]
    public async Task Sem_a_inteligencia_local_a_serie_diz_indisponivel_sem_ligar_o_python_e_sem_indice_diz_notIndexed()
    {
        using var s = new Setup();

        var stopped = s.Series();
        Assert.Equal("unavailable", stopped["state"]!.GetValue<string>());
        Assert.Empty(stopped["project"]!.AsArray());
        Assert.Null(s.Runtime.ProcessId);

        await s.Runtime.EnsureReadyAsync(CancellationToken.None);
        var empty = s.Series();
        Assert.Equal("notIndexed", empty["state"]!.GetValue<string>());
        Assert.Equal((0, false), (empty["commits"]!.GetValue<int>(), empty["atCeiling"]!.GetValue<bool>()));
        Assert.Null(empty["from"]);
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

    [ToolFact("git")]
    public async Task O_impacto_de_um_arquivo_chega_a_tela_com_distancia_forca_rota_testes_e_pontos_cegos()
    {
        using var s = new Setup();
        WriteProject(s.Project);
        s.Project.Git("init", "-q", "-b", "main");
        s.Project.Git("config", "core.autocrlf", "false");
        Commit(s.Project, "Cria o fechamento de pedidos");
        await s.Service.RefreshAsync(s.ProjectId, CancellationToken.None);

        var reach = s.Reach("src/Loja/Frete/Tabela.cs");

        Assert.Equal("read", reach["state"]!.GetValue<string>());
        var report = reach["report"]!.AsObject();
        Assert.Equal(("file", true, 3), (report["mode"]!.GetValue<string>(), report["indexed"]!.GetValue<bool>(), report["reach"]!["depth"]!.GetValue<int>()));
        var direct = Assert.Single(report["dependents"]!.AsArray())!.AsObject();
        Assert.Equal(("src/Loja/Pedidos/Fechamento.cs", 1), (direct["path"]!.GetValue<string>(), direct["way"]!["distance"]!.GetValue<int>()));
        Assert.Equal(["src/Loja/Frete/Tabela.cs", "src/Loja/Pedidos/Fechamento.cs"], direct["way"]!["route"]!.AsArray().Select(item => item!.GetValue<string>()));
        Assert.Contains(direct["way"]!["strength"]!.GetValue<string>(), ImpactStrength.All);
        Assert.NotEmpty(direct["way"]!["evidence"]!.AsArray());
        var test = Assert.Single(report["reach"]!["tests"]!.AsArray())!.AsObject();
        Assert.Equal(("tests/Loja.Tests/FechamentoTests.cs", 2), (test["path"]!.GetValue<string>(), test["way"]!["distance"]!.GetValue<int>()));
        // O ponto cego nunca vem vazio: "nenhum dependente" não pode parecer "ninguém usa".
        Assert.Contains(report["reach"]!["blindSpots"]!.AsArray(), spot => spot!["kind"]!.GetValue<string>() == BlindSpotKinds.Approximation);
        Assert.True(report["reach"]!["stale"]!["checked"]!.GetValue<bool>());
        Golden("knowledge-reach.json", reach, s.ProjectId, "0123456789");

        // Um salto é o dependente direto, e a profundidade pedida vale.
        var oneHop = s.Reach("src/Loja/Frete/Tabela.cs", depth: 1)["report"]!;
        Assert.Equal(1, oneHop["reach"]!["depth"]!.GetValue<int>());
        Assert.Empty(oneHop["reach"]!["tests"]!.AsArray());
    }

    [Fact]
    public void O_impacto_diz_indisponivel_sem_a_inteligencia_local_e_recusa_um_alvo_que_nao_serve()
    {
        using var s = new Setup();

        var stopped = s.Reach("src/Loja/Frete/Tabela.cs");
        Assert.Equal("unavailable", stopped["state"]!.GetValue<string>());
        Assert.Null(stopped["report"]);
        Assert.NotEqual("ready", s.Runtime.Probe());

        foreach (var bad in new[] { "../fora.cs", "src//x.cs", "C:/fora.cs", new string('x', ProjectImpact.MaxTarget + 1) })
            Assert.Equal("INVALID_ARGUMENT", s.ReachResponse(bad)["error"]!["code"]!.GetValue<string>());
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
