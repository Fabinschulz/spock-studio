using System.Net;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Network;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O plano de testes e a execução dele: o motor confere o plano, executa só o aprovado, julga cada cenário por regra e grava
// evidências sem a senha. O navegador é um dublê aqui; o de verdade é da fase seguinte.
public sealed class AssessmentExecutionTests : IDisposable
{
    private const string Username = "ana.teste@exemplo.test";
    private const string Password = "Zx9-senha/secreta&de teste";

    private const string LoginPlan = """
        {
          "contract": "quality.plan.v1",
          "scenarios": [
            {
              "id": "login",
              "title": "Entrar com as credenciais de teste",
              "writes": [ { "method": "POST", "path": "/login" } ],
              "steps": [
                { "kind": "open", "path": "/" },
                { "kind": "fill", "target": { "by": "label", "value": "E-mail" }, "secret": "username" },
                { "kind": "fill", "target": { "by": "label", "value": "Senha" }, "secret": "password" },
                { "kind": "click", "target": { "by": "role", "role": "button", "value": "Entrar" } },
                { "kind": "wait_url", "path": "/painel" },
                { "kind": "wait_text", "text": "Bem-vinda" }
              ]
            },
            {
              "id": "pedidos",
              "title": "Ver a lista de pedidos",
              "steps": [
                { "kind": "open", "path": "/pedidos" },
                { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Pedidos" } },
                { "kind": "wait_response", "path": "/api/pedidos", "status": 200 },
                { "kind": "console_clean" }
              ]
            }
          ]
        }
        """;

    private const string Home = """
        { "contract": "quality.plan.v1", "scenarios": [ { "id": "home", "title": "Abrir o painel", "steps": [
            { "kind": "open", "path": "/" },
            { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Painel" } } ] } ] }
        """;

    private readonly TempProject _project = TempProject.Dotnet();
    private readonly FakeClock _clock = new();
    private readonly MemoryAudit _audit = new();
    private readonly FakeResolver _resolver = new();
    private readonly FakeProbe _probe = new();
    private readonly FakeBrowserDriver _driver = new();
    private readonly AssessmentSecrets _secrets;
    private readonly FileAssessmentStore _store;
    private readonly RunTracker _tracker = new();
    private readonly FileRunStore _runs;
    private readonly QualityAssessmentService _service;
    private readonly string _projectId;
    private AssessmentExecutionService _execution;

    public AssessmentExecutionTests()
    {
        _secrets = new AssessmentSecrets(_clock);
        _store = new FileAssessmentStore(_project.DataDir);
        _runs = new FileRunStore(_project.DataDir);
        _projectId = Workspace().Authorize(_project.Root).Project!.ProjectId;
        _resolver.Hosts["localhost"] = [IPAddress.Loopback];
        _service = new QualityAssessmentService(Workspace(), new GitRepositoryReader(new InterceptingRunner()), _store, new EnvironmentPolicy(_resolver),
            new EnvironmentChecker(new NetworkScopeGuard(_resolver), _probe, _clock), _secrets, _clock, _audit);
        _execution = Build(null);
    }

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private AssessmentExecutionService Build(ExecutionLimits? limits) => new(_service, _store,
        new ScenarioExecutor(_driver, new NetworkScopeGuard(_resolver), _store, _secrets, _clock, limits), _tracker, _runs, _secrets, _clock, _audit);

    private async Task<string> NewAssessment(EnvironmentInput? input = null) =>
        (await _service.CreateAsync(_projectId, input ?? new EnvironmentInput(EnvironmentKinds.Local, "http://localhost:3000", [], [], false), CancellationToken.None)).Assessment.Id;

    private StoredPlan SetPlan(string id, string json)
    {
        var submission = _execution.SetPlan(_projectId, id, JsonNode.Parse(json));
        Assert.True(submission.Accepted, string.Join("; ", submission.Problems.Select(problem => $"{problem.Code} {problem.Where}")));
        return submission.Stored!;
    }

    private async Task<ExecutionRecord> Run(string id, StoredPlan plan, params string[] confirmed)
    {
        var run = _execution.Start(_projectId, id, plan.Hash, confirmed);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(20));
        return _execution.GetExecution(_projectId, id)!;
    }

    private string AssessmentFolder(string id) => Path.Combine(_project.DataDir, "projects", _projectId, "assessments", id);

    private string EverythingUnderData() => string.Join("\n", Directory.EnumerateFiles(_project.DataDir, "*", SearchOption.AllDirectories).Select(File.ReadAllText));

    private static ScenarioResult Scenario(ExecutionRecord record, string id) => record.Scenarios.Single(scenario => scenario.ScenarioId == id);

    private void Credentials(string id) => _service.SetCredentials(_projectId, id, Username, Password);

    // ---- o plano ----

    [Fact]
    public async Task Um_plano_valido_e_gravado_com_hash_e_marca_a_etapa_de_planejamento()
    {
        var id = await NewAssessment();

        var plan = SetPlan(id, LoginPlan);

        Assert.Equal(64, plan.Hash.Length);
        Assert.Equal(plan.Hash, _execution.GetPlan(_projectId, id)!.Hash);
        var stages = _service.Detail(_projectId, id).Assessment.Stages.ToDictionary(stage => stage.Name, stage => stage.State);
        Assert.Equal(StageStates.Done, stages[StageNames.Planning]);
        Assert.Equal(StageStates.Pending, stages[StageNames.Approval]);
        Assert.Contains(_audit.Entries, entry => entry.Action == Audit.AuditActions.QualityAssessmentPlanSet);
    }

    [Fact]
    public void O_mesmo_plano_tem_sempre_o_mesmo_hash_e_um_plano_diferente_tem_outro()
    {
        AssessmentPlan Parse(string json) => System.Text.Json.JsonSerializer.Deserialize<AssessmentPlan>(json, Integrations.IntegrationJson.Options)!;

        var first = PlanValidator.Check(Parse(LoginPlan));
        var again = PlanValidator.Check(Parse(LoginPlan));
        var other = PlanValidator.Check(Parse(LoginPlan.Replace("Ver a lista de pedidos", "Ver pedidos")));

        Assert.True(first.Accepted);
        Assert.Equal(first.Hash, again.Hash);
        Assert.NotEqual(first.Hash, other.Hash);
        Assert.Equal("GET", first.Plan!.Scenarios[1].Steps[2].Method);
    }

    [Fact]
    public async Task Um_plano_com_problemas_nao_e_gravado_e_volta_com_todos_eles()
    {
        var id = await NewAssessment();
        const string bad = """
            { "contract": "quality.plan.v1", "scenarios": [
              { "id": "Sem Expectativa", "title": "", "steps": [ { "kind": "open", "path": "//outro.example" }, { "kind": "teleport" } ] },
              { "id": "ok", "title": "x", "steps": [ { "kind": "click", "target": { "by": "css", "value": "#a" } }, { "kind": "wait_text" } ] } ] }
            """;

        var submission = _execution.SetPlan(_projectId, id, JsonNode.Parse(bad));

        Assert.False(submission.Accepted);
        var codes = submission.Problems.Select(problem => problem.Code).ToList();
        Assert.Contains(PlanProblems.ScenarioId, codes);
        Assert.Contains(PlanProblems.ScenarioTitle, codes);
        Assert.Contains(PlanProblems.NoExpectation, codes);
        Assert.Contains(PlanProblems.PathInvalid, codes);
        Assert.Contains(PlanProblems.StepKind, codes);
        Assert.Contains(PlanProblems.LocatorInvalid, codes);
        Assert.Contains(PlanProblems.StepField, codes);
        Assert.Null(_execution.GetPlan(_projectId, id));
        Assert.False(File.Exists(Path.Combine(AssessmentFolder(id), "plan.json")));
    }

    [Theory]
    [InlineData("/pedidos?x=1", true)]
    [InlineData("/", true)]
    [InlineData("//evil.example/x", false)]
    [InlineData("/\\evil.example", false)]
    [InlineData("https://evil.example/", false)]
    [InlineData("pedidos", false)]
    [InlineData("/a b", false)]
    [InlineData("/a#frag", false)]
    public void Open_aceita_so_caminho_da_propria_origem(string path, bool accepted)
    {
        var plan = new AssessmentPlan(PlanContract.Version,
        [
            new PlanScenario("s", "s", [new PlanStep(StepKinds.Open, Path: path), new PlanStep(StepKinds.ConsoleClean)])
        ]);

        Assert.Equal(accepted, PlanValidator.Check(plan).Accepted);
    }

    [Fact]
    public void Espera_de_url_e_de_resposta_pedem_caminho_sem_consulta()
    {
        AssessmentPlan Plan(PlanStep step) => new(PlanContract.Version, [new PlanScenario("s", "s", [new PlanStep(StepKinds.Open, Path: "/"), step])]);

        Assert.False(PlanValidator.Check(Plan(new PlanStep(StepKinds.WaitUrl, Path: "/painel?x=1"))).Accepted);
        Assert.True(PlanValidator.Check(Plan(new PlanStep(StepKinds.WaitUrl, Path: "/painel"))).Accepted);
        Assert.False(PlanValidator.Check(Plan(new PlanStep(StepKinds.WaitResponse, Path: "/api", Status: 999))).Accepted);
        Assert.False(PlanValidator.Check(Plan(new PlanStep(StepKinds.WaitResponse, Path: "/api", Status: 200, Method: "TRACE"))).Accepted);
    }

    [Fact]
    public void Fill_pede_valor_ou_referencia_de_segredo_e_nunca_os_dois()
    {
        static AssessmentPlan Plan(PlanStep step) => new(PlanContract.Version, [new PlanScenario("s", "s", [new PlanStep(StepKinds.Open, Path: "/"), step, new PlanStep(StepKinds.ConsoleClean)])]);
        var target = new StepLocator(LocatorKinds.Label, null, "Nome");

        Assert.True(PlanValidator.Check(Plan(new PlanStep(StepKinds.Fill, target, Text: "Ana"))).Accepted);
        Assert.True(PlanValidator.Check(Plan(new PlanStep(StepKinds.Fill, target, Secret: SecretRefs.Username))).Accepted);
        Assert.False(PlanValidator.Check(Plan(new PlanStep(StepKinds.Fill, target, Text: "Ana", Secret: SecretRefs.Username))).Accepted);
        Assert.False(PlanValidator.Check(Plan(new PlanStep(StepKinds.Fill, target))).Accepted);
        Assert.False(PlanValidator.Check(Plan(new PlanStep(StepKinds.Fill, target, Secret: "token"))).Accepted);
        Assert.False(PlanValidator.Check(Plan(new PlanStep(StepKinds.Click, target, Text: "sobra"))).Accepted);
    }

    [Fact]
    public void Segredo_em_texto_e_recusado_pelo_campo_e_pelo_valor_da_senha_em_memoria()
    {
        static AssessmentPlan Plan(PlanStep step) => new(PlanContract.Version, [new PlanScenario("s", "s", [new PlanStep(StepKinds.Open, Path: "/"), step, new PlanStep(StepKinds.ConsoleClean)])]);
        var password = new StepLocator(LocatorKinds.Label, null, "Senha");

        var byField = PlanValidator.Check(Plan(new PlanStep(StepKinds.Fill, password, Text: "qualquer coisa")));
        var byValue = PlanValidator.Check(Plan(new PlanStep(StepKinds.WaitText, Text: $"Olá {Password} tudo bem")), new ValueRedactor([Password]));

        Assert.Equal(PlanProblems.SecretInText, Assert.Single(byField.Problems).Code);
        Assert.Equal(PlanProblems.SecretInText, Assert.Single(byValue.Problems).Code);
    }

    [Fact]
    public void O_plano_respeita_os_limites_de_tamanho()
    {
        var steps = Enumerable.Range(0, PlanValidator.MaxSteps + 1).Select(_ => new PlanStep(StepKinds.ConsoleClean)).ToList();
        var tooManySteps = new AssessmentPlan(PlanContract.Version, [new PlanScenario("s", "s", steps)]);
        var tooManyScenarios = new AssessmentPlan(PlanContract.Version,
            [.. Enumerable.Range(0, PlanValidator.MaxScenarios + 1).Select(index => new PlanScenario($"s{index}", "s", [new PlanStep(StepKinds.ConsoleClean)]))]);
        var duplicate = new AssessmentPlan(PlanContract.Version,
            [new PlanScenario("s", "a", [new PlanStep(StepKinds.ConsoleClean)]), new PlanScenario("s", "b", [new PlanStep(StepKinds.ConsoleClean)])]);

        Assert.Contains(PlanValidator.Check(tooManySteps).Problems, problem => problem.Code == PlanProblems.ScenarioSteps);
        Assert.Contains(PlanValidator.Check(tooManyScenarios).Problems, problem => problem.Code == PlanProblems.TooManyScenarios);
        Assert.Contains(PlanValidator.Check(duplicate).Problems, problem => problem.Code == PlanProblems.ScenarioDuplicate);
    }

    [Fact]
    public async Task Campo_desconhecido_no_plano_e_erro_e_nao_e_ignorado()
    {
        var id = await NewAssessment();

        var submission = _execution.SetPlan(_projectId, id, JsonNode.Parse("""{ "contract": "quality.plan.v1", "scenarios": [], "extra": 1 }"""));

        Assert.False(submission.Accepted);
        Assert.Equal(PlanProblems.Unreadable, Assert.Single(submission.Problems).Code);
    }

    // ---- o juiz ----

    private static readonly PlanScenario Judged = new("j", "Julgado",
        [new PlanStep(StepKinds.Open, Path: "/"), new PlanStep(StepKinds.WaitText, Text: "ok")]);

    private static StepResult Step(int index, string kind, string state, string? code = null) => new(index, kind, state, code, null, 0);

    private static EvidenceRef Evidence(int stepIndex) => new("j-02", "snapshot", "evidence/j/02-snapshot.txt", new string('a', 64), 10, stepIndex, DateTimeOffset.UnixEpoch);

    [Fact]
    public void O_juiz_aprova_so_com_todos_os_passos_feitos_e_a_evidencia_no_disco()
    {
        var steps = new[] { Step(0, StepKinds.Open, StepStates.Done), Step(1, StepKinds.WaitText, StepStates.Done) };

        var passed = ScenarioJudge.Judge(Judged, steps, [Evidence(1)], [], null, _ => true);
        var noEvidence = ScenarioJudge.Judge(Judged, steps, [], [], null, _ => true);
        var corrupted = ScenarioJudge.Judge(Judged, steps, [Evidence(1)], [], null, _ => false);

        Assert.Equal((ScenarioStates.Passed, null), (passed.State, passed.Code));
        Assert.Equal((ScenarioStates.Inconclusive, ExecutionCodes.EvidenceMissing), (noEvidence.State, noEvidence.Code));
        Assert.Equal((ScenarioStates.Inconclusive, ExecutionCodes.EvidenceMissing), (corrupted.State, corrupted.Code));
    }

    [Fact]
    public void O_juiz_reprova_bloqueia_ou_deixa_inconclusivo_conforme_o_primeiro_passo_que_nao_deu_certo()
    {
        var unmet = ScenarioJudge.Judge(Judged, [Step(0, StepKinds.Open, StepStates.Done), Step(1, StepKinds.WaitText, StepStates.Unmet, ExecutionCodes.ExpectationNotMet)], [], [], null, _ => true);
        var write = ScenarioJudge.Judge(Judged, [Step(0, StepKinds.Open, StepStates.Unmet, ExecutionCodes.UndeclaredWrite), Step(1, StepKinds.WaitText, StepStates.Skipped)], [], [], null, _ => true);
        var blocked = ScenarioJudge.Judge(Judged, [Step(0, StepKinds.Open, StepStates.Blocked, ExecutionCodes.LocatorAmbiguous), Step(1, StepKinds.WaitText, StepStates.Skipped)], [], [], null, _ => true);
        var interrupted = ScenarioJudge.Judge(Judged, [Step(0, StepKinds.Open, StepStates.Done), Step(1, StepKinds.WaitText, StepStates.Skipped)], [], [], ExecutionCodes.RunCancelled, _ => true);

        Assert.Equal((ScenarioStates.Failed, ExecutionCodes.ExpectationNotMet), (unmet.State, unmet.Code));
        Assert.Equal((ScenarioStates.Failed, ExecutionCodes.UndeclaredWrite), (write.State, write.Code));
        Assert.Equal((ScenarioStates.Blocked, ExecutionCodes.LocatorAmbiguous), (blocked.State, blocked.Code));
        Assert.Equal((ScenarioStates.Inconclusive, ExecutionCodes.RunCancelled), (interrupted.State, interrupted.Code));
    }

    [Fact]
    public void Uma_falha_antes_da_interrupcao_continua_sendo_falha()
    {
        var result = ScenarioJudge.Judge(Judged, [Step(0, StepKinds.Open, StepStates.Unmet, ExecutionCodes.ExpectationNotMet), Step(1, StepKinds.WaitText, StepStates.Skipped)], [], [], ExecutionCodes.ScenarioTimeout, _ => true);

        Assert.Equal(ScenarioStates.Failed, result.State);
    }

    // ---- a execução ----

    [Fact]
    public async Task Um_plano_aprovado_roda_e_cada_cenario_e_julgado_com_evidencia_no_disco()
    {
        var id = await NewAssessment();
        Credentials(id);
        var plan = SetPlan(id, LoginPlan);

        var execution = await Run(id, plan);

        Assert.Equal(ExecutionStates.Finished, execution.State);
        Assert.Equal(new ExecutionTotals(2, 0, 0, 0, 0), execution.Totals);
        Assert.All(execution.Scenarios, scenario => Assert.Equal(ScenarioStates.Passed, scenario.State));
        Assert.Equal(plan.Hash, execution.PlanHash);
        // Evidência só das expectativas: login tem duas (passos 4 e 5), pedidos tem três (1, 2 e 3).
        Assert.Equal([4, 5], Scenario(execution, "login").Evidence.Select(item => item.StepIndex));
        Assert.Equal([1, 2, 3], Scenario(execution, "pedidos").Evidence.Select(item => item.StepIndex));
        foreach (var item in execution.Scenarios.SelectMany(scenario => scenario.Evidence))
        {
            Assert.True(File.Exists(Path.Combine(AssessmentFolder(id), item.File)));
            Assert.True(_store.VerifyEvidence(_projectId, id, item));
        }
        var stages = _service.Detail(_projectId, id).Assessment.Stages.ToDictionary(stage => stage.Name, stage => stage.State);
        Assert.Equal((StageStates.Done, StageStates.Done, StageStates.Done), (stages[StageNames.Approval], stages[StageNames.Execution], stages[StageNames.Judgment]));
    }

    [Fact]
    public async Task A_execucao_entra_no_historico_como_uma_execucao_de_avaliacao_com_um_passo_por_cenario()
    {
        var id = await NewAssessment();
        Credentials(id);
        var plan = SetPlan(id, LoginPlan);

        var run = _execution.Start(_projectId, id, plan.Hash, []);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(20));

        var journal = _runs.LoadJournal(_projectId, run.RunId)!;
        Assert.Equal((RunKinds.Assessment, RunStates.Completed), (journal.Kind, journal.State));
        Assert.Equal(["login", "pedidos"], journal.Steps.Select(step => step.Id));
        Assert.All(journal.Steps, step => Assert.Equal(StepStatus.Completed, step.Status));
        Assert.Contains(RunKinds.Assessment, RunCatalog.Kinds);
    }

    [Fact]
    public async Task A_senha_nao_aparece_em_nenhum_arquivo_nem_na_auditoria_mesmo_quando_a_pagina_a_repete()
    {
        var id = await NewAssessment();
        Credentials(id);
        var plan = SetPlan(id, LoginPlan);
        // A página repete a senha em vários formatos, como uma tela de erro de formulário faria.
        _driver.OnStep = (page, step, _) =>
        {
            page.Snapshot = () => $"- text: valor {Password}\n- text: {Uri.EscapeDataString(Password)}\n- text: {Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Password))}";
            return Task.FromResult(new BrowserStepResult(StepStates.Done));
        };

        var execution = await Run(id, plan);

        Assert.Equal(new ExecutionTotals(2, 0, 0, 0, 0), execution.Totals);
        var everything = EverythingUnderData() + string.Join("\n", _audit.Entries.Select(entry => entry.Detail)) + System.Text.Json.JsonSerializer.Serialize(execution);
        Assert.DoesNotContain(Password, everything, StringComparison.Ordinal);
        Assert.DoesNotContain(Uri.EscapeDataString(Password), everything, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Password)), everything, StringComparison.Ordinal);
        var evidence = File.ReadAllText(Path.Combine(AssessmentFolder(id), Scenario(execution, "login").Evidence[0].File));
        Assert.Contains(ValueRedactor.Marker, evidence, StringComparison.Ordinal);
        // O plano guarda a referência, nunca o valor.
        Assert.Contains("\"secret\":\"password\"", File.ReadAllText(Path.Combine(AssessmentFolder(id), "plan.json")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_navegador_recebe_o_valor_da_credencial_so_no_passo_sensivel_e_nunca_vira_evidencia()
    {
        var id = await NewAssessment();
        Credentials(id);
        var plan = SetPlan(id, LoginPlan);

        var execution = await Run(id, plan);

        var steps = _driver.Pages[0].Steps;
        Assert.Equal([false, true, true, false, false, false], steps.Select(step => step.Sensitive));
        Assert.Equal([Username, Password], steps.Where(step => step.Sensitive).Select(step => step.Text));
        Assert.DoesNotContain(Password, steps[1].ToString() + steps[2], StringComparison.Ordinal);
        Assert.DoesNotContain(Scenario(execution, "login").Evidence, item => item.StepIndex is 1 or 2);
    }

    [Fact]
    public async Task Sem_credencial_na_memoria_o_passo_de_login_bloqueia_sem_chegar_ao_navegador()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, LoginPlan);

        var execution = await Run(id, plan);

        var login = Scenario(execution, "login");
        Assert.Equal((ScenarioStates.Blocked, ExecutionCodes.CredentialsMissing), (login.State, login.Code));
        Assert.Equal([StepKinds.Open], _driver.Pages[0].Steps.Select(step => step.Kind));
        Assert.Equal(ScenarioStates.Passed, Scenario(execution, "pedidos").State);
        Assert.Equal(RunStates.CompletedWithLimitations, _runs.LoadJournal(_projectId, execution.RunId)!.State);
    }

    [Fact]
    public async Task Expectativa_nao_cumprida_reprova_pula_o_resto_e_ainda_deixa_evidencia_do_que_a_tela_mostrou()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home.Replace("""{ "kind": "open", "path": "/" },""", """{ "kind": "open", "path": "/" }, { "kind": "wait_text", "text": "nunca aparece" },"""));
        _driver.OnStep = (_, step, _) => Task.FromResult(step.Kind == StepKinds.WaitText ? new BrowserStepResult(StepStates.Unmet, ExecutionCodes.ExpectationNotMet) : new BrowserStepResult(StepStates.Done));

        var execution = await Run(id, plan);

        var home = Scenario(execution, "home");
        Assert.Equal((ScenarioStates.Failed, ExecutionCodes.ExpectationNotMet), (home.State, home.Code));
        Assert.Equal([StepStates.Done, StepStates.Unmet, StepStates.Skipped], home.Steps.Select(step => step.State));
        Assert.Equal([1], home.Evidence.Select(item => item.StepIndex));
    }

    private const string Second = """
        { "contract": "quality.plan.v1", "scenarios": [ { "id": "sobre", "title": "Abrir a página sobre", "steps": [
            { "kind": "open", "path": "/sobre" },
            { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Sobre" } } ] } ] }
        """;

    // O plano Home com um segundo cenário: os dois ids, na mesma ordem.
    private static string HomeAndSecond()
    {
        var plan = JsonNode.Parse(Home)!.AsObject();
        plan["scenarios"]!.AsArray().Add(JsonNode.Parse(Second)!["scenarios"]![0]!.DeepClone());
        return plan.ToJsonString();
    }

    [Fact]
    public async Task Mandar_executar_guarda_a_versao_aprovada_uma_vez_e_o_relatorio_diz_qual_rodou()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);

        await Run(id, plan);
        await Run(id, plan);

        var versions = _store.FindPlanVersions(_projectId, id);
        var first = Assert.Single(versions);
        Assert.Equal((1, plan.Hash), (first.Number, first.Hash));
        Assert.Null(first.Changes);
        Assert.Equal(["home"], first.Scenarios.Select(item => item.Id));
        // Aprovar de novo o mesmo plano não é uma aprovação nova.
        Assert.Single(_audit.Entries, entry => entry.Action == Audit.AuditActions.QualityAssessmentPlanApproved);
        Assert.Contains("- Plano: versão 1, `", _execution.GetReport(_projectId, id)!.Markdown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Um_plano_diferente_cria_a_versao_seguinte_com_o_que_mudou_e_a_anterior_fica_como_estava()
    {
        var id = await NewAssessment();
        var one = SetPlan(id, Home);
        await Run(id, one);
        string Written(PlanVersion version) => System.Text.Json.JsonSerializer.Serialize(version, Integrations.IntegrationJson.Options);
        var before = Written(_store.FindPlanVersions(_projectId, id)[0]);

        var two = SetPlan(id, Home.Replace("Abrir o painel", "Abrir o painel inicial"));
        await Run(id, two);
        var three = SetPlan(id, HomeAndSecond());
        await Run(id, three);

        var versions = _store.FindPlanVersions(_projectId, id);
        Assert.Equal([1, 2, 3], versions.Select(version => version.Number));
        Assert.Equal(before, Written(versions[0]));
        Assert.Equal(["home"], versions[1].Changes!.Changed);
        Assert.Empty(versions[1].Changes!.Added);
        Assert.Equal(["sobre"], versions[2].Changes!.Added);
        Assert.Empty(versions[2].Changes!.Removed);
        Assert.Equal(3, _audit.Entries.Count(entry => entry.Action == Audit.AuditActions.QualityAssessmentPlanApproved));
    }

    [Fact]
    public async Task Voltar_a_um_plano_antigo_e_uma_aprovacao_nova_e_o_plano_so_salvo_nao_cria_versao()
    {
        var id = await NewAssessment();
        var one = SetPlan(id, Home);
        await Run(id, one);
        var changed = SetPlan(id, Home.Replace("Abrir o painel", "Abrir o painel inicial"));
        await Run(id, changed);

        // Salvar um plano não é aprová-lo: só executar é.
        SetPlan(id, HomeAndSecond());
        Assert.Equal(2, _store.FindPlanVersions(_projectId, id).Count);

        await Run(id, SetPlan(id, Home));

        var versions = _store.FindPlanVersions(_projectId, id);
        Assert.Equal(3, versions.Count);
        Assert.Equal(versions[0].Hash, versions[2].Hash);
        Assert.Equal(["home"], versions[2].Changes!.Changed);
        // O relatório diz a versão mais nova que tem aquela impressão.
        Assert.Contains("- Plano: versão 3, `", _execution.GetReport(_projectId, id)!.Markdown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Uma_execucao_recusada_nao_deixa_versao_aprovada()
    {
        var id = await NewAssessment();
        SetPlan(id, Home);

        Assert.Throws<EngineException>(() => _execution.Start(_projectId, id, "x", []));

        Assert.Empty(_store.FindPlanVersions(_projectId, id));
    }

    [Fact]
    public async Task Pelo_protocolo_a_leitura_do_plano_traz_as_versoes()
    {
        var session = Session();
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);
        await Run(id, plan);

        var read = Call(session, ProtocolMethods.QualityAssessmentPlanGet, new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id });

        var version = read["result"]!["versions"]![0]!;
        Assert.Equal((1, plan.Hash), (version["number"]!.GetValue<int>(), version["hash"]!.GetValue<string>()));
        Assert.Equal("home", version["scenarios"]![0]!["id"]!.GetValue<string>());
    }

    [Fact]
    public void Todo_codigo_de_motivo_tem_um_tipo_de_problema_ou_esta_na_lista_dos_que_nao_sao_falha()
    {
        // Um código novo sem tipo cairia em "sem tipo" sem ninguém notar: este teste obriga a decidir.
        var notFailures = new[] { ExecutionCodes.RunCancelled, ExecutionCodes.StepsIncomplete };
        var codes = typeof(ExecutionCodes).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(field => field.IsLiteral).Select(field => (string)field.GetRawConstantValue()!).ToList();

        foreach (var code in codes.Except(notFailures))
            Assert.True(FailureClassifier.Of(ScenarioStates.Failed, code) is { } failureClass && FailureClasses.All.Contains(failureClass), code);
        foreach (var code in notFailures)
            Assert.Null(FailureClassifier.Of(ScenarioStates.Inconclusive, code));
    }

    [Theory]
    [InlineData(ExecutionCodes.ExpectationNotMet, FailureClasses.Functional)]
    [InlineData(ExecutionCodes.LocatorNotFound, FailureClasses.Functional)]
    [InlineData(ExecutionCodes.A11yViolation, FailureClasses.Functional)]
    [InlineData(ExecutionCodes.ScenarioTimeout, FailureClasses.Timeout)]
    [InlineData(ExecutionCodes.TotalTimeout, FailureClasses.Timeout)]
    [InlineData(ExecutionCodes.ApiTimeout, FailureClasses.Timeout)]
    [InlineData(ExecutionCodes.CredentialsMissing, FailureClasses.Authentication)]
    [InlineData(ExecutionCodes.BrowserFailed, FailureClasses.Infrastructure)]
    [InlineData(ExecutionCodes.ApiUnreachable, FailureClasses.Infrastructure)]
    [InlineData(ExecutionCodes.EngineRestarted, FailureClasses.Infrastructure)]
    [InlineData(ExecutionCodes.LocatorAmbiguous, FailureClasses.Plan)]
    [InlineData(ExecutionCodes.WriteNotConfirmed, FailureClasses.Plan)]
    [InlineData("DATA_TARGET_UNREACHABLE", FailureClasses.Data)]
    [InlineData("NETWORK_ORIGIN_DENIED", FailureClasses.Infrastructure)]
    public void O_tipo_do_problema_sai_do_codigo_e_so_dele(string code, string expected) =>
        Assert.Equal(expected, FailureClassifier.Of(ScenarioStates.Failed, code));

    [Fact]
    public void Cenario_que_passou_nao_tem_tipo_de_problema_e_o_tipo_nao_vai_para_o_disco_do_cenario_que_passou()
    {
        var passed = new ScenarioResult("home", "Home", ScenarioStates.Passed, null, null, [], [], []);
        var failed = new ScenarioResult("home", "Home", ScenarioStates.Failed, ExecutionCodes.ExpectationNotMet, "x", [], [], []);

        Assert.Null(passed.FailureClass);
        Assert.DoesNotContain("failureClass", System.Text.Json.JsonSerializer.Serialize(passed, Mariliz.Application.Integrations.IntegrationJson.Options), StringComparison.Ordinal);
        Assert.Contains("\"failureClass\":\"functional\"", System.Text.Json.JsonSerializer.Serialize(failed, Mariliz.Application.Integrations.IntegrationJson.Options), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_execucao_guarda_a_linha_do_tempo_na_ordem_com_o_tipo_do_problema_e_o_relatorio_a_mostra()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home.Replace("""{ "kind": "open", "path": "/" },""", """{ "kind": "open", "path": "/" }, { "kind": "wait_text", "text": "nunca aparece" },"""));
        _driver.OnStep = (_, step, _) => Task.FromResult(step.Kind == StepKinds.WaitText ? new BrowserStepResult(StepStates.Unmet, ExecutionCodes.ExpectationNotMet) : new BrowserStepResult(StepStates.Done));

        var execution = await Run(id, plan);

        var timeline = execution.Timeline!;
        Assert.Equal([TimelineKinds.RunStarted, TimelineKinds.ScenarioStarted, TimelineKinds.StepFinished, TimelineKinds.StepFinished, TimelineKinds.ScenarioFinished, TimelineKinds.RunFinished],
            timeline.Select(item => item.Kind));
        // O passo que não se cumpriu entra com o estado e o código; o que ficou sem rodar (pulado) não é evento, porque não aconteceu.
        var unmet = timeline.Single(item => item.State == StepStates.Unmet);
        Assert.Equal((1, ExecutionCodes.ExpectationNotMet), (unmet.StepIndex, unmet.Code));
        Assert.Equal((ScenarioStates.Failed, ExecutionCodes.ExpectationNotMet), (timeline[4].State, timeline[4].Code));
        Assert.Equal(FailureClasses.Functional, Scenario(execution, "home").FailureClass);

        var markdown = _execution.GetReport(_projectId, id)!.Markdown;
        Assert.Contains("| funcional | 1 |", markdown, StringComparison.Ordinal);
        Assert.Contains("Tipo do problema: funcional.", markdown, StringComparison.Ordinal);
        Assert.Contains("## Linha do tempo", markdown, StringComparison.Ordinal);
        Assert.Contains("Passo 2 do cenário \"Abrir o painel\": não se cumpriu (`EXPECTATION_NOT_MET`).", markdown, StringComparison.Ordinal);
        // O passo que deu certo fica na tabela do cenário, não na linha do tempo do relatório.
        Assert.DoesNotContain("Passo 1 do cenário", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Execucao_cancelada_fecha_a_linha_do_tempo_com_o_fim_uma_vez_so()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);
        var runId = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _driver.OnStep = async (_, step, _) =>
        {
            if (step.Kind == StepKinds.WaitVisible) _tracker.Cancel(await runId.Task);
            return new BrowserStepResult(StepStates.Done);
        };

        var run = _execution.Start(_projectId, id, plan.Hash, []);
        runId.SetResult(run.RunId);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(20));
        var execution = _execution.GetExecution(_projectId, id)!;

        Assert.Equal(ExecutionStates.Cancelled, execution.State);
        Assert.Single(execution.Timeline!, item => item.Kind == TimelineKinds.RunFinished);
        Assert.Equal(TimelineKinds.RunFinished, execution.Timeline![^1].Kind);
        Assert.Equal(ExecutionStates.Cancelled, execution.Timeline![^1].State);
    }

    [Fact]
    public async Task Localizador_ambiguo_bloqueia_o_cenario_e_o_motor_nao_escolhe_um_dos_elementos()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);
        _driver.OnStep = (_, step, _) => Task.FromResult(step.Kind == StepKinds.WaitVisible
            ? new BrowserStepResult(StepStates.Blocked, ExecutionCodes.LocatorAmbiguous, "2 elementos")
            : new BrowserStepResult(StepStates.Done));

        var execution = await Run(id, plan);

        var home = Scenario(execution, "home");
        Assert.Equal((ScenarioStates.Blocked, ExecutionCodes.LocatorAmbiguous), (home.State, home.Code));
        Assert.Contains("mais de um elemento", home.Reason, StringComparison.Ordinal);
        Assert.Empty(home.Evidence);
    }

    [Fact]
    public async Task Escrita_nao_declarada_barrada_reprova_o_cenario_mesmo_com_o_passo_concluido()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);
        _driver.OnStep = (page, step, _) =>
        {
            if (step.Kind == StepKinds.Open) page.Violate(new RequestViolation(ExecutionCodes.UndeclaredWrite, "POST", "http://localhost:3000", "fetch"));
            return Task.FromResult(new BrowserStepResult(StepStates.Done));
        };

        var execution = await Run(id, plan);

        var home = Scenario(execution, "home");
        Assert.Equal((ScenarioStates.Failed, ExecutionCodes.UndeclaredWrite), (home.State, home.Code));
        Assert.Equal(StepStates.Unmet, home.Steps[0].State);
    }

    [Fact]
    public async Task Origem_barrada_numa_chamada_da_pagina_bloqueia_e_numa_imagem_so_fica_anotada()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);
        _driver.OnStep = (page, step, _) =>
        {
            if (step.Kind == StepKinds.Open)
                page.Violate(new RequestViolation(NetworkDenials.Origin, "GET", "https://fonts.exemplo.test", "font"));
            return Task.FromResult(new BrowserStepResult(StepStates.Done));
        };

        var onlyFont = await Run(id, plan);
        Assert.Equal(ScenarioStates.Passed, Scenario(onlyFont, "home").State);
        Assert.Equal([$"{NetworkDenials.Origin} font https://fonts.exemplo.test"], Scenario(onlyFont, "home").Notes);

        _driver.OnStep = (page, step, _) =>
        {
            if (step.Kind == StepKinds.Open)
                page.Violate(new RequestViolation(NetworkDenials.Origin, "GET", "https://api.exemplo.test", "fetch"));
            return Task.FromResult(new BrowserStepResult(StepStates.Done));
        };
        var apiCall = await Run(id, plan);
        var home = Scenario(apiCall, "home");
        Assert.Equal((ScenarioStates.Blocked, NetworkDenials.Origin), (home.State, home.Code));
    }

    [Fact]
    public async Task O_detalhe_de_um_passo_passa_pelo_redator_antes_de_ser_gravado()
    {
        var id = await NewAssessment();
        Credentials(id);
        var plan = SetPlan(id, Home);
        _driver.OnStep = (_, step, _) => Task.FromResult(step.Kind == StepKinds.WaitVisible
            ? new BrowserStepResult(StepStates.Unmet, ExecutionCodes.ExpectationNotMet, $"esperava ver o campo com {Password}")
            : new BrowserStepResult(StepStates.Done));

        var execution = await Run(id, plan);

        var detail = Scenario(execution, "home").Steps[1].Detail!;
        Assert.DoesNotContain(Password, detail, StringComparison.Ordinal);
        Assert.Contains(ValueRedactor.Marker, detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_navegador_recebe_os_enderecos_que_o_motor_conferiu_e_nenhum_outro_nome()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);

        await Run(id, plan);

        var launch = _driver.Launch!;
        Assert.Equal([new BrowserHostRule("localhost", "127.0.0.1")], launch.HostRules);
        Assert.Equal(["http://localhost:3000"], launch.Scope.AllOrigins);
        Assert.True(_driver.SessionDisposed);
        Assert.All(_driver.Pages, page => Assert.True(page.Disposed));
    }

    [Fact]
    public async Task Um_nome_que_passou_a_apontar_para_outro_lugar_barra_a_execucao_antes_de_abrir_o_navegador()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);
        _resolver.Hosts["localhost"] = [IPAddress.Parse("93.184.216.34")];

        var execution = await Run(id, plan);

        Assert.Equal((ExecutionStates.Failed, NetworkDenials.AddressChanged), (execution.State, execution.Code));
        Assert.All(execution.Scenarios, scenario => Assert.Equal(ScenarioStates.NotRun, scenario.State));
        Assert.Equal(0, _driver.Opened);
        Assert.Equal(RunStates.Failed, _runs.LoadJournal(_projectId, execution.RunId)!.State);
    }

    [Fact]
    public async Task Navegador_que_nao_abre_deixa_todos_os_cenarios_nao_executados_com_o_motivo()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, LoginPlan);
        _driver.OpenFailure = new BrowserDriverException("BROWSER_LAUNCH_FAILED");

        var execution = await Run(id, plan);

        Assert.Equal((ExecutionStates.Failed, "BROWSER_LAUNCH_FAILED"), (execution.State, execution.Code));
        Assert.Equal(new ExecutionTotals(0, 0, 0, 0, 2), execution.Totals);
        Assert.Equal(StageStates.Failed, _service.Detail(_projectId, id).Assessment.Stages.Single(stage => stage.Name == StageNames.Execution).State);
    }

    [Fact]
    public async Task Cancelar_a_execucao_deixa_o_cenario_em_curso_inconclusivo_os_outros_nao_executados_e_solta_a_credencial()
    {
        var id = await NewAssessment();
        Credentials(id);
        var plan = SetPlan(id, LoginPlan);
        var inClick = new TaskCompletionSource();
        _driver.OnStep = async (_, step, ct) =>
        {
            if (step.Kind != StepKinds.Click) return new BrowserStepResult(StepStates.Done);
            inClick.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return new BrowserStepResult(StepStates.Done);
        };

        var run = _execution.Start(_projectId, id, plan.Hash, []);
        await inClick.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(_secrets.Status(id).Provided);
        _execution.Cancel(_projectId, id);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(10));

        var execution = _execution.GetExecution(_projectId, id)!;
        Assert.Equal(ExecutionStates.Cancelled, execution.State);
        Assert.Equal((ScenarioStates.Inconclusive, ExecutionCodes.RunCancelled), (Scenario(execution, "login").State, Scenario(execution, "login").Code));
        Assert.Equal(ScenarioStates.NotRun, Scenario(execution, "pedidos").State);
        Assert.False(_secrets.Status(id).Provided);
        Assert.Equal(RunStates.Cancelled, _runs.LoadJournal(_projectId, run.RunId)!.State);
    }

    [Fact]
    public async Task Apagar_a_avaliacao_no_meio_cancela_a_execucao_e_a_pasta_nao_renasce()
    {
        var id = await NewAssessment();
        Credentials(id);
        var plan = SetPlan(id, Home);
        var inStep = new TaskCompletionSource();
        _driver.OnStep = async (_, _, ct) =>
        {
            inStep.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return new BrowserStepResult(StepStates.Done);
        };

        var run = _execution.Start(_projectId, id, plan.Hash, []);
        await inStep.Task.WaitAsync(TimeSpan.FromSeconds(10));
        _execution.Remove(_projectId, id);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(File.Exists(Path.Combine(AssessmentFolder(id), "assessment.json")));
        Assert.False(File.Exists(Path.Combine(AssessmentFolder(id), "execution.json")));
        Assert.False(_secrets.Status(id).Provided);
        Assert.Equal(RunStates.Cancelled, run.State);
    }

    [Fact]
    public async Task O_prazo_do_cenario_deixa_inconclusivo_e_os_seguintes_ainda_rodam()
    {
        _execution = Build(new ExecutionLimits(TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(300), TimeSpan.FromMinutes(1), 1_000_000, 10_000));
        var id = await NewAssessment();
        var plan = SetPlan(id, LoginPlan.Replace("\"secret\": \"username\"", "\"text\": \"Ana\"").Replace("\"secret\": \"password\"", "\"text\": \"x\"").Replace("\"value\": \"Senha\"", "\"value\": \"Segunda\""));
        _driver.OnStep = async (page, step, ct) =>
        {
            if (_driver.Pages.Count == 1 && step.Kind == StepKinds.Click) await Task.Delay(Timeout.Infinite, ct);
            return new BrowserStepResult(StepStates.Done);
        };

        var execution = await Run(id, plan);

        var login = Scenario(execution, "login");
        Assert.Equal((ScenarioStates.Inconclusive, ExecutionCodes.ScenarioTimeout), (login.State, login.Code));
        Assert.Equal(ScenarioStates.Passed, Scenario(execution, "pedidos").State);
        Assert.Equal(ExecutionStates.Finished, execution.State);
    }

    [Fact]
    public async Task O_prazo_total_interrompe_o_cenario_em_curso_e_deixa_os_outros_nao_executados()
    {
        _execution = Build(new ExecutionLimits(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(1), TimeSpan.FromMilliseconds(300), 1_000_000, 10_000));
        var id = await NewAssessment();
        Credentials(id);
        var plan = SetPlan(id, LoginPlan);
        _driver.OnStep = async (_, step, ct) =>
        {
            if (step.Kind == StepKinds.Click) await Task.Delay(Timeout.Infinite, ct);
            return new BrowserStepResult(StepStates.Done);
        };

        var execution = await Run(id, plan);

        Assert.Equal((ScenarioStates.Inconclusive, ExecutionCodes.TotalTimeout), (Scenario(execution, "login").State, Scenario(execution, "login").Code));
        Assert.Equal((ScenarioStates.NotRun, ExecutionCodes.TotalTimeout), (Scenario(execution, "pedidos").State, Scenario(execution, "pedidos").Code));
        Assert.Equal(ExecutionCodes.TotalTimeout, execution.Code);
    }

    [Fact]
    public async Task Evidencia_alem_do_teto_nao_e_gravada_e_o_cenario_fica_inconclusivo_em_vez_de_aprovado()
    {
        _execution = Build(new ExecutionLimits(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1), 10, 10_000));
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);

        var execution = await Run(id, plan);

        var home = Scenario(execution, "home");
        Assert.Equal((ScenarioStates.Inconclusive, ExecutionCodes.EvidenceMissing), (home.State, home.Code));
        Assert.Empty(home.Evidence);
    }

    [Fact]
    public async Task Evidencia_alterada_depois_da_execucao_nao_confere_mais_com_o_hash()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);
        var execution = await Run(id, plan);
        var evidence = Scenario(execution, "home").Evidence.Single();

        File.AppendAllText(Path.Combine(AssessmentFolder(id), evidence.File), "alterada");

        Assert.False(_store.VerifyEvidence(_projectId, id, evidence));
    }

    [Fact]
    public async Task Cenario_que_escreve_fora_do_ambiente_local_pede_confirmacao_por_cenario()
    {
        _resolver.Hosts["app.exemplo.test"] = [IPAddress.Parse("93.184.216.34")];
        var id = await NewAssessment(new EnvironmentInput(EnvironmentKinds.Staging, "https://app.exemplo.test", [], [], false));
        Credentials(id);
        var plan = SetPlan(id, LoginPlan);

        var refused = await Run(id, plan);
        Credentials(id);
        var confirmed = await Run(id, plan, "login");

        Assert.Equal((ScenarioStates.Blocked, ExecutionCodes.WriteNotConfirmed), (Scenario(refused, "login").State, Scenario(refused, "login").Code));
        Assert.Equal(ScenarioStates.Passed, Scenario(refused, "pedidos").State);
        Assert.Equal(ScenarioStates.Passed, Scenario(confirmed, "login").State);
        Assert.Equal([new BrowserHostRule("app.exemplo.test", "93.184.216.34")], _driver.Launch!.HostRules);
    }

    // ---- achados da revisão independente ----

    private static AssessmentPlan OneScenario(params PlanStep[] steps) => new(PlanContract.Version, [new PlanScenario("s", "s", steps)]);

    private static readonly PlanStep OpenHome = new(StepKinds.Open, Path: "/");

    [Fact]
    public void Expectativa_vazia_ou_cenario_que_nao_abre_a_aplicacao_nao_e_aceito()
    {
        var emptyText = PlanValidator.Check(OneScenario(OpenHome, new PlanStep(StepKinds.WaitText, Text: "  ")));
        var noOpen = PlanValidator.Check(OneScenario(new PlanStep(StepKinds.ConsoleClean)));

        Assert.Contains(emptyText.Problems, problem => problem.Code == PlanProblems.TextInvalid);
        Assert.Contains(noOpen.Problems, problem => problem.Code == PlanProblems.OpenFirst);
    }

    [Fact]
    public void A_senha_tambem_e_recusada_no_nome_do_localizador_no_caminho_da_escrita_e_no_titulo_com_controle()
    {
        var redactor = new ValueRedactor([Password]);
        var inLocator = PlanValidator.Check(OneScenario(OpenHome, new PlanStep(StepKinds.WaitVisible, new StepLocator(LocatorKinds.Label, null, $"campo {Password}"))), redactor);
        var inWrite = PlanValidator.Check(new AssessmentPlan(PlanContract.Version,
            [new PlanScenario("s", "s", [OpenHome, new PlanStep(StepKinds.ConsoleClean)], [new DeclaredWrite("POST", "/x/" + Password.Replace("/", "").Replace(" ", "").Replace("&", ""))])]),
            new ValueRedactor([Password.Replace("/", "").Replace(" ", "").Replace("&", "")]));
        var control = PlanValidator.Check(new AssessmentPlan(PlanContract.Version, [new PlanScenario("s", "linha\nnova", [OpenHome, new PlanStep(StepKinds.ConsoleClean)])]));

        Assert.Contains(inLocator.Problems, problem => problem.Code == PlanProblems.SecretInText);
        Assert.Contains(inWrite.Problems, problem => problem.Code == PlanProblems.SecretInText);
        Assert.Contains(control.Problems, problem => problem.Code == PlanProblems.ScenarioTitle);
    }

    [Theory]
    [InlineData("con")]
    [InlineData("nul")]
    [InlineData("com1")]
    [InlineData("lpt9")]
    public void Id_de_cenario_que_e_nome_de_dispositivo_do_windows_e_recusado(string id)
    {
        var plan = new AssessmentPlan(PlanContract.Version, [new PlanScenario(id, "s", [OpenHome, new PlanStep(StepKinds.ConsoleClean)])]);

        Assert.Contains(PlanValidator.Check(plan).Problems, problem => problem.Code == PlanProblems.ScenarioId);
    }

    [Theory]
    [InlineData("/ação")]
    [InlineData("/a\u2028b")]
    public void Caminho_so_aceita_ascii_visivel(string path)
    {
        Assert.False(PlanValidator.Check(OneScenario(new PlanStep(StepKinds.Open, Path: path), new PlanStep(StepKinds.ConsoleClean))).Accepted);
    }

    [Fact]
    public async Task Escrita_que_a_pagina_dispara_depois_do_ultimo_passo_ainda_reprova_o_cenario()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);
        _driver.OnStep = (page, step, _) =>
        {
            if (step.Kind == StepKinds.WaitVisible) page.ViolateOnNextTake(new RequestViolation(ExecutionCodes.UndeclaredWrite, "POST", "http://localhost:3000", "fetch"));
            return Task.FromResult(new BrowserStepResult(StepStates.Done));
        };

        var execution = await Run(id, plan);

        var home = Scenario(execution, "home");
        Assert.Equal((ScenarioStates.Failed, ExecutionCodes.UndeclaredWrite), (home.State, home.Code));
    }

    [Fact]
    public async Task Credencial_descartada_no_meio_bloqueia_os_passos_seguintes_e_o_redator_continua_valendo()
    {
        var id = await NewAssessment();
        Credentials(id);
        var plan = SetPlan(id, LoginPlan);
        _driver.OnStep = (page, step, _) =>
        {
            if (step.Kind == StepKinds.Open && _driver.Pages.Count == 1) _service.DiscardCredentials(_projectId, id);
            return Task.FromResult(new BrowserStepResult(StepStates.Done));
        };

        var execution = await Run(id, plan);

        var login = Scenario(execution, "login");
        Assert.Equal((ScenarioStates.Blocked, ExecutionCodes.CredentialsMissing), (login.State, login.Code));
        Assert.DoesNotContain(_driver.Pages[0].Steps, step => step.Sensitive);
    }

    [Fact]
    public async Task A_credencial_sai_da_memoria_antes_de_o_navegador_fechar()
    {
        var id = await NewAssessment();
        Credentials(id);
        var plan = SetPlan(id, LoginPlan);
        bool? providedWhenClosing = null;
        _driver.OnClose = () => providedWhenClosing = _secrets.Status(id).Provided;

        await Run(id, plan);

        Assert.False(providedWhenClosing);
    }

    [Fact]
    public async Task Observacao_e_codigo_do_adaptador_passam_pelo_redator_e_pelo_formato_fechado()
    {
        var id = await NewAssessment();
        Credentials(id);
        var plan = SetPlan(id, Home);
        _driver.OnStep = (page, step, _) =>
        {
            if (step.Kind == StepKinds.Open)
                page.Violate(new RequestViolation("codigo livre com espaco", "GET", $"https://{Uri.EscapeDataString(Password)}.exemplo.test", "image"));
            return Task.FromResult(step.Kind == StepKinds.WaitVisible
                ? new BrowserStepResult(StepStates.Unmet, $"texto livre {Password}", "x")
                : new BrowserStepResult(StepStates.Done));
        };

        var execution = await Run(id, plan);

        var home = Scenario(execution, "home");
        Assert.Equal(ExecutionCodes.StepError, home.Code);
        Assert.DoesNotContain(Uri.EscapeDataString(Password), System.Text.Json.JsonSerializer.Serialize(execution), StringComparison.Ordinal);
        Assert.DoesNotContain(Password, EverythingUnderData(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancelamento_que_nao_e_do_motor_vira_falha_do_navegador_naquele_cenario_e_os_outros_rodam()
    {
        var id = await NewAssessment();
        Credentials(id);
        var plan = SetPlan(id, LoginPlan);
        _driver.OnStep = (_, step, _) =>
        {
            if (_driver.Pages.Count == 1 && step.Kind == StepKinds.Click) throw new OperationCanceledException(new CancellationTokenSource().Token);
            return Task.FromResult(new BrowserStepResult(StepStates.Done));
        };

        var execution = await Run(id, plan);

        Assert.Equal((ScenarioStates.Inconclusive, ExecutionCodes.BrowserFailed), (Scenario(execution, "login").State, Scenario(execution, "login").Code));
        Assert.Equal(ScenarioStates.Passed, Scenario(execution, "pedidos").State);
        Assert.Equal(ExecutionStates.Finished, execution.State);
    }

    [Fact]
    public async Task O_adaptador_recebe_o_limite_do_retrato()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);

        await Run(id, plan);

        Assert.Equal(ExecutionLimits.Default.MaxSnapshotChars, _driver.Pages[0].LastMaxChars);
    }

    [Fact]
    public async Task Trocar_o_plano_com_a_execucao_em_curso_e_recusado()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);
        var held = new TaskCompletionSource();
        _driver.OnStep = async (_, _, ct) =>
        {
            held.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return new BrowserStepResult(StepStates.Done);
        };

        var run = _execution.Start(_projectId, id, plan.Hash, []);
        await held.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var failure = Assert.Throws<EngineException>(() => _execution.SetPlan(_projectId, id, JsonNode.Parse(LoginPlan)));
        _execution.Cancel(_projectId, id);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(EngineErrors.RunInProgress().Code, failure.Code);
        Assert.Equal(plan.Hash, _execution.GetPlan(_projectId, id)!.Hash);
    }

    [Fact]
    public async Task Plano_gravado_sem_normalizar_mesmo_com_hash_refeito_nao_roda()
    {
        var id = await NewAssessment();
        var raw = new AssessmentPlan(PlanContract.Version, [new PlanScenario("s", "s",
            [OpenHome, new PlanStep(StepKinds.WaitResponse, Path: "/api", Status: 200)])]);
        _store.SavePlan(_projectId, id, new StoredPlan(PlanHash.Of(raw), _clock.UtcNow, raw));

        var failure = Assert.Throws<EngineException>(() => _execution.Start(_projectId, id, PlanHash.Of(raw), []));

        Assert.Equal(ExecutionErrors.PlanMissing, failure.Code);
        Assert.Equal(0, _driver.Opened);
    }

    [Fact]
    public async Task Cenario_reprovado_deixa_a_execucao_concluida_com_limitacoes()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);
        _driver.OnStep = (_, step, _) => Task.FromResult(step.Kind == StepKinds.WaitVisible ? new BrowserStepResult(StepStates.Unmet, ExecutionCodes.ExpectationNotMet) : new BrowserStepResult(StepStates.Done));

        var execution = await Run(id, plan);

        Assert.Equal(RunStates.CompletedWithLimitations, _runs.LoadJournal(_projectId, execution.RunId)!.State);
    }

    [Fact]
    public async Task A_auditoria_do_inicio_registra_o_ambiente_e_os_cenarios_confirmados()
    {
        _resolver.Hosts["app.exemplo.test"] = [IPAddress.Parse("93.184.216.34")];
        var id = await NewAssessment(new EnvironmentInput(EnvironmentKinds.Staging, "https://app.exemplo.test", [], [], false));
        Credentials(id);
        var plan = SetPlan(id, LoginPlan);

        await Run(id, plan, "login");

        var started = _audit.Entries.Single(entry => entry.Action == Audit.AuditActions.QualityAssessmentRunStarted);
        Assert.Contains("staging", started.Detail, StringComparison.Ordinal);
        Assert.Contains("login", started.Detail, StringComparison.Ordinal);
    }

    // ---- o que impede a execução de começar ----

    [Fact]
    public async Task So_roda_o_plano_cujo_hash_foi_aprovado()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);

        var changed = Assert.Throws<EngineException>(() => _execution.Start(_projectId, id, new string('0', 64), []));
        var other = await NewAssessment();
        var none = Assert.Throws<EngineException>(() => _execution.Start(_projectId, other, plan.Hash, []));

        Assert.Equal(ExecutionErrors.PlanChanged, changed.Code);
        Assert.Equal(ExecutionErrors.PlanMissing, none.Code);
        Assert.Equal(0, _driver.Opened);
    }

    [Fact]
    public async Task Plano_mexido_a_mao_em_disco_nao_confere_com_o_hash_e_nao_roda()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);
        var file = Path.Combine(AssessmentFolder(id), "plan.json");
        File.WriteAllText(file, File.ReadAllText(file).Replace("Abrir o painel", "Apagar tudo"));

        var failure = Assert.Throws<EngineException>(() => _execution.Start(_projectId, id, plan.Hash, []));

        Assert.Equal(ExecutionErrors.PlanMissing, failure.Code);
    }

    [Fact]
    public async Task Senha_informada_depois_do_plano_que_a_traz_em_texto_impede_a_execucao()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home.Replace("\"title\": \"Abrir o painel\"", $"\"title\": \"Abrir com {Password}\""));
        Credentials(id);

        var failure = Assert.Throws<EngineException>(() => _execution.Start(_projectId, id, plan.Hash, []));

        Assert.Equal(ExecutionErrors.PlanHasSecret, failure.Code);
    }

    [Fact]
    public async Task Senha_em_texto_no_plano_e_recusada_quando_a_credencial_ja_esta_na_memoria()
    {
        var id = await NewAssessment();
        Credentials(id);

        var submission = _execution.SetPlan(_projectId, id, JsonNode.Parse(Home.Replace("\"title\": \"Abrir o painel\"", $"\"title\": \"Abrir com {Password}\"")));

        Assert.False(submission.Accepted);
        Assert.Equal(PlanProblems.SecretInText, Assert.Single(submission.Problems).Code);
    }

    [Fact]
    public async Task Ambiente_que_nao_passou_na_conferencia_nao_executa()
    {
        _probe.Reply = (_, _) => throw new EnvironmentProbeException(ProbeFailures.Refused);
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);

        var failure = Assert.Throws<EngineException>(() => _execution.Start(_projectId, id, plan.Hash, []));

        Assert.Equal(ExecutionErrors.EnvironmentNotReady, failure.Code);
    }

    [Fact]
    public async Task Sem_o_componente_de_navegador_a_execucao_recusa_com_o_motivo_e_nada_e_simulado()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);
        _driver.Status = new BrowserAvailability(false, "O componente de navegador ainda não está instalado neste computador.");

        var failure = Assert.Throws<EngineException>(() => _execution.Start(_projectId, id, plan.Hash, []));

        Assert.Equal(ExecutionErrors.BrowserUnavailable, failure.Code);
        Assert.Contains("não está instalado", failure.Message, StringComparison.Ordinal);
        Assert.Null(_execution.GetExecution(_projectId, id));
        Assert.Equal(0, _driver.Opened);
    }

    [Fact]
    public async Task Uma_execucao_por_projeto_de_cada_vez()
    {
        var first = await NewAssessment();
        var second = await NewAssessment();
        var planOne = SetPlan(first, Home);
        var planTwo = SetPlan(second, Home);
        var held = new TaskCompletionSource();
        _driver.OnStep = async (_, _, ct) =>
        {
            held.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return new BrowserStepResult(StepStates.Done);
        };

        var run = _execution.Start(_projectId, first, planOne.Hash, []);
        await held.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var failure = Assert.ThrowsAny<EngineException>(() => _execution.Start(_projectId, second, planTwo.Hash, []));
        _execution.Cancel(_projectId, first);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(EngineErrors.RunInProgress().Code, failure.Code);
    }

    [Fact]
    public async Task Uma_nova_execucao_apaga_as_evidencias_da_anterior()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);
        var first = await Run(id, plan);
        var firstFile = Path.Combine(AssessmentFolder(id), Scenario(first, "home").Evidence.Single().File);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(firstFile)!, "99-resto.txt"), "sobra");

        await Run(id, plan);

        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(firstFile)!, "99-resto.txt")));
        Assert.True(File.Exists(firstFile));
    }

    [Fact]
    public async Task Ao_terminar_as_credenciais_saem_da_memoria_e_a_auditoria_registra_so_o_que_aconteceu()
    {
        var id = await NewAssessment();
        Credentials(id);
        var plan = SetPlan(id, LoginPlan);

        await Run(id, plan);

        Assert.False(_secrets.Status(id).Provided);
        var actions = _audit.Entries.Select(entry => entry.Action).ToList();
        Assert.Contains(Audit.AuditActions.QualityAssessmentRunStarted, actions);
        Assert.Contains(Audit.AuditActions.QualityAssessmentRunFinished, actions);
        Assert.Contains(Audit.AuditActions.QualityAssessmentCredentialsDiscarded, actions);
        Assert.All(_audit.Entries, entry => Assert.DoesNotContain(Username, entry.Detail, StringComparison.Ordinal));
    }

    // ---- a queda do motor ----

    [Fact]
    public async Task Execucao_interrompida_pela_queda_vira_falha_e_os_cenarios_que_faltam_ficam_marcados()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, LoginPlan);
        var done = new ScenarioResult("login", "Entrar", ScenarioStates.Passed, null, null, [], [], []);
        _store.SaveExecution(_projectId, id, new ExecutionRecord(ExecutionContract.Version, id, "run-aaaaaaaaaaaa", plan.Hash, ExecutionStates.Running, _clock.UtcNow, null, null,
            [done], ExecutionTotals.Of([done]), []));
        _runs.SaveJournal(new RunJournal { RunId = "run-aaaaaaaaaaaa", ProjectId = _projectId, Kind = RunKinds.Assessment, State = RunStates.Running, StartedAt = _clock.UtcNow });

        var marked = AssessmentRecovery.MarkInterrupted(_runs, _store, _store, _clock);

        Assert.Equal(1, marked);
        var journal = _runs.LoadJournal(_projectId, "run-aaaaaaaaaaaa")!;
        Assert.Equal((RunStates.Failed, ExecutionCodes.EngineRestarted), (journal.State, journal.Error));
        var execution = _store.FindExecution(_projectId, id)!;
        Assert.Equal((ExecutionStates.Interrupted, ExecutionCodes.EngineRestarted), (execution.State, execution.Code));
        Assert.Equal([ScenarioStates.Passed, ScenarioStates.Inconclusive], execution.Scenarios.Select(scenario => scenario.State).Take(2));
        Assert.Equal(StageStates.Failed, _service.Detail(_projectId, id).Assessment.Stages.Single(stage => stage.Name == StageNames.Execution).State);
        Assert.Equal(0, AssessmentRecovery.MarkInterrupted(_runs, _store, _store, _clock));
        // O relatório sai também da execução que a queda interrompeu.
        var report = _store.FindReport(_projectId, id)!;
        Assert.Contains("O Spock foi encerrado no meio da execução: 1 de 2 cenário(s) passaram antes disso.", report, StringComparison.Ordinal);
        Assert.Equal(StageStates.Done, _service.Detail(_projectId, id).Assessment.Stages.Single(stage => stage.Name == StageNames.Report).State);
    }

    // ---- o relatório e o histórico ----

    [Fact]
    public async Task Ao_terminar_a_execucao_grava_o_relatorio_sem_a_senha_e_marca_a_etapa()
    {
        var id = await NewAssessment();
        Credentials(id);
        var plan = SetPlan(id, LoginPlan);
        // A página repete a senha: o que o relatório mostra vem do que já passou pelo redator, e a senha não está nele.
        _driver.OnStep = (page, _, _) =>
        {
            page.Snapshot = () => $"- text: valor {Password}";
            return Task.FromResult(new BrowserStepResult(StepStates.Done));
        };

        var execution = await Run(id, plan);
        var report = _execution.GetReport(_projectId, id)!;

        Assert.Equal((execution.RunId, plan.Hash, ExecutionStates.Finished), (report.RunId, report.PlanHash, report.State));
        Assert.Contains("# Relatório da avaliação do sistema", report.Markdown, StringComparison.Ordinal);
        Assert.Contains("Todos os 2 cenários passaram.", report.Markdown, StringComparison.Ordinal);
        Assert.Contains("### 1. Entrar com as credenciais de teste: passou", report.Markdown, StringComparison.Ordinal);
        Assert.Contains("preencher label \"Senha\" com a senha de teste", report.Markdown, StringComparison.Ordinal);
        Assert.Contains("`POST /login`", report.Markdown, StringComparison.Ordinal);
        Assert.Contains(Scenario(execution, "login").Evidence[0].Sha256[..12], report.Markdown, StringComparison.Ordinal);
        Assert.Contains("Não há isolamento de rede", report.Markdown, StringComparison.Ordinal);
        Assert.Contains("foi descartada quando a execução terminou", report.Markdown, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, EverythingUnderData(), StringComparison.Ordinal);
        Assert.DoesNotContain(Username, report.Markdown, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(AssessmentFolder(id), "report.md")));
        Assert.Equal(StageStates.Done, _service.Detail(_projectId, id).Assessment.Stages.Single(stage => stage.Name == StageNames.Report).State);
    }

    [Fact]
    public async Task O_relatorio_da_execucao_que_nao_rodou_diz_o_que_nao_rodou()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, LoginPlan);
        _driver.OpenFailure = new BrowserDriverException("BROWSER_LAUNCH_FAILED");

        await Run(id, plan);
        var report = _execution.GetReport(_projectId, id)!;

        Assert.Equal(ExecutionStates.Failed, report.State);
        Assert.Contains("A execução não chegou a rodar nenhum cenário (`BROWSER_LAUNCH_FAILED`).", report.Markdown, StringComparison.Ordinal);
        Assert.Contains("### 2. Ver a lista de pedidos: não rodou", report.Markdown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_relatorio_da_execucao_cancelada_conta_quantos_passaram_antes()
    {
        var id = await NewAssessment();
        Credentials(id);
        var plan = SetPlan(id, LoginPlan);
        var inClick = new TaskCompletionSource();
        _driver.OnStep = async (_, step, ct) =>
        {
            if (step.Kind != StepKinds.Click) return new BrowserStepResult(StepStates.Done);
            inClick.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return new BrowserStepResult(StepStates.Done);
        };

        var run = _execution.Start(_projectId, id, plan.Hash, []);
        await inClick.Task.WaitAsync(TimeSpan.FromSeconds(10));
        _execution.Cancel(_projectId, id);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(10));

        var report = _execution.GetReport(_projectId, id)!;
        Assert.Equal(ExecutionStates.Cancelled, report.State);
        Assert.Contains("A execução foi cancelada: 0 de 2 cenário(s) passaram antes disso.", report.Markdown, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, report.Markdown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Uma_avaliacao_sem_execucao_nao_tem_relatorio_e_um_plano_novo_volta_a_etapa_para_pendente()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);
        Assert.Null(_execution.GetReport(_projectId, id));

        await Run(id, plan);
        Assert.NotNull(_execution.GetReport(_projectId, id));
        SetPlan(id, LoginPlan);

        Assert.Equal(StageStates.Pending, _service.Detail(_projectId, id).Assessment.Stages.Single(stage => stage.Name == StageNames.Report).State);
    }

    [Fact]
    public async Task Uma_nova_execucao_apaga_o_relatorio_da_anterior_antes_de_o_novo_existir()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);
        await Run(id, plan);
        var started = new TaskCompletionSource();
        _driver.OnStep = async (_, _, ct) =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return new BrowserStepResult(StepStates.Done);
        };

        var run = _execution.Start(_projectId, id, plan.Hash, []);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Null(_execution.GetReport(_projectId, id));
        _execution.Cancel(_projectId, id);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task O_historico_conta_so_o_que_esta_gravado()
    {
        var first = await NewAssessment();
        var firstPlan = SetPlan(first, LoginPlan);
        Credentials(first);
        await Run(first, firstPlan);
        var second = await NewAssessment();
        var third = await NewAssessment();
        _service.Cancel(_projectId, third);
        var failing = await NewAssessment();
        var failingPlan = SetPlan(failing, Home);
        _driver.OpenFailure = new BrowserDriverException("BROWSER_LAUNCH_FAILED");
        await Run(failing, failingPlan);

        var history = _execution.History(_projectId);

        Assert.Equal((4, 3, 1, 2), (history.Counts.Assessments, history.Counts.Open, history.Counts.Cancelled, history.Counts.Executed));
        Assert.Equal(new ExecutionTotals(2, 0, 0, 0, 1), history.Counts.Scenarios);
        Assert.Equal(4, history.Items.Count);
        var withResult = history.Items.Single(item => item.Id == first);
        Assert.Equal((ExecutionStates.Finished, true), (withResult.ExecutionState, withResult.HasReport));
        Assert.Equal(new ExecutionTotals(2, 0, 0, 0, 0), withResult.Totals);
        var untouched = history.Items.Single(item => item.Id == second);
        Assert.Equal((null, null, false), (untouched.ExecutionState, untouched.Totals, untouched.HasReport));
    }

    [Fact]
    public async Task O_historico_nao_conta_uma_execucao_em_andamento()
    {
        var id = await NewAssessment();
        var plan = SetPlan(id, Home);
        var started = new TaskCompletionSource();
        _driver.OnStep = async (_, _, ct) =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return new BrowserStepResult(StepStates.Done);
        };

        var run = _execution.Start(_projectId, id, plan.Hash, []);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var history = _execution.History(_projectId);
        _execution.Cancel(_projectId, id);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal((1, 0), (history.Counts.Assessments, history.Counts.Executed));
        Assert.Equal(ExecutionStates.Running, history.Items[0].ExecutionState);
        Assert.Equal(new ExecutionTotals(0, 0, 0, 0, 0), history.Counts.Scenarios);
    }

    // ---- o protocolo ----

    private EngineSession Session() => new("test", workspace: Workspace(), qualityAssessment: _service, qualityExecution: _execution,
        qualityProposals: new AssessmentPlanProposalService(Workspace(), new TestFilesFactory()), tracker: _tracker, runs: new RunQueries(_tracker, _runs, new RunCatalog(_runs, Workspace(), _tracker, null)));

    private static JsonObject Call(EngineSession session, string method, JsonObject parameters) =>
        session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;

    [Fact]
    public async Task O_protocolo_registra_o_plano_devolve_os_problemas_executa_e_responde_o_resultado()
    {
        var session = Session();
        var id = await NewAssessment();
        var target = new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id };

        var rejected = Call(session, ProtocolMethods.QualityAssessmentPlanSet, new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id, ["plan"] = JsonNode.Parse("""{ "contract": "quality.plan.v1", "scenarios": [] }""") });
        var accepted = Call(session, ProtocolMethods.QualityAssessmentPlanSet, new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id, ["plan"] = JsonNode.Parse(Home) });
        var hash = accepted["result"]!["plan"]!["hash"]!.GetValue<string>();
        var read = Call(session, ProtocolMethods.QualityAssessmentPlanGet, target.DeepClone().AsObject());
        var wrongHash = Call(session, ProtocolMethods.QualityAssessmentRun, new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id, ["planHash"] = "x" });
        var started = Call(session, ProtocolMethods.QualityAssessmentRun, new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id, ["planHash"] = hash });
        var runId = started["result"]!["runId"]!.GetValue<string>();
        await _tracker.Find(runId)!.Completion!.WaitAsync(TimeSpan.FromSeconds(20));
        var execution = Call(session, ProtocolMethods.QualityAssessmentExecution, target.DeepClone().AsObject());
        var report = Call(session, ProtocolMethods.QualityAssessmentReport, target.DeepClone().AsObject());
        // Depois de executar, a leitura do plano traz a versão que foi aprovada.
        var readAfterRun = Call(session, ProtocolMethods.QualityAssessmentPlanGet, target.DeepClone().AsObject());
        var history = Call(session, ProtocolMethods.QualityAssessmentHistory, new JsonObject { ["projectId"] = _projectId });

        Assert.False(rejected["result"]!["accepted"]!.GetValue<bool>());
        Assert.Equal(PlanProblems.Empty, rejected["result"]!["problems"]![0]!["code"]!.GetValue<string>());
        Assert.True(accepted["result"]!["accepted"]!.GetValue<bool>());
        Assert.Equal(hash, read["result"]!["plan"]!["hash"]!.GetValue<string>());
        Assert.Equal(ExecutionErrors.PlanChanged, wrongHash["error"]!["code"]!.GetValue<string>());
        Assert.Equal("finished", execution["result"]!["execution"]!["state"]!.GetValue<string>());
        Assert.Equal(1, execution["result"]!["execution"]!["totals"]!["passed"]!.GetValue<int>());
        // Passo que deu certo não leva código de motivo: "feito" não pode parecer erro para quem lê o resultado.
        Assert.All(execution["result"]!["execution"]!["scenarios"]![0]!["steps"]!.AsArray(), step => Assert.Null(step!["code"]));
        // O que a tela lê: o desenho vem do motor de verdade, então a interface não confere contra um formato escrito à mão.
        GoldenFixtures.Check("quality-assessment-plan", Scrub(accepted["result"]!.AsObject()));
        GoldenFixtures.Check("quality-assessment-plan-rejected", Scrub(rejected["result"]!.AsObject()));
        GoldenFixtures.Check("quality-assessment-plan-get", Scrub(readAfterRun["result"]!.AsObject()));
        GoldenFixtures.Check("quality-assessment-execution", Scrub(execution["result"]!.AsObject()));
        Assert.Equal("finished", report["result"]!["report"]!["state"]!.GetValue<string>());
        Assert.StartsWith("# Relatório da avaliação do sistema", report["result"]!["report"]!["markdown"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(1, history["result"]!["history"]!["counts"]!["scenarios"]!["passed"]!.GetValue<int>());
        GoldenFixtures.Check("quality-assessment-report", Scrub(report["result"]!.AsObject()));
        GoldenFixtures.Check("quality-assessment-history", Scrub(history["result"]!.AsObject()));
    }

    [Fact]
    public void O_plano_gravado_pelo_agente_volta_conferido_pelo_protocolo_sem_executar_nada()
    {
        var session = Session();
        var target = new JsonObject { ["projectId"] = _projectId };

        var none = Call(session, ProtocolMethods.QualityAssessmentPlanProposal, target.DeepClone().AsObject());
        _project.Write(".spock/assessment-plan.json", Home);
        var valid = Call(session, ProtocolMethods.QualityAssessmentPlanProposal, target.DeepClone().AsObject());
        _project.Write(".spock/assessment-plan.json", """{ "contract": "quality.plan.v1", "scenarios": [ { "id": "a", "title": "A", "steps": [ { "kind": "open", "path": "/" } ] } ] }""");
        var invalid = Call(session, ProtocolMethods.QualityAssessmentPlanProposal, target.DeepClone().AsObject());
        _project.Write(".spock/assessment-plan.json", """{ "contract": "quality.plan.v1", "scenarios": [], "extra": 1 }""");
        var unreadable = Call(session, ProtocolMethods.QualityAssessmentPlanProposal, target.DeepClone().AsObject());

        Assert.Null(none["result"]!["proposal"]);
        Assert.True(valid["result"]!["proposal"]!["valid"]!.GetValue<bool>());
        Assert.False(invalid["result"]!["proposal"]!["valid"]!.GetValue<bool>());
        Assert.Equal(PlanProblems.NoExpectation, invalid["result"]!["proposal"]!["problems"]![0]!["code"]!.GetValue<string>());
        Assert.Equal(PlanProblems.Unreadable, unreadable["result"]!["proposal"]!["problems"]![0]!["code"]!.GetValue<string>());
        // Ler a proposta não cria avaliação, plano nem execução.
        Assert.Empty(_service.List(_projectId, 10));
        GoldenFixtures.Check("quality-assessment-plan-proposal", Scrub(valid["result"]!.AsObject()));
        GoldenFixtures.Check("quality-assessment-plan-proposal-rejected", Scrub(invalid["result"]!.AsObject()));
    }

    private JsonNode Scrub(JsonObject node)
    {
        var text = GoldenFixtures.Normalize(node, _projectId, Path.GetFileName(_project.Root)).ToJsonString();
        text = System.Text.RegularExpressions.Regex.Replace(text, "asm-[0-9a-f]{12}", "asm-000000000000");
        return JsonNode.Parse(text)!;
    }

    [Fact]
    public void Os_metodos_novos_so_a_interface_chama_e_so_o_historico_e_lento()
    {
        string[] added = [ProtocolMethods.QualityAssessmentPlanSet, ProtocolMethods.QualityAssessmentPlanGet, ProtocolMethods.QualityAssessmentPlanProposal, ProtocolMethods.QualityAssessmentRun, ProtocolMethods.QualityAssessmentExecution,
            ProtocolMethods.QualityAssessmentReport];

        Assert.All(added, method => Assert.Contains(method, ProtocolMethods.QualityAssessment));
        Assert.All(added, method => Assert.DoesNotContain(method, ProtocolMethods.Slow));
        // O histórico lê o git para o sinal de mudanças da cobertura: roda fora do laço, como a regressão pelo diff.
        Assert.Contains(ProtocolMethods.QualityAssessmentHistory, ProtocolMethods.Slow);
    }
}
