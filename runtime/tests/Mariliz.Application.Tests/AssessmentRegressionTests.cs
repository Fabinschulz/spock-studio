using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Network;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using System.Net;

namespace Mariliz.Application.Tests;

// A regressão pelo diff: dado o que mudou no git e o mapa de telas e endpoints com a origem no código, quais cenários rodar de novo e
// quais telas mudaram sem cenário. É conta sobre texto: nenhum modelo, nenhum navegador. A medição roda contra um projeto com gabarito
// escrito à mão, com git e o leitor de rotas de verdade.
public sealed class AssessmentRegressionTests : IDisposable
{
    private readonly TempProject _project = new();
    private readonly FakeClock _clock = new();
    private readonly MemoryAudit _audit = new();
    private readonly FakeResolver _resolver = new();
    private readonly FileAssessmentStore _store;
    private readonly QualityAssessmentService _assessments;
    private readonly AssessmentSurfaceService _surface;
    private readonly AssessmentExecutionService _execution;
    private readonly AssessmentRegressionService _regression;
    private readonly string _projectId;

    public AssessmentRegressionTests()
    {
        _store = new FileAssessmentStore(_project.DataDir);
        var engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        _projectId = engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        _resolver.Hosts["localhost"] = [IPAddress.Loopback];
        _assessments = new QualityAssessmentService(engine.Workspace, new GitRepositoryReader(engine.Runner), _store, new EnvironmentPolicy(_resolver),
            new EnvironmentChecker(new NetworkScopeGuard(_resolver), new FakeProbe(), _clock), new AssessmentSecrets(_clock), _clock, _audit);
        _surface = new AssessmentSurfaceService(_assessments, engine.Workspace, engine.Files, new LoopbackAiRuntime(), _store, _clock, _audit,
            new ScenarioExecutor(new FakeBrowserDriver(), new NetworkScopeGuard(_resolver), _store, new AssessmentSecrets(_clock), _clock));
        _execution = new AssessmentExecutionService(_assessments, _store,
            new ScenarioExecutor(new FakeBrowserDriver(), new NetworkScopeGuard(_resolver), _store, new AssessmentSecrets(_clock), _clock), new RunTracker(),
            new FileRunStore(_project.DataDir), new AssessmentSecrets(_clock), _clock, _audit);
        _regression = new AssessmentRegressionService(_surface, _execution, engine.Workspace, new GitChangeReader(engine.Runner, engine.Files), _clock);
    }

    public void Dispose() => _project.Dispose();

    // ---- a conta, sem git nem leitor de rotas ----

    private static SurfaceItem Page(string path, string file, int line, string? module = null) =>
        new(SurfaceKinds.Page, "react-router", path, file, line, SurfaceOrigins.Code, null, true, null, null, module, null, false, "linha");

    private static SurfaceItem Layout(string? path, string file, int line, string? module = null) =>
        new(SurfaceKinds.Layout, "react-router", path, file, line, SurfaceOrigins.Code, null, path is not null, null, null, module, null, false, "linha");

    private static SurfaceItem Endpoint(string method, string path, string file, int line) =>
        new(SurfaceKinds.Endpoint, "aspnet", path, file, line, SurfaceOrigins.Code, method, true, null, null, null, null, false, "linha");

    // Um diff com uma linha mudada: o contexto antes, a linha nova e o contexto depois.
    private static ChangedFile Changed(string path, int line, string status = FileStatuses.Modified) =>
        new(path, null, status, 1, 1, [new DiffHunk(line - 1, null, [new DiffLine(' ', line - 1, line - 1, "a"), new DiffLine('+', null, line, "b"), new DiffLine(' ', line, line + 1, "c")])], null);

    private static PlanScenario Scenario(string id, params PlanStep[] steps) => new(id, id, steps);

    private static PlanStep Open(string path) => new(StepKinds.Open, Path: path);

    private static PlanStep Call(string method, string path) => new(StepKinds.Request, Path: path, Method: method, Status: 200);

    private static AssessmentPlan PlanOf(params PlanScenario[] scenarios) => new(PlanContract.Version, scenarios);

    [Fact]
    public void Linha_mudada_dentro_de_um_item_e_so_dele_e_direta()
    {
        var items = new[] { Page("/a", "src/r.tsx", 10), Page("/b", "src/r.tsx", 20) };

        var selection = RegressionSelector.Select(items, [Changed("src/r.tsx", 21)], true, PlanOf(Scenario("a", Open("/a")), Scenario("b", Open("/b"))));

        var only = Assert.Single(selection.Rerun);
        Assert.Equal(("b", RegressionStrengths.Direct), (only.ScenarioId, only.Strength));
        Assert.Equal(RegressionReasons.Declaration, Assert.Single(only.Because).Reason);
        Assert.Equal(["a"], selection.Untouched);
    }

    [Fact]
    public void Linha_mudada_fora_de_todo_item_afeta_o_arquivo_inteiro_como_relacionado()
    {
        var items = new[] { Page("/a", "src/r.tsx", 10), Page("/b", "src/r.tsx", 20) };

        var selection = RegressionSelector.Select(items, [Changed("src/r.tsx", 3)], true, PlanOf(Scenario("a", Open("/a")), Scenario("b", Open("/b"))));

        Assert.Equal(["a", "b"], selection.Rerun.Select(suggestion => suggestion.ScenarioId));
        Assert.All(selection.Rerun, suggestion => Assert.Equal(RegressionStrengths.Related, suggestion.Strength));
        Assert.Empty(selection.Uncovered);
    }

    [Fact]
    public void O_item_so_possui_as_linhas_ate_o_proximo_item_e_ate_o_teto()
    {
        var items = new[] { Endpoint("GET", "/api/a", "Api.cs", 5) };

        var near = RegressionSelector.Select(items, [Changed("Api.cs", 5 + RegressionSelector.MaxOwnedLines - 1)], true, null);
        var far = RegressionSelector.Select(items, [Changed("Api.cs", 5 + RegressionSelector.MaxOwnedLines)], true, null);

        Assert.Equal(RegressionReasons.Declaration, Assert.Single(near.Changed).Reason);
        Assert.Equal(RegressionReasons.File, Assert.Single(far.Changed).Reason);
    }

    [Fact]
    public void Linha_apagada_marca_o_lugar_onde_ela_estava()
    {
        var items = new[] { Page("/a", "src/r.tsx", 10), Page("/b", "src/r.tsx", 20) };
        var removal = new ChangedFile("src/r.tsx", null, FileStatuses.Modified, 0, 1,
            [new DiffHunk(19, null, [new DiffLine(' ', 19, 19, "x"), new DiffLine('-', 20, null, "y"), new DiffLine(' ', 21, 20, "z")])], null);

        var selection = RegressionSelector.Select(items, [removal], true, null);

        Assert.Equal(RegressionReasons.Declaration, Assert.Single(selection.Changed).Reason);
        Assert.Equal("/b", selection.Changed[0].Item.Path);
    }

    [Fact]
    public void O_arquivo_do_componente_da_rota_liga_a_tela_mesmo_sem_tocar_o_arquivo_de_rotas()
    {
        var items = new[] { Page("/pedidos", "src/routes.tsx", 4, "src/pages/Pedidos.tsx") };

        var selection = RegressionSelector.Select(items, [Changed("src/pages/Pedidos.tsx", 3)], true, PlanOf(Scenario("p", Open("/pedidos"))));

        var because = Assert.Single(Assert.Single(selection.Rerun).Because);
        Assert.Equal((RegressionReasons.Component, "src/pages/Pedidos.tsx"), (because.Reason, because.ChangedFile));
    }

    [Fact]
    public void Arquivo_de_rotas_apagado_marca_os_itens_como_removidos()
    {
        var items = new[] { Page("/a", "src/r.tsx", 10) };

        var selection = RegressionSelector.Select(items, [new ChangedFile("src/r.tsx", null, FileStatuses.Deleted, 0, 5, [], null)], true, PlanOf(Scenario("a", Open("/a"))));

        Assert.Equal(RegressionReasons.Removed, Assert.Single(selection.Changed).Reason);
        Assert.Equal(RegressionStrengths.Direct, Assert.Single(selection.Rerun).Strength);
    }

    [Fact]
    public void Rota_com_parametro_casa_com_o_caminho_concreto_do_cenario_e_a_consulta_nao_conta()
    {
        var items = new[] { Page("/pedidos/:id", "src/r.tsx", 10), Endpoint("GET", "/api/pedidos/{id}", "Api.cs", 4) };
        var plan = PlanOf(Scenario("tela", Open("/pedidos/12?aba=itens")), Scenario("api", Call("GET", "/api/pedidos/7")), Scenario("outra", Open("/clientes")));

        var selection = RegressionSelector.Select(items, [Changed("src/r.tsx", 10), Changed("Api.cs", 5)], true, plan);

        Assert.Equal(["api", "tela"], selection.Rerun.Select(suggestion => suggestion.ScenarioId).Order());
        Assert.Equal(["outra"], selection.Untouched);
    }

    [Fact]
    public void O_metodo_do_endpoint_separa_a_leitura_da_escrita_e_a_escrita_declarada_conta()
    {
        var items = new[] { Endpoint("GET", "/api/pedidos", "Api.cs", 3), Endpoint("POST", "/api/pedidos", "Api.cs", 8) };
        var plan = PlanOf(
            Scenario("le", Call("GET", "/api/pedidos")),
            new PlanScenario("cria", "cria", [Call("POST", "/api/pedidos")], [new DeclaredWrite("POST", "/api/pedidos")]));

        var read = RegressionSelector.Select(items, [Changed("Api.cs", 4)], true, plan);
        var write = RegressionSelector.Select(items, [Changed("Api.cs", 9)], true, plan);

        Assert.Equal(["le"], read.Rerun.Where(suggestion => suggestion.Strength == RegressionStrengths.Direct).Select(suggestion => suggestion.ScenarioId));
        Assert.Equal(["cria"], write.Rerun.Where(suggestion => suggestion.Strength == RegressionStrengths.Direct).Select(suggestion => suggestion.ScenarioId));
    }

    [Fact]
    public void Moldura_que_mudou_no_proprio_codigo_afeta_as_telas_depois_dela_como_relacionadas()
    {
        var items = new[] { Layout("/", "src/r.tsx", 7, "src/Shell.tsx"), Page("/pedidos", "src/r.tsx", 12), Page("/fora", "src/outro.tsx", 3) };
        var plan = PlanOf(Scenario("p", Open("/pedidos")), Scenario("f", Open("/fora")));

        var selection = RegressionSelector.Select(items, [Changed("src/Shell.tsx", 1)], true, plan);

        Assert.Equal(["p"], selection.Rerun.Select(suggestion => suggestion.ScenarioId));
        Assert.Equal(RegressionStrengths.Related, Assert.Single(selection.Rerun).Strength);
        Assert.Equal(RegressionReasons.Layout, Assert.Single(selection.Rerun).Because[0].Reason);
        Assert.Equal(["f"], selection.Untouched);
    }

    [Fact]
    public void Moldura_com_o_arquivo_tocado_fora_dela_nao_arrasta_as_telas()
    {
        var items = new[] { Layout("/", "src/r.tsx", 7), Page("/pedidos", "src/r.tsx", 12), Page("/z", "src/r.tsx", 40) };

        var selection = RegressionSelector.Select(items, [Changed("src/r.tsx", 41)], true, null);

        Assert.DoesNotContain(selection.Changed, entry => entry.Reason == RegressionReasons.Layout);
    }

    [Fact]
    public void Tela_que_mudou_sem_cenario_aparece_como_sem_cobertura_e_a_com_cenario_nao()
    {
        var items = new[] { Page("/a", "src/r.tsx", 10), Page("/b", "src/r.tsx", 20), Page("/c", "src/r.tsx", 30) };

        var selection = RegressionSelector.Select(items, [Changed("src/r.tsx", 11), Changed("src/r.tsx", 21)], true, PlanOf(Scenario("a", Open("/a"))));

        Assert.Equal(["/b"], selection.Uncovered.Select(entry => entry.Item.Path));
    }

    [Fact]
    public void Sem_plano_nao_ha_cenario_a_sugerir_e_as_telas_que_mudaram_ficam_sem_cobertura()
    {
        var items = new[] { Page("/a", "src/r.tsx", 10) };

        var selection = RegressionSelector.Select(items, [Changed("src/r.tsx", 10)], true, null);

        Assert.Empty(selection.Rerun);
        Assert.Equal(["/a"], selection.Uncovered.Select(entry => entry.Item.Path));
    }

    [Fact]
    public void Item_de_caminho_montado_em_execucao_nao_vira_sem_cobertura_e_e_contado()
    {
        var dynamic = new SurfaceItem(SurfaceKinds.Page, "react-router", null, "src/r.tsx", 10, SurfaceOrigins.Code, null, false, "`/p/${id}`", null, null, null, false, "linha");

        var selection = RegressionSelector.Select([dynamic], [Changed("src/r.tsx", 10)], true, PlanOf(Scenario("a", Open("/p/1"))));

        Assert.Empty(selection.Uncovered);
        Assert.Empty(selection.Rerun);
        Assert.Equal(1, selection.Unmatchable);
    }

    [Fact]
    public void Impacto_direto_e_fato_com_confianca_alta_e_diz_de_onde_veio_e_quais_cenarios_o_cobrem()
    {
        var items = new[] { Page("/a", "src/r.tsx", 10), Page("/b", "src/r.tsx", 20) };

        var selection = RegressionSelector.Select(items, [Changed("src/r.tsx", 11), Changed("src/r.tsx", 21)], true, PlanOf(Scenario("a", Open("/a"))));

        var covered = Assert.Single(selection.Impact, entry => entry.Item.Path == "/a");
        Assert.Equal((ImpactNatures.Fact, ImpactConfidences.High), (covered.Nature, covered.Confidence));
        Assert.Equal([ImpactSources.DiffLines, ImpactSources.RouteMap], covered.Sources);
        Assert.Equal(["a"], covered.ScenarioIds);
        var gap = Assert.Single(selection.Impact, entry => entry.Item.Path == "/b");
        Assert.Empty(gap.ScenarioIds);
    }

    [Fact]
    public void Impacto_por_relacao_e_inferencia_com_confianca_media_e_nao_cita_a_linha()
    {
        var items = new[] { Page("/a", "src/r.tsx", 10) };

        var selection = RegressionSelector.Select(items, [Changed("src/r.tsx", 3)], true, PlanOf(Scenario("a", Open("/a"))));

        var related = Assert.Single(selection.Impact);
        Assert.Equal((ImpactNatures.Inference, ImpactConfidences.Medium, RegressionReasons.File), (related.Nature, related.Confidence, related.Reason));
        Assert.Equal([ImpactSources.DiffFile, ImpactSources.RouteMap], related.Sources);
    }

    [Fact]
    public void Item_de_caminho_montado_em_execucao_e_desconhecido_e_nao_entra_no_impacto()
    {
        var dynamic = new SurfaceItem(SurfaceKinds.Page, "react-router", null, "src/r.tsx", 10, SurfaceOrigins.Code, null, false, "`/p/${id}`", null, null, null, false, "linha");

        var selection = RegressionSelector.Select([dynamic], [Changed("src/r.tsx", 10)], true, PlanOf(Scenario("a", Open("/p/1"))));

        Assert.Empty(selection.Impact);
        var unknown = Assert.Single(selection.Unknown);
        Assert.Equal(("src/r.tsx", 10), (unknown.File, unknown.Line));
    }

    [Fact]
    public void O_curinga_sozinho_nao_casa_com_toda_tela_do_plano()
    {
        var items = new[] { Page("*", "src/r.tsx", 10) };

        var selection = RegressionSelector.Select(items, [Changed("src/r.tsx", 10)], true, PlanOf(Scenario("a", Open("/qualquer"))));

        Assert.Empty(selection.Rerun);
    }

    [Fact]
    public void Sem_linha_confiavel_so_o_arquivo_e_o_componente_valem()
    {
        var items = new[] { Page("/a", "src/r.tsx", 10, "src/A.tsx"), Page("/b", "src/r.tsx", 20) };

        var selection = RegressionSelector.Select(items, [Changed("src/r.tsx", 21)], false, PlanOf(Scenario("b", Open("/b"))));

        Assert.All(selection.Changed, entry => Assert.Equal(RegressionReasons.File, entry.Reason));
        Assert.Equal(RegressionStrengths.Related, Assert.Single(selection.Rerun).Strength);
    }

    [Fact]
    public void O_que_veio_da_aplicacao_aberta_nao_entra_na_conta()
    {
        var observed = new SurfaceItem(SurfaceKinds.Page, SurfaceFrameworks.Browser, "/a", null, 0, SurfaceOrigins.Observed, null, true, null, null, null, null, false, "vista");

        var selection = RegressionSelector.Select([observed], [Changed("src/r.tsx", 1)], true, PlanOf(Scenario("a", Open("/a"))));

        Assert.Empty(selection.Changed);
    }

    [Fact]
    public void A_mesma_entrada_da_sempre_a_mesma_resposta()
    {
        var items = new[] { Page("/a", "src/r.tsx", 10), Page("/b", "src/r.tsx", 20), Endpoint("GET", "/api/a", "Api.cs", 3) };
        var plan = PlanOf(Scenario("b", Open("/b")), Scenario("a", Open("/a"), Call("GET", "/api/a")));
        ChangedFile[] files = [Changed("Api.cs", 4), Changed("src/r.tsx", 11)];

        var first = System.Text.Json.JsonSerializer.Serialize(RegressionSelector.Select(items, files, true, plan));
        var second = System.Text.Json.JsonSerializer.Serialize(RegressionSelector.Select(items, files.Reverse().ToArray(), true, plan));

        Assert.Equal(first, second);
    }

    // ---- o projeto com gabarito, de ponta a ponta ----

    private const string Routes = """
        import { RouteObject } from 'react-router';
        import { Shell } from './layout/Shell';
        import { Home } from './pages/Home';
        import { Pedidos } from './pages/Pedidos';
        import { PedidoDetalhe } from './pages/PedidoDetalhe';
        import { Clientes } from './pages/Clientes';
        import { Relatorios } from './pages/Relatorios';
        export const routes: RouteObject[] = [
          {
            path: '/',
            element: <Shell />,
            children: [
              { index: true, element: <Home /> },
              { path: 'pedidos', element: <Pedidos /> },
              { path: 'pedidos/:id', element: <PedidoDetalhe /> },
            ],
          },
          { path: '/clientes', element: <Clientes /> },
          { path: '/relatorios', element: <Relatorios /> },
        ];
        """;

    private const string Api = """
        var app = builder.Build();
        var api = app.MapGroup("/api");
        api.MapGet("/pedidos", () =>
        {
            var itens = Repositorio.Listar();
            return itens;
        });
        api.MapPost("/pedidos", (Pedido p) =>
        {
            Repositorio.Salvar(p);
            return Results.Created();
        });
        api.MapGet("/clientes", () => Repositorio.Clientes());
        """;

    private const string Scenarios = """
        { "contract": "quality.plan.v1", "scenarios": [
          { "id": "home", "title": "Inicio abre", "steps": [
            { "kind": "open", "path": "/" }, { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Inicio" } } ] },
          { "id": "pedidos", "title": "Pedidos abre", "steps": [
            { "kind": "open", "path": "/pedidos" }, { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Pedidos" } } ] },
          { "id": "detalhe", "title": "Detalhe do pedido abre", "steps": [
            { "kind": "open", "path": "/pedidos/12" }, { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Pedido" } } ] },
          { "id": "clientes", "title": "Clientes abre", "steps": [
            { "kind": "open", "path": "/clientes" }, { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Clientes" } } ] },
          { "id": "api-pedidos", "title": "A lista de pedidos responde", "steps": [
            { "kind": "request", "method": "GET", "path": "/api/pedidos", "status": 200 } ] },
          { "id": "novo-pedido", "title": "Criar um pedido pela API", "writes": [ { "method": "POST", "path": "/api/pedidos" } ], "steps": [
            { "kind": "request", "method": "POST", "path": "/api/pedidos", "status": 201, "body": "{\"item\":\"a\"}" } ] }
        ] }
        """;

    private async Task<string> ProjectWithGabarito(bool withPlan = true)
    {
        _project.Write("web/src/routes.tsx", Routes);
        _project.Write("web/src/layout/Shell.tsx", "export const Shell = () => <div>shell</div>;\n");
        foreach (var name in new[] { "Home", "Pedidos", "PedidoDetalhe", "Clientes", "Relatorios" })
            _project.Write($"web/src/pages/{name}.tsx", $"export const {name} = () => <main>{name}</main>;\n");
        _project.Write("web/src/shared/format.ts", "export const brl = (v: number) => `R$ ${v}`;\n");
        _project.Write("api/Program.cs", Api);
        _project.Git("init", "-b", "main");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "base");

        var id = (await _assessments.CreateAsync(_projectId, new EnvironmentInput(EnvironmentKinds.Local, "http://localhost:3000", [], [], false), CancellationToken.None)).Assessment.Id;
        if (withPlan) Assert.True(_execution.SetPlan(_projectId, id, JsonNode.Parse(Scenarios)).Accepted);
        await _surface.ScanAsync(_projectId, id, CancellationToken.None);
        return id;
    }

    private void Edit(string path, string from, string to)
    {
        var text = File.ReadAllText(Path.Combine(_project.Root, path));
        Assert.Contains(from, text);
        _project.Write(path, text.Replace(from, to));
    }

    // Cada mudança: o que muda no código, os cenários que o gabarito manda rodar ("must") e os que ele aceita como contexto ("may").
    private sealed record Change(string Name, string File, string From, string To, string[] Must, string[] May);

    private static readonly Change[] Gabarito =
    [
        new("tela de pedidos", "web/src/pages/Pedidos.tsx", "<main>Pedidos</main>", "<main>Pedidos!</main>", ["pedidos"], []),
        new("tela de clientes", "web/src/pages/Clientes.tsx", "<main>Clientes</main>", "<main>Clientes!</main>", ["clientes"], []),
        new("rota de clientes", "web/src/routes.tsx", "element: <Clientes /> }", "element: <Clientes />, id: 'c' }", ["clientes"], []),
        new("leitura de pedidos na API", "api/Program.cs", "Repositorio.Listar()", "Repositorio.Listar().Take(10)", ["api-pedidos"], []),
        new("escrita de pedidos na API", "api/Program.cs", "Repositorio.Salvar(p)", "Repositorio.Salvar(p, true)", ["novo-pedido"], []),
        new("moldura", "web/src/layout/Shell.tsx", "<div>shell</div>", "<div>shell!</div>", [], ["home", "pedidos", "detalhe"]),
        // O formato é importado pela tela de pedidos, mas não é o componente da rota: o motor não vê essa ligação (o limite medido).
        new("utilitario compartilhado", "web/src/shared/format.ts", "R$ ${v}", "R$ ${v},00", ["pedidos"], []),
        new("tela sem cenario", "web/src/pages/Relatorios.tsx", "<main>Relatorios</main>", "<main>Relatorios!</main>", [], [])
    ];

    [Fact]
    public async Task Medicao_contra_o_gabarito_do_projeto_de_exemplo()
    {
        var id = await ProjectWithGabarito();
        var found = 0;
        var must = 0;
        var suggested = 0;
        var useful = 0;
        var extra = new List<string>();
        var missed = new List<string>();
        var totalScenarios = JsonNode.Parse(Scenarios)!["scenarios"]!.AsArray().Count;

        foreach (var change in Gabarito)
        {
            Edit(change.File, change.From, change.To);
            var suggestion = await _regression.SuggestAsync(_projectId, id, null, CancellationToken.None);
            _project.Git("checkout", "--", ".");

            var rerun = suggestion.Rerun.Select(item => item.ScenarioId).ToHashSet();
            must += change.Must.Length;
            found += change.Must.Count(rerun.Contains);
            missed.AddRange(change.Must.Where(name => !rerun.Contains(name)).Select(name => $"{change.Name}: {name}"));
            suggested += rerun.Count;
            useful += rerun.Count(name => change.Must.Contains(name) || change.May.Contains(name));
            extra.AddRange(rerun.Where(name => !change.Must.Contains(name) && !change.May.Contains(name)).Select(name => $"{change.Name}: {name}"));
            // Quem o gabarito manda rodar vem como direto; o que é só contexto, como relacionado.
            Assert.All(suggestion.Rerun.Where(item => change.Must.Contains(item.ScenarioId)), item => Assert.Equal(RegressionStrengths.Direct, item.Strength));
        }

        // 5 das 6 execuções que o gabarito manda: o utilitário compartilhado é o que o motor não vê.
        Assert.Equal(["utilitario compartilhado: pedidos"], missed);
        Assert.Equal((5, 6), (found, must));
        // A moldura arrasta a tela de clientes, que está no mesmo arquivo depois dela mas fora dela: o falso positivo medido.
        Assert.Equal(["moldura: clientes"], extra);
        // Rodar tudo em cada mudança seria 8 x 6 = 48 execuções; o motor sugere 9, das quais 8 o gabarito aceita.
        Assert.Equal((9, 8, 48), (suggested, useful, Gabarito.Length * totalScenarios));
    }

    [Fact]
    public async Task Tela_alterada_sem_cenario_aparece_sem_cobertura_com_arquivo_e_linha()
    {
        var id = await ProjectWithGabarito();
        Edit("web/src/pages/Relatorios.tsx", "<main>Relatorios</main>", "<main>Relatorios!</main>");

        var suggestion = await _regression.SuggestAsync(_projectId, id, null, CancellationToken.None);

        var uncovered = Assert.Single(suggestion.Uncovered);
        Assert.Equal(("/relatorios", "web/src/routes.tsx"), (uncovered.Item.Path, uncovered.Item.File));
        Assert.True(uncovered.Item.Line > 0);
        Assert.Equal(RegressionReasons.Component, uncovered.Reason);
        Assert.Empty(suggestion.Rerun);
        Assert.Equal(6, suggestion.Untouched.Count);
    }

    [Fact]
    public async Task Contra_uma_base_so_o_arquivo_e_o_componente_valem_e_a_resposta_diz_isso()
    {
        var id = await ProjectWithGabarito();
        _project.Git("checkout", "-b", "mudanca");
        Edit("web/src/routes.tsx", "element: <Clientes /> }", "element: <Clientes />, id: 'c' }");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "rota");

        var suggestion = await _regression.SuggestAsync(_projectId, id, "main", CancellationToken.None);

        Assert.Equal((RegressionSources.Branch, "main"), (suggestion.Source, suggestion.Base));
        Assert.All(suggestion.Changed, entry => Assert.Equal(RegressionReasons.File, entry.Reason));
        Assert.Contains(suggestion.Limitations, limit => limit.Contains("não as do commit"));
        Assert.DoesNotContain(suggestion.Rerun, item => item.Strength == RegressionStrengths.Direct);
        Assert.Equal(1, suggestion.ChangedFiles);
    }

    [Fact]
    public async Task Sem_o_mapa_de_rotas_a_resposta_pede_para_le_lo_e_a_base_invalida_e_recusada()
    {
        _project.Write("a.txt", "x");
        _project.Git("init", "-b", "main");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "base");
        var id = (await _assessments.CreateAsync(_projectId, new EnvironmentInput(EnvironmentKinds.Local, "http://localhost:3000", [], [], false), CancellationToken.None)).Assessment.Id;

        var noMap = await Assert.ThrowsAsync<EngineException>(() => _regression.SuggestAsync(_projectId, id, null, CancellationToken.None));
        Assert.Equal("REGRESSION_NO_MAP", noMap.Code);

        await _surface.ScanAsync(_projectId, id, CancellationToken.None);
        await Assert.ThrowsAsync<EngineException>(() => _regression.SuggestAsync(_projectId, id, "--upload-pack=x", CancellationToken.None));
        await Assert.ThrowsAsync<EngineException>(() => _regression.SuggestAsync("p-000000000000", id, null, CancellationToken.None));
    }

    [Fact]
    public async Task Avaliacao_sem_plano_so_lista_o_que_mudou_e_diz_que_nao_ha_plano()
    {
        var id = await ProjectWithGabarito(withPlan: false);
        Edit("web/src/pages/Pedidos.tsx", "<main>Pedidos</main>", "<main>Pedidos!</main>");

        var suggestion = await _regression.SuggestAsync(_projectId, id, null, CancellationToken.None);

        Assert.Null(suggestion.PlanHash);
        Assert.Empty(suggestion.Rerun);
        Assert.Equal(["/pedidos"], suggestion.Uncovered.Select(entry => entry.Item.Path));
        Assert.Contains(suggestion.Limitations, limit => limit.Contains("não tem plano"));
    }

    [Fact]
    public async Task O_protocolo_devolve_a_sugestao_no_formato_do_contrato_e_so_le()
    {
        var id = await ProjectWithGabarito();
        Edit("web/src/pages/Pedidos.tsx", "<main>Pedidos</main>", "<main>Pedidos!</main>");
        var session = new EngineSession("test", workspace: new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir)),
            qualityAssessment: _assessments, qualityExecution: _execution, qualitySurface: _surface, qualityRegression: _regression);
        var before = Directory.GetFiles(Path.Combine(_project.DataDir, "projects", _projectId, "assessments", id)).Select(Path.GetFileName).Order().ToList();

        var reply = session.Handle(new JsonObject
        {
            ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = ProtocolMethods.QualityAssessmentRegression,
            ["params"] = new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id }
        }.ToJsonString()).Response;

        var result = reply["result"]!.AsObject();
        Assert.Equal("quality.regression.v1", result["regression"]!["contract"]!.GetValue<string>());
        Assert.Equal("pedidos", result["regression"]!["rerun"]![0]!["scenarioId"]!.GetValue<string>());
        Assert.Contains(ProtocolMethods.QualityAssessmentRegression, ProtocolMethods.QualityAssessment);
        Assert.Contains(ProtocolMethods.QualityAssessmentRegression, ProtocolMethods.Slow);
        // Só leitura: nada novo na pasta da avaliação.
        Assert.Equal(before, Directory.GetFiles(Path.Combine(_project.DataDir, "projects", _projectId, "assessments", id)).Select(Path.GetFileName).Order().ToList());
        var text = GoldenFixtures.Normalize(result, _projectId, Path.GetFileName(_project.Root)).ToJsonString();
        GoldenFixtures.Check("quality-assessment-regression", JsonNode.Parse(System.Text.RegularExpressions.Regex.Replace(text, "asm-[0-9a-f]{12}", "asm-000000000000"))!);
    }
}
