using System.Net;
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

namespace Mariliz.Application.Tests;

// O painel do projeto: a cobertura do mapa (QD-13), os três sinais de risco, a data do mapa e a série da tendência (QD-16). Git de verdade,
// leitor de rotas de verdade e uma execução gravada pelo executor com o navegador de mentira.
public sealed class AssessmentPanelTests : IDisposable
{
    private const string Routes = """
        import { RouteObject } from 'react-router';
        import { Home } from './pages/Home';
        import { Pedidos } from './pages/Pedidos';
        import { Clientes } from './pages/Clientes';
        import { Relatorios } from './pages/Relatorios';
        export const routes: RouteObject[] = [
          { path: '/', element: <Home /> },
          { path: '/pedidos', element: <Pedidos /> },
          { path: '/clientes', element: <Clientes /> },
          { path: '/relatorios', element: <Relatorios /> },
        ];
        """;

    private const string Api = """
        var app = builder.Build();
        var api = app.MapGroup("/api");
        api.MapGet("/pedidos", () => Repositorio.Listar());
        """;

    // O cenário "pedidos" falha de propósito (o texto não aparece); o crítico e o médio passam.
    private const string Scenarios = """
        { "contract": "quality.plan.v1", "scenarios": [
          { "id": "home", "title": "Inicio abre", "criticality": "critical", "steps": [
            { "kind": "open", "path": "/" }, { "kind": "wait_text", "text": "Inicio" } ] },
          { "id": "pedidos", "title": "Pedidos abre", "criticality": "high", "steps": [
            { "kind": "open", "path": "/pedidos" }, { "kind": "wait_text", "text": "Pedidos" } ] },
          { "id": "clientes", "title": "Clientes abre", "steps": [
            { "kind": "open", "path": "/clientes" }, { "kind": "wait_text", "text": "Clientes" } ] }
        ] }
        """;

    private readonly TempProject _project = new();
    private readonly FakeClock _clock = new();
    private readonly MemoryAudit _audit = new();
    private readonly FakeResolver _resolver = new();
    private readonly FakeBrowserDriver _driver = new();
    private readonly FileAssessmentStore _store;
    private readonly QualityAssessmentService _assessments;
    private readonly AssessmentSurfaceService _surface;
    private readonly AssessmentExecutionService _execution;
    private readonly AssessmentPanelService _panel;
    private readonly string _projectId;

    public AssessmentPanelTests()
    {
        _store = new FileAssessmentStore(_project.DataDir);
        var engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        _projectId = engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        _resolver.Hosts["localhost"] = [IPAddress.Loopback];
        _driver.OnStep = (_, step, _) => Task.FromResult(step.Kind == StepKinds.WaitText && step.Text == "Pedidos"
            ? new BrowserStepResult(StepStates.Unmet, ExecutionCodes.ExpectationNotMet) : new BrowserStepResult(StepStates.Done));
        _assessments = new QualityAssessmentService(engine.Workspace, new GitRepositoryReader(engine.Runner), _store, new EnvironmentPolicy(_resolver),
            new EnvironmentChecker(new NetworkScopeGuard(_resolver), new FakeProbe(), _clock), new AssessmentSecrets(_clock), _clock, _audit);
        var executor = new ScenarioExecutor(_driver, new NetworkScopeGuard(_resolver), _store, new AssessmentSecrets(_clock), _clock);
        _surface = new AssessmentSurfaceService(_assessments, engine.Workspace, engine.Files, new LoopbackAiRuntime(), _store, _clock, _audit, executor);
        _execution = new AssessmentExecutionService(_assessments, _store, executor, new RunTracker(), new FileRunStore(_project.DataDir), new AssessmentSecrets(_clock), _clock, _audit);
        _panel = new AssessmentPanelService(_assessments, _store, engine.Workspace, new GitHistoryReader(engine.Runner));
    }

    public void Dispose() => _project.Dispose();

    private void WriteProject(bool git)
    {
        _project.Write("web/src/routes.tsx", Routes);
        foreach (var name in new[] { "Home", "Pedidos", "Clientes", "Relatorios" })
            _project.Write($"web/src/pages/{name}.tsx", $"export const {name} = () => <main>{name}</main>;\n");
        _project.Write("api/Program.cs", Api);
        if (!git) return;
        _project.Git("init", "-b", "main");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "base");
        // O arquivo de rotas muda de novo: ele tem dois commits, e a API só um.
        _project.Write("web/src/routes.tsx", Routes + "\n// ajuste\n");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "ajuste nas rotas");
    }

    private async Task<string> NewAssessment() =>
        (await _assessments.CreateAsync(_projectId, new EnvironmentInput(EnvironmentKinds.Local, "http://localhost:3000", [], [], false), CancellationToken.None)).Assessment.Id;

    private async Task<StoredPlan> Run(string id, string planJson = Scenarios)
    {
        var submission = _execution.SetPlan(_projectId, id, JsonNode.Parse(planJson));
        Assert.True(submission.Accepted, string.Join("; ", submission.Problems.Select(problem => $"{problem.Code} {problem.Where}")));
        var run = _execution.Start(_projectId, id, submission.Stored!.Hash, []);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(20));
        return submission.Stored;
    }

    private async Task<string> ReadyAssessment(bool git = true)
    {
        WriteProject(git);
        var id = await NewAssessment();
        await _surface.ScanAsync(_projectId, id, CancellationToken.None);
        await Run(id);
        return id;
    }

    private Task<AssessmentHistory> Panel() => _panel.WithCoverageAsync(_projectId, _execution.History(_projectId), CancellationToken.None);

    [Fact]
    public async Task O_painel_calcula_a_cobertura_do_mapa_com_os_tres_sinais_e_a_data_do_mapa()
    {
        var id = await ReadyAssessment();

        var history = await Panel();

        var coverage = history.Coverage!;
        Assert.Equal(id, coverage.AssessmentId);
        Assert.Equal(_surface.Get(_projectId, id)!.ScannedAt, coverage.MapScannedAt);
        Assert.True(coverage.ResultsValid);
        Assert.Equal(CoverageCalculator.Formula, coverage.Formula);
        // Home (crítico) e clientes passaram; pedidos falhou; relatórios e a API não têm cenário.
        Assert.Equal(2, coverage.Summary.Covered);
        Assert.Equal(3, coverage.Summary.WithScenario);
        Assert.True(coverage.Summary.Total >= 5);

        var items = coverage.Items.ToDictionary(item => $"{item.Item.Method} {item.Item.Path}".Trim());
        Assert.Equal((true, ScenarioStates.Failed, false), (items["/pedidos"].HasScenario, items["/pedidos"].LastResult, items["/pedidos"].Covered));
        Assert.Equal((true, ScenarioStates.Passed, true), (items["/"].HasScenario, items["/"].LastResult, items["/"].Covered));
        Assert.Equal((false, CoverageResults.None, false), (items["/relatorios"].HasScenario, items["/relatorios"].LastResult, items["/relatorios"].Covered));
        // O arquivo de rotas mudou em dois commits; o da API, em um. É o que o git diz, e não uma nota.
        Assert.All(new[] { "/", "/pedidos", "/clientes", "/relatorios" }, path => Assert.Equal(2, items[path].Changes));
        Assert.Equal(1, items["GET /api/pedidos"].Changes);
        Assert.Equal(new ChangeSource(true, 2, true), coverage.Changes);
        // A tela que falhou vem primeiro; a ordem é por sinal, não por soma.
        Assert.Equal("/pedidos", coverage.Items[0].Item.Path);
        Assert.Contains(coverage.Limitations, limit => limit.Contains("não entram", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Plano_trocado_depois_da_execucao_zera_a_cobertura_e_o_painel_diz_por_que()
    {
        var id = await ReadyAssessment();
        Assert.True(_execution.SetPlan(_projectId, id, JsonNode.Parse("""
            { "contract": "quality.plan.v1", "scenarios": [ { "id": "so-home", "title": "So inicio", "steps": [ { "kind": "open", "path": "/" }, { "kind": "wait_text", "text": "Inicio" } ] } ] }
            """)).Accepted);

        var coverage = (await Panel()).Coverage!;

        Assert.False(coverage.ResultsValid);
        Assert.Equal((1, 0), (coverage.Summary.WithScenario, coverage.Summary.Covered));
        Assert.Contains(coverage.Limitations, limit => limit.Contains("O plano mudou depois da última execução", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Sem_repositorio_o_sinal_de_mudancas_fica_sem_valor_e_o_painel_diz_que_nao_leu_o_git()
    {
        await ReadyAssessment(git: false);

        var coverage = (await Panel()).Coverage!;

        Assert.False(coverage.Changes.Read);
        Assert.All(coverage.Items, item => Assert.Null(item.Changes));
        Assert.Contains(coverage.Limitations, limit => limit.Contains("histórico do git não foi lido", StringComparison.Ordinal));
        // O resto do painel segue inteiro.
        Assert.Equal(2, coverage.Summary.Covered);
    }

    [Fact]
    public async Task Sem_mapa_lido_nao_ha_cobertura_e_o_historico_segue_inteiro()
    {
        WriteProject(git: true);
        var id = await NewAssessment();
        await Run(id);

        var history = await Panel();

        Assert.Null(history.Coverage);
        Assert.Equal(1, history.Counts.Executed);
        Assert.Equal(AssessmentExecutionService.TrendMinimum, history.TrendMinimum);
    }

    [Fact]
    public async Task A_cobertura_usa_a_avaliacao_mais_recente_que_tem_o_mapa()
    {
        var older = await ReadyAssessment();
        _clock.UtcNow = _clock.UtcNow.AddHours(1);
        var newer = await NewAssessment();

        var coverage = (await Panel()).Coverage!;

        Assert.NotEqual(newer, coverage.AssessmentId);
        Assert.Equal(older, coverage.AssessmentId);
    }

    [Fact]
    public async Task A_serie_da_tendencia_e_a_das_execucoes_terminadas_em_ordem_com_a_taxa_e_o_veredito()
    {
        WriteProject(git: false);
        var rejected = await NewAssessment();
        _clock.UtcNow = _clock.UtcNow.AddHours(1);
        var approved = await NewAssessment();
        _clock.UtcNow = _clock.UtcNow.AddHours(1);
        var never = await NewAssessment();
        // O cenário crítico passa e o alto falha: reprovado. Só o crítico e o médio: aprovado.
        _clock.UtcNow = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        await Run(rejected);
        _clock.UtcNow = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        await Run(approved, Scenarios.Replace("\"Pedidos\"", "\"Pedidos ok\""));

        var history = _execution.History(_projectId);

        Assert.Equal([rejected, approved], history.Trend.Select(point => point.AssessmentId));
        Assert.Equal([VerdictCodes.Rejected, VerdictCodes.Approved], history.Trend.Select(point => point.Verdict));
        Assert.Equal(2d / 3d, history.Trend[0].Rate!.Value, 6);
        Assert.Equal(1d, history.Trend[1].Rate);
        // Quem nunca rodou fica no histórico e fora da série.
        Assert.DoesNotContain(history.Trend, point => point.AssessmentId == never);
        Assert.Contains(history.Items, item => item.Id == never && item.Verdict is null && item.PassRate is null);
        Assert.Equal(10, history.TrendMinimum);
        Assert.Contains("Bloqueados e não rodados não entram na conta", history.PassRateFormula, StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_protocolo_do_historico_devolve_a_cobertura_no_formato_do_contrato_e_so_le()
    {
        var id = await ReadyAssessment();
        var session = new EngineSession("test", workspace: new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir)),
            qualityAssessment: _assessments, qualityExecution: _execution, qualitySurface: _surface, qualityPanel: _panel);
        var folder = Path.Combine(_project.DataDir, "projects", _projectId, "assessments", id);
        var before = Directory.GetFiles(folder).Select(Path.GetFileName).Order().ToList();

        var reply = session.Handle(new JsonObject
        {
            ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = ProtocolMethods.QualityAssessmentHistory, ["params"] = new JsonObject { ["projectId"] = _projectId }
        }.ToJsonString()).Response;

        var history = reply["result"]!["history"]!;
        Assert.Equal(id, history["coverage"]!["assessmentId"]!.GetValue<string>());
        Assert.Equal(10, history["trendMinimum"]!.GetValue<int>());
        Assert.Equal(before, Directory.GetFiles(folder).Select(Path.GetFileName).Order().ToList());
        var text = GoldenFixtures.Normalize(reply["result"]!.AsObject(), _projectId, Path.GetFileName(_project.Root)).ToJsonString();
        GoldenFixtures.Check("quality-assessment-history-coverage", JsonNode.Parse(System.Text.RegularExpressions.Regex.Replace(text, "asm-[0-9a-f]{12}", "asm-000000000000"))!);
    }

    [Fact]
    public async Task O_relatorio_gravado_pelo_motor_traz_o_mapa_a_cobertura_e_o_veredito()
    {
        var id = await ReadyAssessment();

        var markdown = _execution.GetReport(_projectId, id)!.Markdown;

        Assert.Contains("**Veredito: Reprovado.**", markdown, StringComparison.Ordinal);
        Assert.Contains("Taxa de aprovação: 66,7%".Replace(',', '.'), markdown, StringComparison.Ordinal);
        Assert.Contains("cobertura do mapa = 2 de ", markdown, StringComparison.Ordinal);
        Assert.Contains("Criticidade: alta.", markdown, StringComparison.Ordinal);
        Assert.Contains("| `/pedidos` | sim | falhou |", markdown, StringComparison.Ordinal);
        Assert.Contains("| `/relatorios` | não | sem resultado |", markdown, StringComparison.Ordinal);
    }
}
