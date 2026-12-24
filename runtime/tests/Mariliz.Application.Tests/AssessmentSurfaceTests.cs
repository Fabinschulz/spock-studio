using System.Net;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Network;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O mapa de rotas, telas e endpoints lido do código, de ponta a ponta: os arquivos passam pelas regras de conhecimento, o texto vai ao
// Python de verdade e o resultado volta com arquivo e linha de cada item. Nenhum modelo é chamado.
public sealed class AssessmentSurfaceTests : IDisposable
{
    private readonly TempProject _project = new();
    private readonly FakeClock _clock = new();
    private readonly MemoryAudit _audit = new();
    private readonly FakeResolver _resolver = new();
    private readonly FileAssessmentStore _store;
    private readonly LoopbackAiRuntime _runtime = new();
    private readonly FakeBrowserDriver _driver = new();
    private readonly QualityAssessmentService _assessments;
    private readonly AssessmentSurfaceService _surface;
    private readonly string _projectId;

    public AssessmentSurfaceTests()
    {
        _store = new FileAssessmentStore(_project.DataDir);
        var engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        _projectId = engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        _resolver.Hosts["localhost"] = [IPAddress.Loopback];
        _assessments = new QualityAssessmentService(engine.Workspace, new GitRepositoryReader(engine.Runner), _store, new EnvironmentPolicy(_resolver),
            new EnvironmentChecker(new NetworkScopeGuard(_resolver), new FakeProbe(), _clock), new AssessmentSecrets(_clock), _clock, _audit);
        _surface = new AssessmentSurfaceService(_assessments, engine.Workspace, engine.Files, _runtime, _store, _clock, _audit,
            new ScenarioExecutor(_driver, new NetworkScopeGuard(_resolver), _store, new AssessmentSecrets(_clock), _clock));
    }

    public void Dispose() => _project.Dispose();

    private async Task<string> NewAssessment() =>
        (await _assessments.CreateAsync(_projectId, new EnvironmentInput(EnvironmentKinds.Local, "http://localhost:3000", [], [], false), CancellationToken.None)).Assessment.Id;

    private void WriteApp()
    {
        _project.Write("web/src/shared/paths.ts", "export const paths = { home: '/', pedidos: '/pedidos', clientes: '/clientes' } as const;\n");
        _project.Write("web/src/routes.tsx",
            "import { RouteObject } from 'react-router';\nimport { paths } from './shared/paths';\n"
            + "export const routes: RouteObject[] = [\n"
            + "  { path: paths.home, element: <Home /> },\n"
            + "  { path: paths.pedidos, element: <Pedidos /> },\n"
            + "  { path: paths.clientes, element: <Clientes /> },\n"
            + "  { path: `/p/${id}`, element: <Dinamica /> },\n"
            + "];\n");
        _project.Write("api/Program.cs", "var app = builder.Build();\napp.MapGet(\"/saude\", () => \"ok\");\nvar api = app.MapGroup(\"/api\");\napi.MapGet(\"/pedidos\", () => 1);\napi.MapPost(\"/pedidos\", () => 1);\n");
    }

    [Fact]
    public async Task O_mapa_traz_telas_e_endpoints_com_arquivo_e_linha_e_origem_codigo()
    {
        WriteApp();
        var id = await NewAssessment();

        var map = await _surface.ScanAsync(_projectId, id, CancellationToken.None);

        var pages = map.Items.Where(item => item.Kind == SurfaceKinds.Page).ToList();
        Assert.Equal(["/", "/clientes", "/pedidos"], pages.Where(item => item.Resolved).Select(item => item.Path).Order(StringComparer.Ordinal));
        Assert.Equal(("web/src/routes.tsx", 4), (pages.First(item => item.Path == "/").File, pages.First(item => item.Path == "/").Line));
        var endpoints = map.Items.Where(item => item.Kind == SurfaceKinds.Endpoint).Select(item => $"{item.Method} {item.Path}").Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["GET /api/pedidos", "GET /saude", "POST /api/pedidos"], endpoints);
        Assert.All(map.Items, item => Assert.Equal(SurfaceOrigins.Code, item.Origin));
        Assert.Equal((3, 3, 1), (map.Counts.Pages - map.Counts.Unresolved, map.Counts.Endpoints, map.Counts.Unresolved));
        var dynamic = Assert.Single(map.Items, item => !item.Resolved);
        Assert.Null(dynamic.Path);
        Assert.Contains("/p/", dynamic.Expression);
        Assert.Contains(map.Limitations, limit => limit.Contains("ainda não foi lida"));
    }

    [Fact]
    public async Task O_mapa_fica_gravado_e_so_o_projeto_autorizado_le()
    {
        WriteApp();
        var id = await NewAssessment();

        await _surface.ScanAsync(_projectId, id, CancellationToken.None);
        var read = _surface.Get(_projectId, id);

        Assert.NotNull(read);
        Assert.Equal(id, read!.AssessmentId);
        Assert.True(File.Exists(Path.Combine(_project.DataDir, "projects", _projectId, "assessments", id, "surface.json")));
        Assert.Contains(_audit.Entries, entry => entry.Action == Audit.AuditActions.QualityAssessmentSurfaceScanned);
        await Assert.ThrowsAsync<EngineException>(() => _surface.ScanAsync("p-000000000000", id, CancellationToken.None));
        _assessments.Cancel(_projectId, id);
        await Assert.ThrowsAsync<EngineException>(() => _surface.ScanAsync(_projectId, id, CancellationToken.None));
    }

    [Fact]
    public async Task Arquivo_ignorado_com_segredo_ou_de_teste_nao_entra_no_mapa()
    {
        _project.Write(".gitignore", "web/gerado/\n");
        _project.Write("web/gerado/rotas.tsx", "import { RouteObject } from 'react-router';\nexport const r: RouteObject[] = [{ path: '/gerado', element: <A /> }];\n");
        _project.Write("web/src/segredo.tsx",
            "import { RouteObject } from 'react-router';\nconst chave = 'AKIAIOSFODNN7EXAMPLE';\nexport const r: RouteObject[] = [{ path: '/com-segredo', element: <A /> }];\n");
        _project.Write("web/src/rotas.test.tsx", "import { createMemoryRouter } from 'react-router';\nconst r = createMemoryRouter([{ path: '/so-no-teste', element: <A /> }]);\n");
        _project.Write("web/node_modules/lib/rotas.tsx", "import { RouteObject } from 'react-router';\nexport const r: RouteObject[] = [{ path: '/dependencia', element: <A /> }];\n");
        _project.Write("web/src/real.tsx", "import { RouteObject } from 'react-router';\nexport const r: RouteObject[] = [{ path: '/real', element: <A /> }];\n");
        var id = await NewAssessment();

        var map = await _surface.ScanAsync(_projectId, id, CancellationToken.None);

        Assert.Equal(["/real"], map.Items.Select(item => item.Path));
    }

    [Fact]
    public async Task O_protocolo_varre_e_le_o_mapa_e_o_metodo_de_varredura_e_lento()
    {
        WriteApp();
        var id = await NewAssessment();
        var session = new EngineSession("test", workspace: new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir)),
            qualityAssessment: _assessments, qualityExecution: NewExecution(), qualitySurface: _surface);
        var target = new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id };

        var before = Call(session, ProtocolMethods.QualityAssessmentMapGet, target.DeepClone().AsObject());
        var scanned = Call(session, ProtocolMethods.QualityAssessmentMapScan, target.DeepClone().AsObject());
        var after = Call(session, ProtocolMethods.QualityAssessmentMapGet, target.DeepClone().AsObject());

        Assert.Null(before["result"]!["map"]);
        // Quatro telas (uma com caminho montado em tempo de execução) e três endpoints.
        Assert.Equal(4, scanned["result"]!["map"]!["counts"]!["pages"]!.GetValue<int>());
        Assert.Equal(3, scanned["result"]!["map"]!["counts"]!["endpoints"]!.GetValue<int>());
        Assert.Equal(scanned["result"]!["map"]!["items"]!.AsArray().Count, after["result"]!["map"]!["items"]!.AsArray().Count);
        Assert.Contains(ProtocolMethods.QualityAssessmentMapScan, ProtocolMethods.QualityAssessment);
        Assert.Contains(ProtocolMethods.QualityAssessmentMapScan, ProtocolMethods.Slow);
        Assert.DoesNotContain(ProtocolMethods.QualityAssessmentMapGet, ProtocolMethods.Slow);
    }

    [Fact]
    public async Task O_protocolo_devolve_o_mapa_com_as_duas_origens_e_o_cruzamento_no_formato_do_contrato()
    {
        WriteApp();
        Site(new() { ["/"] = ("/", "Início", [Base + "/pedidos", Base + "/ausente"]), ["/pedidos"] = ("/pedidos", "Pedidos", []), ["/nova"] = ("/nova", "Nova", []) });
        var id = await NewAssessment();
        var session = new EngineSession("test", workspace: new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir)),
            qualityAssessment: _assessments, qualityExecution: NewExecution(), qualitySurface: _surface);
        var target = new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id };

        Call(session, ProtocolMethods.QualityAssessmentMapScan, target.DeepClone().AsObject());
        var observed = Call(session, ProtocolMethods.QualityAssessmentMapObserve, target.DeepClone().AsObject());

        var map = observed["result"]!["map"]!;
        Assert.Equal(["/", "/pedidos"], map["comparison"]!["confirmed"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Contains(map["items"]!.AsArray(), item => item!["kind"]!.GetValue<string>() == SurfaceKinds.BrokenLink);
        var text = GoldenFixtures.Normalize(observed["result"]!.AsObject(), _projectId, Path.GetFileName(_project.Root)).ToJsonString();
        GoldenFixtures.Check("quality-assessment-map", JsonNode.Parse(System.Text.RegularExpressions.Regex.Replace(text, "asm-[0-9a-f]{12}", "asm-000000000000"))!);
    }

    private AssessmentExecutionService NewExecution() => new(_assessments, _store,
        new ScenarioExecutor(new FakeBrowserDriver(), new NetworkScopeGuard(_resolver), _store, new AssessmentSecrets(_clock), _clock), new RunTracker(),
        new FileRunStore(_project.DataDir), new AssessmentSecrets(_clock), _clock, _audit);

    private static JsonObject Call(EngineSession session, string method, JsonObject parameters) =>
        session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;

    // ---- a aplicação aberta ----

    private const string Base = "http://localhost:3000";

    // Um site de mentira: cada caminho tem o endereço em que a página para, o título e os links. Caminho fora da tabela não abre.
    private void Site(Dictionary<string, (string Final, string Title, string[] Links)> pages)
    {
        _driver.OnStep = (_, step, _) =>
            Task.FromResult(pages.ContainsKey(new Uri(step.Url!).AbsolutePath) ? new BrowserStepResult(StepStates.Done) : new BrowserStepResult(StepStates.Unmet, "EXPECTATION_NOT_MET"));
        _driver.PageFactory = page => page.Observe = open =>
        {
            var found = pages[new Uri(open!.Url!).AbsolutePath];
            return new PageObservation(Base + found.Final, found.Title, found.Links);
        };
    }

    [Fact]
    public async Task O_rastreio_so_abre_paginas_segue_links_do_mesmo_endereco_e_marca_o_que_nao_abre()
    {
        Site(new()
        {
            ["/"] = ("/", "Início", [Base + "/pedidos?aba=1#topo", Base + "/antiga", Base + "/ausente", "https://fora.example/x", "mailto:a@b.test", Base + "/manual.pdf", Base + "/pedidos/"]),
            ["/pedidos"] = ("/pedidos", "Pedidos", [Base + "/", Base + "/pedidos/7"]),
            ["/pedidos/7"] = ("/pedidos/7", "Pedido 7", []),
            ["/antiga"] = ("/nova", "Nova", [])
        });
        var id = await NewAssessment();

        var map = await _surface.ObserveAsync(_projectId, id, CancellationToken.None);

        var pages = map.Items.Where(item => item.Kind == SurfaceKinds.Page).Select(item => item.Path).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["/", "/nova", "/pedidos", "/pedidos/7"], pages);
        var redirect = Assert.Single(map.Items, item => item.Kind == SurfaceKinds.Redirect);
        Assert.Equal(("/antiga", "/nova"), (redirect.Path, redirect.Target));
        var broken = Assert.Single(map.Items, item => item.Kind == SurfaceKinds.BrokenLink);
        Assert.Equal(("/ausente", "/"), (broken.Path, broken.From));
        Assert.All(map.Items, item => Assert.Equal((SurfaceOrigins.Observed, null), (item.Origin, item.File)));
        Assert.Equal(1, map.Observation!.OtherOrigins);
        Assert.False(map.Observation.Truncated);
        // Só leitura: o navegador recebeu passos de abrir, nenhum declarou escrita e nada foi clicado nem digitado.
        var page = Assert.Single(_driver.Pages);
        Assert.Empty(page.Writes);
        Assert.All(page.Steps, step => Assert.Equal(StepKinds.Open, step.Kind));
        Assert.DoesNotContain(page.Steps, step => step.Url!.Contains("manual.pdf") || step.Url.Contains('#') || step.Url.Contains("aba=1"));
        Assert.True(_driver.SessionDisposed);
        Assert.Contains(map.Limitations, limit => limit.Contains("sem login"));
    }

    [Fact]
    public async Task O_rastreio_para_no_teto_de_paginas_e_diz_que_cortou()
    {
        var chain = Enumerable.Range(0, 60).ToDictionary(n => n == 0 ? "/" : $"/p{n}", n => (n == 0 ? "/" : $"/p{n}", $"Página {n}", new[] { $"{Base}/p{n + 1}" }));
        Site(chain);
        var id = await NewAssessment();

        var map = await _surface.ObserveAsync(_projectId, id, CancellationToken.None);

        // A cadeia é funda demais para o limite de níveis: para nele, antes do teto de páginas.
        Assert.Equal(AssessmentSurfaceService.MaxDepth + 1, map.Observation!.PagesVisited);
        Assert.False(map.Observation.Truncated);
        Assert.Equal(AssessmentSurfaceService.MaxDepth + 1, map.Items.Count(item => item.Kind == SurfaceKinds.Page));
    }

    [Fact]
    public async Task O_rastreio_largo_para_no_teto_de_paginas_e_diz_que_cortou()
    {
        var wide = Enumerable.Range(1, 60).ToDictionary(n => $"/p{n}", n => ($"/p{n}", $"Página {n}", Array.Empty<string>()));
        wide["/"] = ("/", "Início", [.. Enumerable.Range(1, 60).Select(n => $"{Base}/p{n}")]);
        Site(wide);
        var id = await NewAssessment();

        var map = await _surface.ObserveAsync(_projectId, id, CancellationToken.None);

        Assert.Equal(AssessmentSurfaceService.MaxPages, map.Observation!.PagesVisited);
        Assert.True(map.Observation.Truncated);
        Assert.Contains(map.Limitations, limit => limit.Contains("parou no teto"));
    }

    [Fact]
    public async Task Titulo_com_segredo_sai_redigido_e_o_mapa_do_codigo_e_o_observado_convivem()
    {
        WriteApp();
        Site(new() { ["/"] = ("/", "Chave AKIAIOSFODNN7EXAMPLE", [Base + "/pedidos"]), ["/pedidos"] = ("/pedidos", "Pedidos", []) });
        var id = await NewAssessment();

        await _surface.ScanAsync(_projectId, id, CancellationToken.None);
        var observed = await _surface.ObserveAsync(_projectId, id, CancellationToken.None);
        var rescanned = await _surface.ScanAsync(_projectId, id, CancellationToken.None);

        Assert.DoesNotContain(observed.Items, item => item.Title is not null && item.Title.Contains("AKIAIOSFODNN7EXAMPLE"));
        Assert.Equal((4, 3), (observed.Counts.Pages, observed.Counts.Endpoints));
        Assert.Equal(2, observed.Counts.Observed);
        // O código declara "/", "/pedidos" e "/clientes"; a aplicação mostrou "/" e "/pedidos".
        Assert.Equal(["/", "/pedidos"], observed.Comparison!.Confirmed);
        Assert.Equal(["/clientes"], observed.Comparison.DeclaredNotSeen);
        Assert.Empty(observed.Comparison.SeenNotDeclared);
        Assert.Equal(observed.Counts.Observed, rescanned.Counts.Observed);
        Assert.Equal(observed.Comparison.Confirmed, rescanned.Comparison!.Confirmed);
    }

    [Fact]
    public async Task Sem_navegador_o_rastreio_recusa_com_motivo_e_nao_abre_nada()
    {
        var id = await NewAssessment();
        _driver.Status = new BrowserAvailability(false, "Nenhum navegador instalado.");

        var failure = await Assert.ThrowsAsync<EngineException>(() => _surface.ObserveAsync(_projectId, id, CancellationToken.None));

        Assert.Equal(ExecutionCodes.BrowserUnavailable, failure.Code);
        Assert.Equal(0, _driver.Opened);
        Assert.Contains("Nenhum navegador", failure.Message);
    }

    [Fact]
    public void A_comparacao_casa_rota_com_parametro_e_nao_deixa_o_curinga_esconder_o_que_falta()
    {
        SurfaceItem Code(string path) => new(SurfaceKinds.Page, "react-router", path, "web/routes.tsx", 1, SurfaceOrigins.Code, null, true, null, null, null, null, false, "");
        SurfaceItem Seen(string path) => new(SurfaceKinds.Page, SurfaceFrameworks.Browser, path, null, 0, SurfaceOrigins.Observed, null, true, null, null, null, null, false, "");
        IReadOnlyList<SurfaceItem> items =
        [
            Code("/"), Code("/Pedidos"), Code("/clientes/:id"), Code("/arquivo/{nome:int}"), Code("/admin"), Code("/*"),
            Seen("/"), Seen("/pedidos"), Seen("/clientes/7"), Seen("/extra")
        ];

        var comparison = SurfaceComparer.Compare(items)!;

        Assert.Equal(["/", "/clientes/:id", "/Pedidos"], comparison.Confirmed);
        Assert.Equal(["/admin"], comparison.DeclaredNotSeen);
        Assert.Equal(["/extra"], comparison.SeenNotDeclared);
        Assert.Equal(["/*", "/arquivo/{nome:int}"], comparison.NotComparable);
        Assert.Null(SurfaceComparer.Compare([Code("/")]));
    }

    [Fact]
    public void A_comparacao_casa_o_segmento_dinamico_da_rota_por_arquivo()
    {
        SurfaceItem Code(string path) => new(SurfaceKinds.Page, "nextjs-app", path, "app/page.tsx", 1, SurfaceOrigins.Code, null, true, null, null, null, null, false, "");
        SurfaceItem Seen(string path) => new(SurfaceKinds.Page, SurfaceFrameworks.Browser, path, null, 0, SurfaceOrigins.Observed, null, true, null, null, null, null, false, "");
        IReadOnlyList<SurfaceItem> items =
        [
            Code("/"), Code("/produtos/[id]"), Code("/docs/[...slug]"), Code("/ajuda/[[...topico]]"), Code("/fotos/[id]"),
            Seen("/"), Seen("/produtos/7"), Seen("/docs/guia/inicio"), Seen("/ajuda"), Seen("/docs"), Seen("/produtos/7/fotos")
        ];

        var comparison = SurfaceComparer.Compare(items)!;

        Assert.Equal(["/", "/ajuda/[[...topico]]", "/docs/[...slug]", "/produtos/[id]"], comparison.Confirmed);
        Assert.Empty(comparison.DeclaredNotSeen);
        // [...slug] pede ao menos um segmento e [id] é um só: /docs e /produtos/7/fotos não foram declarados.
        Assert.Equal(["/docs", "/produtos/7/fotos"], comparison.SeenNotDeclared);
        Assert.Equal(["/fotos/[id]"], comparison.NotComparable);

        // O curinga na raiz não confirma nada: sozinho ele casaria com toda página vista.
        var catchAll = SurfaceComparer.Compare([Code("/[[...tudo]]"), Seen("/qualquer")])!;
        Assert.Empty(catchAll.Confirmed);
        Assert.Equal(["/qualquer"], catchAll.SeenNotDeclared);
        Assert.Equal(["/[[...tudo]]"], catchAll.NotComparable);
    }
}
