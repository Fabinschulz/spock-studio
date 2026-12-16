using System.Text.Json;
using Mariliz.Application.Boot;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Iteration;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Planning;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Delivery;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Pipeline;
using Mariliz.Infrastructure.Planning;
using RiskKinds = Mariliz.Application.Quality.Delivery.RiskKinds;

namespace Mariliz.Application.Tests;

// O ciclo de rejeição e iteração: a decisão da pessoa, a análise crítica por regra, a reabertura só do que a divergência afeta, o limite, a
// idempotência e o que sobrevive ao app fechar. A avaliação das tabelas de causa vem de leituras combinadas (cada regra precisa do seu dado);
// o último teste usa git, revisão e a avaliação de entrega de verdade.
public sealed class IterationServiceTests : IDisposable
{
    private static readonly string Hash = new('a', 64);
    private const string Why = "A entrega não cobre o pedido do ticket.";
    private const string Problem = "O frete sai sem o desconto combinado.";
    private const string Expected = "O frete sai com o desconto aplicado.";

    private static int _pullRequests = 100;

    private readonly TempProject _project = new();
    private readonly string _projectId;
    private readonly FakeClock _clock = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly FilePipelineStore _store;
    private readonly FilePlanStore _plans;
    private readonly PipelineService _pipeline;
    private readonly FakeEvidence _evidence = new();

    public IterationServiceTests()
    {
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = _workspace.Authorize(_project.Root).Project!.ProjectId;
        _store = new FilePipelineStore(_project.DataDir);
        _plans = new FilePlanStore(_project.DataDir);
        _pipeline = new PipelineService(_workspace, _store, _clock, null, _plans);
    }

    public void Dispose() => _project.Dispose();

    private sealed class FakeEvidence : IIterationEvidence
    {
        public IterationFacts Facts { get; set; } = new(null, "Sem avaliação.", new IterationPlanFacts(null, null, false));

        public Task<IterationFacts> ReadAsync(PipelineTask task, IReadOnlyList<DeliveryPlanStep>? explicitPlan, CancellationToken ct) => Task.FromResult(Facts);
    }

    private IterationService Service(IIterationEvidence? evidence = null, PlanningService? planning = null, IIterationLessonSink? lessons = null, int max = 3) =>
        new(_workspace, _store, _pipeline, new FileIterationStore(_project.DataDir), evidence ?? _evidence, _clock, planning, max, lessons);

    private PlanningService Planning() => new(_workspace, new ProjectPlanningSignals(_workspace, new TestFilesFactory(), new SystemProcessRunner()), _plans, _clock);

    private string Create(string key = "ABC-1", string? planId = null)
    {
        _clock.UtcNow = _clock.UtcNow.AddMinutes(1);
        return _pipeline.Create(new PipelineCreateRequest(_projectId, key, [], TaskKinds.Feature, TaskRisks.High, null, planId, null, PipelineActors.Person)).View.Task.TaskId;
    }

    private PipelineTask Loaded(string taskId) => _store.Find(_projectId, taskId)!;

    private static PipelineStep Step(PipelineTask task, string id) => task.Steps.Single(step => step.Id == id);

    // Registra a saída do passo do jeito que o contrato pede e o conclui: a rotina de quem cumpre o ciclo.
    private async Task Finish(string taskId, string stepId)
    {
        var step = Step(Loaded(taskId), stepId);
        var person = step.Owner == StepOwners.Person;
        var actor = person ? PipelineActors.Person : PipelineActors.Agent;
        Dictionary<string, string> facts = stepId switch
        {
            StepIds.PlanValidation => new() { [FactKeys.Decision] = "approved" },
            StepIds.Tests or StepIds.Evals => new() { [FactKeys.Result] = "passed" },
            StepIds.Evidence => new() { [FactKeys.Gates] = "passed" },
            _ => []
        };
        await _pipeline.RegisterAsync(new PipelineRegisterRequest(_projectId, taskId, stepId, ArtifactSources.Declared, actor, Hash, $"ref-{stepId}", facts,
            stepId == StepIds.PullRequest ? Interlocked.Increment(ref _pullRequests) : null, null, stepId == StepIds.Workspace ? $"feat/{taskId}" : null, null, null, null, null), CancellationToken.None);
        _pipeline.Advance(_projectId, taskId, stepId, StepStates.Done, null, actor);
    }

    private async Task<string> Delivered(string key = "ABC-1", string? planId = null)
    {
        var id = Create(key, planId);
        foreach (var step in Loaded(id).Steps.Where(step => step.Applicability == Applicability.Required).OrderBy(step => step.Order)) await Finish(id, step.Id);
        return id;
    }

    private DecisionRequest Reject(string taskId, string? reason = null, IReadOnlyList<DivergenceRef>? evidence = null, string? reopenFrom = null,
        IReadOnlyList<string>? remove = null, IReadOnlyList<ScopeAddInput>? add = null, int? max = null, string kind = DecisionKinds.Reject, string? actor = PipelineActors.Person) =>
        new(_projectId, taskId, kind, actor, reason ?? Why, Problem, Expected, "Aplicar o desconto antes do imposto.", evidence ?? [], reopenFrom, remove ?? [], add ?? [], max);

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Leituras combinadas da avaliação: cada regra de causa precisa de um dado, e este é o dado.
    // ---------------------------------------------------------------------------------------------------------------------------------

    private static DeliveryEvaluation Evaluation(
        IReadOnlyList<RiskItem>? risks = null, string criteria = CriteriaOrigins.Informed, bool planMeasured = true, IReadOnlyList<PlanStepResult>? steps = null,
        IReadOnlyList<string>? withoutTest = null, string gates = "needs_input", string reviewId = "rev-000000000001") =>
        EvaluationBuilder.Make(risks, criteria, planMeasured, steps, withoutTest, gates, reviewId);

    private static RiskItem Risk(string kind, string reference, string description = "Detalhe.") => new(kind, reference, description);

    private void Measured(DeliveryEvaluation evaluation, int? planVersion = null, string? planStatus = null) =>
        _evidence.Facts = new IterationFacts(evaluation, null, new IterationPlanFacts(planVersion, planStatus, true));

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Três decisões distintas, e nenhuma delas é o PR
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Aprovar_a_avaliacao_registra_a_decisao_sem_fechar_a_iteracao_sem_reabrir_nada_e_diz_o_que_fica_fora_do_spock()
    {
        var id = await Delivered();
        Measured(Evaluation(gates: "passed"));
        var before = Loaded(id);

        var outcome = await Service().DecideAsync(Reject(id, "Conferi a avaliação e concordo com ela.", kind: DecisionKinds.ApproveEvaluation), CancellationToken.None);

        Assert.True(outcome.Created);
        Assert.Equal((DecisionKinds.ApproveEvaluation, DecisionStates.Applied, "passed"), (outcome.Decision.Kind, outcome.Decision.State, outcome.Decision.Gates));
        Assert.Equal("rev-000000000001", outcome.Decision.EvaluationRef);
        Assert.Equal(1, outcome.View.Iteration);
        Assert.Empty(outcome.Decision.Reopened);
        Assert.Equal(["approve_pull_request", "merge"], outcome.View.OutsideSpock);
        // A tarefa está como estava: aprovar a avaliação não toca o PR, a branch nem o estado dos passos.
        var after = Loaded(id);
        Assert.Equal(before.Steps.Select(step => step.State), after.Steps.Select(step => step.State));
        Assert.Equal((before.PullRequest, before.Branch), (after.PullRequest, after.Branch));
        Assert.DoesNotContain(after.Artifacts, item => item.Superseded);
    }

    [Fact]
    public async Task Aprovar_a_avaliacao_exige_a_avaliacao_e_recusa_gate_bloqueante()
    {
        var id = await Delivered();
        var service = Service();
        var approve = Reject(id, "Conferi a avaliação e concordo com ela.", kind: DecisionKinds.ApproveEvaluation);

        Assert.Equal(IterationErrors.NoEvaluation, (await Assert.ThrowsAsync<EngineException>(() => service.DecideAsync(approve, CancellationToken.None))).Code);

        Measured(Evaluation(gates: "blocked"));
        Assert.Equal(IterationErrors.GatesBlocked, (await Assert.ThrowsAsync<EngineException>(() => service.DecideAsync(approve, CancellationToken.None))).Code);
        Assert.Empty(service.Get(_projectId, id).Decisions);
    }

    [Fact]
    public async Task So_a_pessoa_decide_o_agente_e_o_motor_sao_recusados_e_nada_e_gravado()
    {
        var id = await Delivered();
        Measured(Evaluation());
        var service = Service();

        foreach (var actor in new[] { PipelineActors.Agent, PipelineActors.Engine })
        {
            var error = await Assert.ThrowsAsync<EngineException>(() => service.DecideAsync(Reject(id, actor: actor), CancellationToken.None));
            Assert.Equal(IterationErrors.PersonRequired, error.Code);
        }

        Assert.Empty(service.Get(_projectId, id).Decisions);
        Assert.All(Loaded(id).Steps.Where(step => step.Applicability == Applicability.Required), step => Assert.Equal(StepStates.Done, step.State));
    }

    [Theory]
    [InlineData("reason", "curto")]
    [InlineData("problem", "curto")]
    [InlineData("expected", "")]
    public async Task Pedir_alteracoes_e_rejeitar_exigem_motivo_problema_e_resultado_esperado(string field, string value)
    {
        var id = await Delivered();
        Measured(Evaluation());
        var request = Reject(id) with { };
        request = field switch { "reason" => request with { Reason = value }, "problem" => request with { Problem = value }, _ => request with { Expected = value } };

        var error = await Assert.ThrowsAsync<EngineException>(() => Service().DecideAsync(request, CancellationToken.None));

        Assert.Equal("INVALID_PARAMS", error.Code);
        Assert.Contains(field, error.Message);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Rejeitar nunca apaga a evidência anterior
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Rejeitar_preserva_os_artefatos_anteriores_marcados_como_substituidos_e_guarda_o_retrato_na_decisao()
    {
        var id = await Delivered();
        Measured(Evaluation([Risk(RiskKinds.CriterionWithoutEvidence, "AC-1")]));
        var before = Loaded(id).Artifacts;

        var outcome = await Service().DecideAsync(Reject(id), CancellationToken.None);

        var after = Loaded(id).Artifacts;
        // Todo artefato que existia continua existindo, com o mesmo hash e a mesma referência.
        foreach (var artifact in before) Assert.Contains(after, item => item.Id == artifact.Id && item.Hash == artifact.Hash && item.Ref == artifact.Ref);
        Assert.Contains(after, item => item.Superseded);
        // E a decisão guarda o que valia no momento em que a pessoa decidiu.
        Assert.Equal(before.Where(item => !item.Superseded).Select(item => item.Id).Order(), outcome.Decision.Preserved.Select(item => item.ArtifactId).Order());
        Assert.Equal(DecisionKinds.Reject, outcome.Decision.Kind);
        Assert.Equal(1, Service().Get(_projectId, id).Decisions.Count);
    }

    [Fact]
    public async Task A_decisao_guarda_o_motivo_o_problema_o_esperado_a_evidencia_e_a_orientacao_por_versao_do_historico()
    {
        var id = await Delivered();
        Measured(Evaluation());
        var service = Service();
        await service.DecideAsync(Reject(id, evidence: [new DivergenceRef(DivergenceRefKinds.File, "src/Billing/Invoice.cs", "Calcula sem desconto.")]), CancellationToken.None);
        await service.DecideAsync(Reject(id, "Segunda tentativa também não cobre o pedido."), CancellationToken.None);

        var decisions = service.Get(_projectId, id).Decisions;

        Assert.Equal([1, 2], decisions.Select(item => item.Iteration));
        Assert.Equal((Why, Problem, Expected, "Aplicar o desconto antes do imposto."), (decisions[0].Reason, decisions[0].Problem, decisions[0].Expected, decisions[0].Guidance));
        Assert.Equal("src/Billing/Invoice.cs", Assert.Single(decisions[0].Evidence).Ref);
        Assert.Equal(PipelineActors.Person, decisions[0].Actor);
        Assert.NotEqual(decisions[0].Id, decisions[1].Id);
    }

    [Fact]
    public async Task Evidencia_com_caminho_absoluto_ou_subida_de_pasta_e_recusada()
    {
        var id = await Delivered();
        Measured(Evaluation());
        var service = Service();

        foreach (var reference in new[] { "C:/Users/x/segredo.txt", "/etc/passwd", "../fora.cs", "a\\..\\..\\b" })
        {
            var error = await Record.ExceptionAsync(() => service.DecideAsync(Reject(id, evidence: [new DivergenceRef(DivergenceRefKinds.File, reference, "")]), CancellationToken.None));
            Assert.True(error is EngineException, $"{reference}: {error?.GetType().Name ?? "aceitou"}");
        }

        Assert.Empty(service.Get(_projectId, id).Decisions);
    }

    [Fact]
    public async Task O_arquivo_da_decisao_nao_leva_o_caminho_do_projeto_nem_o_texto_do_ticket()
    {
        var id = await Delivered();
        Measured(Evaluation([Risk(RiskKinds.OpenBlockingFinding, "F-1", "Segredo do ticket: token-do-cliente-123")]));

        await Service().DecideAsync(Reject(id), CancellationToken.None);

        var file = Directory.EnumerateFiles(_project.DataDir, "iter-*.json", SearchOption.AllDirectories).Single();
        var text = File.ReadAllText(file);
        Assert.DoesNotContain(_project.Root, text);
        Assert.DoesNotContain(_project.Root.Replace("\\", "\\\\"), text);
        Assert.Contains("F-1", text);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // A causa sai de uma regra escrita, com o dado que a sustenta
    // ---------------------------------------------------------------------------------------------------------------------------------

    private async Task<CriticalAnalysis> Analyze(string taskId, IReadOnlyList<DivergenceRef>? reported = null) =>
        await Service().AnalyzeAsync(_projectId, taskId, reported ?? [], null, CancellationToken.None);

    private static Divergence Only(CriticalAnalysis analysis) => Assert.Single(analysis.Divergences);

    [Fact]
    public async Task Causa_de_contexto_criterio_sem_evidencia_com_criterios_inferidos_do_texto()
    {
        var id = await Delivered();
        Measured(Evaluation([Risk(RiskKinds.CriterionWithoutEvidence, "AC-1")], criteria: CriteriaOrigins.Inferred));

        var analysis = await Analyze(id);

        var divergence = Only(analysis);
        Assert.Equal((CauseKinds.Context, "R-CTX-02", StepIds.Context), (divergence.Cause, divergence.RuleId, divergence.StartStep));
        Assert.Contains(divergence.Evidence, item => item.Kind == "indicator" && item.Ref == IndicatorIds.Coverage);
        Assert.Equal(CauseKinds.Context, analysis.PrimaryCause);
        Assert.Equal("cause", analysis.StartBasis);
    }

    [Fact]
    public async Task Causa_de_contexto_quando_a_tarefa_nao_tem_pacote_de_contexto()
    {
        var id = Create();
        Measured(Evaluation([Risk(RiskKinds.CriterionWithoutEvidence, "AC-1")]));

        var divergence = Only(await Analyze(id));

        Assert.Equal(("R-CTX-01", CauseKinds.Context), (divergence.RuleId, divergence.Cause));
        Assert.Contains(divergence.Evidence, item => item.Kind == "artifact" && item.Ref == ArtifactKinds.ContextPackage);
    }

    [Fact]
    public async Task Causa_de_planejamento_plano_que_nao_da_para_conferir_ou_escopo_sem_plano_aprovado()
    {
        var id = await Delivered();
        Measured(Evaluation([Risk(RiskKinds.CriterionWithoutEvidence, "AC-1")], planMeasured: false));
        var unmeasured = Only(await Analyze(id));

        Measured(Evaluation([Risk(RiskKinds.ExtraScope, "src/Fora.cs")]), planVersion: 1, planStatus: "proposed");
        // Sem aprovação de plano registrada na tarefa e com o plano só proposto: o escopo não foi previsto por plano aprovado.
        var task = Loaded(id);
        var approved = PipelineGuard.LatestOf(task, ArtifactKinds.PlanApproval) is not null;
        var extra = Only(await Analyze(id));

        Assert.Equal(("R-PLAN-01", CauseKinds.Planning, StepIds.TechPlan), (unmeasured.RuleId, unmeasured.Cause, unmeasured.StartStep));
        Assert.True(approved, "O passo de validação do plano registra a aprovação: a regra do escopo cai na execução.");
        Assert.Equal(("R-EXE-03", CauseKinds.Execution, StepIds.Implementation), (extra.RuleId, extra.Cause, extra.StartStep));
    }

    [Fact]
    public async Task Causa_de_planejamento_escopo_extra_quando_o_mapa_de_impacto_nao_foi_registrado()
    {
        var id = Create();
        Measured(Evaluation([Risk(RiskKinds.ExtraScope, "src/Fora.cs")]));

        var divergence = Only(await Analyze(id));

        Assert.Equal(("R-PLAN-02", CauseKinds.Planning, StepIds.TechPlan), (divergence.RuleId, divergence.Cause, divergence.StartStep));
        Assert.Contains(divergence.Evidence, item => item.Ref == ArtifactKinds.ImpactMap);
    }

    [Fact]
    public async Task Causa_de_execucao_criterio_sem_evidencia_passo_do_plano_intocado_achado_aberto_e_teste_faltando()
    {
        var id = await Delivered();
        Measured(Evaluation([Risk(RiskKinds.CriterionWithoutEvidence, "AC-1"), Risk(RiskKinds.OpenBlockingFinding, "F-9")],
            steps: [new PlanStepResult("S1", "Aplicar o desconto", PlanStepStates.Untouched, ["src/Frete.cs"])], withoutTest: ["src/Frete.cs"]));

        var analysis = await Analyze(id);

        Assert.Equal(["R-EXE-01", "R-EXE-02", "R-EXE-06", "R-EXE-04"], analysis.Divergences.Select(item => item.RuleId).OrderBy(rule => Array.IndexOf(["R-EXE-01", "R-EXE-02", "R-EXE-06", "R-EXE-04"], rule)));
        Assert.All(analysis.Divergences, item =>
        {
            Assert.Equal((CauseKinds.Execution, StepIds.Implementation), (item.Cause, item.StartStep));
            Assert.NotEmpty(item.Evidence);
        });
        Assert.Equal(CauseKinds.Execution, analysis.PrimaryCause);
    }

    [Fact]
    public async Task Causa_de_validacao_testes_nao_observados_juiz_que_nao_rodou_e_revisao_vencida()
    {
        var id = await Delivered();
        Measured(Evaluation([Risk(RiskKinds.TestsNotObserved, "tests"), Risk(RiskKinds.JudgeNotRun, "judge-x"), Risk(RiskKinds.ReviewNotFresh, "rev-000000000001")]));

        var analysis = await Analyze(id);

        Assert.Equal(["R-VAL-01", "R-VAL-02", "R-VAL-03"], analysis.Divergences.Select(item => item.RuleId).Order());
        Assert.All(analysis.Divergences, item => Assert.Equal(CauseKinds.Validation, item.Cause));
        Assert.Equal([StepIds.Tests, StepIds.CodeReview, StepIds.Judges], analysis.StartSteps);
    }

    [Fact]
    public async Task Sem_dado_para_decidir_a_causa_e_indeterminada_e_nao_ha_passo_de_inicio_adivinhado()
    {
        var id = await Delivered();
        Measured(Evaluation());

        var analysis = await Analyze(id, [new DivergenceRef(DivergenceRefKinds.Criterion, "AC-7", "Não vi o e-mail sendo enviado.")]);

        var divergence = Only(analysis);
        Assert.Equal((CauseKinds.Undetermined, "R-UND-01", DivergenceKinds.Reported), (divergence.Cause, divergence.RuleId, divergence.Kind));
        Assert.Null(divergence.StartStep);
        Assert.Equal(CauseKinds.Undetermined, analysis.PrimaryCause);
        Assert.Empty(analysis.StartSteps);
        Assert.Equal("none", analysis.StartBasis);
        Assert.Empty(analysis.Reopen);
    }

    [Fact]
    public async Task O_que_a_pessoa_aponta_e_um_indicador_ja_mediu_soma_a_evidencia_sem_duplicar_a_divergencia()
    {
        var id = await Delivered();
        Measured(Evaluation([Risk(RiskKinds.OpenBlockingFinding, "F-9")]));

        var divergence = Only(await Analyze(id, [new DivergenceRef(DivergenceRefKinds.Finding, "F-9", "Este achado me preocupa.")]));

        Assert.Equal(CauseKinds.Execution, divergence.Cause);
        Assert.Contains(divergence.Evidence, item => item.Kind == "person");
    }

    [Fact]
    public async Task Sem_avaliacao_a_analise_diz_isso_e_nao_inventa_divergencia()
    {
        var id = await Delivered();

        var analysis = await Analyze(id);

        Assert.Empty(analysis.Divergences);
        Assert.Equal("unknown", analysis.Gates);
        Assert.NotEmpty(analysis.Limitations);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Reabre só o que a divergência afeta
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Causa_de_validacao_reabre_os_testes_e_o_que_depende_deles_e_nao_a_implementacao()
    {
        var id = await Delivered();
        Measured(Evaluation([Risk(RiskKinds.TestsNotObserved, "tests")]));

        var outcome = await Service().DecideAsync(Reject(id, kind: DecisionKinds.RequestChanges), CancellationToken.None);

        var task = Loaded(id);
        var reopened = outcome.Decision.Reopened.Where(item => item.Result == ReopenResults.Reopened).Select(item => item.StepId).ToList();
        Assert.Contains(StepIds.Tests, reopened);
        Assert.Equal(StepStates.Pending, Step(task, StepIds.Tests).State);
        Assert.Equal(StepStates.Done, Step(task, StepIds.Implementation).State);
        Assert.Equal(StepStates.Done, Step(task, StepIds.TechPlan).State);
        Assert.Equal(StepStates.Done, Step(task, StepIds.Workspace).State);
        // Tudo o que foi reaberto está depois dos testes na ordem do ciclo.
        var testsOrder = Step(task, StepIds.Tests).Order;
        Assert.All(task.Steps.Where(step => step.State == StepStates.Pending && step.Applicability == Applicability.Required), step => Assert.True(step.Order >= testsOrder, step.Id));
        Assert.Equal(StepStates.Pending, Step(task, StepIds.PullRequest).State);
    }

    [Fact]
    public async Task Causa_de_planejamento_reabre_do_plano_tecnico_em_diante()
    {
        var id = Create();
        foreach (var step in Loaded(id).Steps.Where(step => step.Applicability == Applicability.Required).OrderBy(step => step.Order)) await Finish(id, step.Id);
        Measured(Evaluation([Risk(RiskKinds.CriterionWithoutEvidence, "AC-1")], planMeasured: false));

        var outcome = await Service().DecideAsync(Reject(id), CancellationToken.None);

        Assert.Equal(CauseKinds.Planning, outcome.Decision.Analysis!.PrimaryCause);
        var task = Loaded(id);
        Assert.Equal(StepStates.Pending, Step(task, StepIds.TechPlan).State);
        Assert.Equal(StepStates.Pending, Step(task, StepIds.Implementation).State);
        Assert.Equal(StepStates.Done, Step(task, StepIds.Context).State);
        Assert.Equal(StepStates.Done, Step(task, StepIds.Risk).State);
    }

    [Fact]
    public async Task Rejeitar_sem_causa_determinada_refaz_a_implementacao_e_diz_que_a_base_e_o_padrao()
    {
        var id = await Delivered();
        Measured(Evaluation());

        var outcome = await Service().DecideAsync(Reject(id), CancellationToken.None);

        Assert.Equal(["implementation"], outcome.Decision.Analysis!.StartSteps);
        Assert.Equal("default", outcome.Decision.Analysis.StartBasis);
        Assert.Equal(StepStates.Pending, Step(Loaded(id), StepIds.Implementation).State);
        Assert.Equal(StepStates.Done, Step(Loaded(id), StepIds.TechPlan).State);
    }

    [Fact]
    public async Task A_pessoa_escolhe_de_onde_recomecar_e_um_passo_dispensado_ou_inexistente_e_recusado()
    {
        var id = await Delivered();
        Measured(Evaluation());
        var service = Service();

        var invalid = await Assert.ThrowsAsync<EngineException>(() => service.DecideAsync(Reject(id, reopenFrom: "nao_existe"), CancellationToken.None));
        var outcome = await service.DecideAsync(Reject(id, reopenFrom: StepIds.Knowledge), CancellationToken.None);

        Assert.Equal(IterationErrors.StepInvalid, invalid.Code);
        Assert.Contains(StepIds.Knowledge, outcome.Decision.Analysis!.StartSteps);
        Assert.Equal(StepStates.Pending, Step(Loaded(id), StepIds.Knowledge).State);
        Assert.Equal(StepStates.Done, Step(Loaded(id), StepIds.Intake).State);
    }

    [Fact]
    public async Task Pedir_alteracoes_tambem_fecha_a_iteracao_e_reabre_pelo_mesmo_caminho_de_reabertura_do_ciclo()
    {
        var id = await Delivered();
        Measured(Evaluation([Risk(RiskKinds.OpenBlockingFinding, "F-1")]));

        var outcome = await Service().DecideAsync(Reject(id, kind: DecisionKinds.RequestChanges), CancellationToken.None);

        Assert.Equal(2, outcome.View.Iteration);
        Assert.Contains(Loaded(id).History, item => item.Kind == "step" && item.StepId == StepIds.Implementation && item.To == StepStates.Pending && item.Reason.Contains("Iteração 1"));
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Limite de iterações
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task O_limite_conservador_de_iteracoes_barra_a_proxima_rejeicao_e_so_sobe_de_proposito_e_por_escrito()
    {
        var id = await Delivered();
        Measured(Evaluation());
        var service = Service();
        await service.DecideAsync(Reject(id, "Primeira rejeição do código entregue."), CancellationToken.None);
        await service.DecideAsync(Reject(id, "Segunda rejeição do código entregue."), CancellationToken.None);
        var view = service.Get(_projectId, id);

        var refused = await Assert.ThrowsAsync<EngineException>(() => service.DecideAsync(Reject(id, "Terceira rejeição do código entregue."), CancellationToken.None));

        Assert.Equal(IterationLimits.DefaultMaxIterations, view.MaxIterations);
        Assert.Equal((3, true), (view.Iteration, view.Exhausted));
        Assert.Equal(IterationErrors.LimitReached, refused.Code);
        Assert.Equal(2, service.Get(_projectId, id).Decisions.Count);

        var raised = await service.DecideAsync(Reject(id, "Terceira rejeição, agora com o limite subido.", max: 5), CancellationToken.None);

        Assert.Equal(5, raised.View.MaxIterations);
        Assert.Equal(3, raised.Decision.Iteration);
        Assert.Equal(3, service.Get(_projectId, id).Decisions.Count);
    }

    [Fact]
    public async Task O_limite_e_configuravel_e_o_historico_continua_inteiro_ao_atingi_lo()
    {
        var id = await Delivered();
        Measured(Evaluation());
        var service = Service(max: 2);

        await service.DecideAsync(Reject(id, "Primeira rejeição do código entregue."), CancellationToken.None);
        var refused = await Assert.ThrowsAsync<EngineException>(() => service.DecideAsync(Reject(id, "Segunda rejeição do código entregue."), CancellationToken.None));

        Assert.Equal(IterationErrors.LimitReached, refused.Code);
        Assert.Single(service.Get(_projectId, id).Decisions);
        Assert.Equal("INVALID_PARAMS", (await Assert.ThrowsAsync<EngineException>(() => service.DecideAsync(Reject(id, "Subir além do teto duro do motor.", max: 99), CancellationToken.None))).Code);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Idempotência e reabrir o app
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Repetir_o_mesmo_pedido_devolve_a_mesma_decisao_sem_reabrir_nem_contar_outra_iteracao()
    {
        var id = await Delivered();
        Measured(Evaluation([Risk(RiskKinds.OpenBlockingFinding, "F-1")]));
        var service = Service();
        var first = await service.DecideAsync(Reject(id), CancellationToken.None);
        var transitions = Loaded(id).History.Count;

        var again = await service.DecideAsync(Reject(id), CancellationToken.None);

        Assert.True(first.Created);
        Assert.False(again.Created);
        Assert.Equal(first.Decision.Id, again.Decision.Id);
        Assert.Equal(2, again.View.Iteration);
        Assert.Single(service.Get(_projectId, id).Decisions);
        Assert.Equal(transitions, Loaded(id).History.Count);
    }

    [Fact]
    public async Task A_mesma_decisao_depois_que_o_ciclo_andou_e_uma_decisao_nova()
    {
        var id = await Delivered();
        Measured(Evaluation());
        var service = Service();
        var first = await service.DecideAsync(Reject(id), CancellationToken.None);
        _clock.UtcNow = _clock.UtcNow.AddMinutes(10);
        await Finish(id, StepIds.Implementation);

        var second = await service.DecideAsync(Reject(id), CancellationToken.None);

        Assert.True(second.Created);
        Assert.NotEqual(first.Decision.Id, second.Decision.Id);
        Assert.Equal(2, service.Get(_projectId, id).Decisions.Count);
    }

    [Fact]
    public async Task Reabrir_o_app_mantem_a_decisao_o_historico_e_o_estado_dos_passos()
    {
        var id = await Delivered();
        Measured(Evaluation([Risk(RiskKinds.TestsNotObserved, "tests")]));
        var first = await Service().DecideAsync(Reject(id), CancellationToken.None);

        var reopened = new IterationService(new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir)), new FilePipelineStore(_project.DataDir),
            new PipelineService(_workspace, new FilePipelineStore(_project.DataDir), _clock), new FileIterationStore(_project.DataDir), _evidence, _clock);
        var view = reopened.Get(_projectId, id);

        var stored = Assert.Single(view.Decisions);
        Assert.Equal((first.Decision.Id, first.Decision.Key, first.Decision.State, first.Decision.Reason), (stored.Id, stored.Key, stored.State, stored.Reason));
        Assert.Equal(first.Decision.Preserved.Select(item => item.ArtifactId), stored.Preserved.Select(item => item.ArtifactId));
        Assert.Equal((2, 3), (view.Iteration, view.MaxIterations));
        Assert.Equal(StepStates.Pending, Step(new FilePipelineStore(_project.DataDir).Find(_projectId, id)!, StepIds.Tests).State);
    }

    [Fact]
    public async Task Decisao_gravada_e_nao_aplicada_pelo_app_fechado_no_meio_e_retomada_na_repeticao()
    {
        var id = await Delivered();
        Measured(Evaluation([Risk(RiskKinds.TestsNotObserved, "tests")]));
        var service = Service();
        var done = await service.DecideAsync(Reject(id), CancellationToken.None);
        // Como se o app tivesse fechado depois de gravar a decisão e antes de reabrir: o registro volta ao estado "gravada".
        var documents = new FileIterationStore(_project.DataDir);
        var doc = documents.Find(_projectId, id)!;
        documents.Save(doc with { Decisions = [done.Decision with { State = DecisionStates.Recorded, Reopened = [] }] });

        var resumed = await Service().DecideAsync(Reject(id), CancellationToken.None);

        Assert.False(resumed.Created);
        Assert.Equal(DecisionStates.Applied, resumed.Decision.State);
        Assert.NotEmpty(resumed.Decision.Reopened);
        Assert.Single(Service().Get(_projectId, id).Decisions);
    }

    [Fact]
    public async Task Gravacao_concorrente_de_duas_decisoes_iguais_deixa_uma_so()
    {
        var id = await Delivered();
        Measured(Evaluation());

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Service().DecideAsync(Reject(id), CancellationToken.None)));

        Assert.Single(Service().Get(_projectId, id).Decisions);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Mudança de escopo: versão nova do plano só quando o escopo muda
    // ---------------------------------------------------------------------------------------------------------------------------------

    private async Task<(string TaskId, string PlanId, PlanningService Planning)> PlannedTask()
    {
        _project.Write("src/Billing/Invoice.cs", "class Invoice {}\n");
        var planning = Planning();
        const string text = "Descrição suficiente para o planejamento.\n\nCritérios de aceite:\n- a nota sai certa\n- o total confere\nMexe em src/Billing/Invoice.cs.";
        var items = new[] { "ABC-1", "ABC-2" }.Select(key => new PlanItemInput(key, $"Tarefa {key}", "Task", "Medium", "To Do", Mariliz.Application.Planning.StatusCategories.Todo, text, [], [], null, [], [], ["a nota sai certa"])).ToList();
        var plan = (await planning.AnalyzeAsync(_projectId, new PlanInput(items, new PlanOptions(2, [])), null, null, CancellationToken.None)).Plan;
        var taskId = await Delivered("ABC-1", plan.PlanId);
        return (taskId, plan.PlanId, planning);
    }

    [Fact]
    public async Task Sem_mudanca_de_escopo_nao_nasce_versao_nova_do_plano()
    {
        var (taskId, planId, planning) = await PlannedTask();
        Measured(Evaluation());

        await Service(planning: planning).DecideAsync(Reject(taskId), CancellationToken.None);

        Assert.Single(planning.Versions(_projectId, planId));
        Assert.Equal(1, Loaded(taskId).Plan!.Version);
    }

    [Fact]
    public async Task Mudar_o_escopo_gera_exatamente_uma_versao_nova_do_plano_e_a_tarefa_passa_a_apontar_para_ela()
    {
        var (taskId, planId, planning) = await PlannedTask();
        Measured(Evaluation());
        var request = Reject(taskId, remove: ["ABC-2"], add: [new ScopeAddInput("ABC-3", "Tarefa que entrou depois da rejeição")]);

        var outcome = await Service(planning: planning).DecideAsync(request, CancellationToken.None);
        var again = await Service(planning: planning).DecideAsync(request, CancellationToken.None);

        Assert.Equal(2, planning.Versions(_projectId, planId).Count);
        Assert.Equal((planId, 1, 2), (outcome.Decision.Scope!.PlanId, outcome.Decision.Scope.FromVersion, outcome.Decision.Scope.NewVersion));
        Assert.Equal(2, Loaded(taskId).Plan!.Version);
        Assert.Equal(outcome.Decision.Id, again.Decision.Id);
        Assert.Equal(2, planning.Versions(_projectId, planId).Count);
    }

    [Fact]
    public async Task Mudar_o_escopo_de_tarefa_sem_plano_e_recusado_e_a_propria_chave_nao_sai()
    {
        var plain = await Delivered("ABC-5");
        Measured(Evaluation());
        var noPlan = await Assert.ThrowsAsync<EngineException>(() => Service(planning: Planning()).DecideAsync(Reject(plain, add: [new ScopeAddInput("ABC-9", "Entrou depois")]), CancellationToken.None));
        var (taskId, _, planning) = await PlannedTask();

        var own = await Assert.ThrowsAsync<EngineException>(() => Service(planning: planning).DecideAsync(Reject(taskId, remove: ["ABC-1"]), CancellationToken.None));

        Assert.Equal(IterationErrors.NoPlan, noPlan.Code);
        Assert.Equal("INVALID_PARAMS", own.Code);
    }

    [Fact]
    public async Task Aprovar_ou_pedir_so_a_avaliacao_nao_aceita_escopo_nem_limite()
    {
        var id = await Delivered();
        Measured(Evaluation(gates: "passed"));
        var approve = Reject(id, "Conferi a avaliação e concordo com ela.", kind: DecisionKinds.ApproveEvaluation, max: 5);

        var error = await Assert.ThrowsAsync<EngineException>(() => Service().DecideAsync(approve, CancellationToken.None));

        Assert.Equal("INVALID_PARAMS", error.Code);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // A lição que a rejeição gera
    // ---------------------------------------------------------------------------------------------------------------------------------

    private sealed class RecordingSink : IIterationLessonSink
    {
        public List<DecisionRecord> Seen { get; } = [];

        public void OnDecisionClosed(string projectId, string taskId, DecisionRecord decision) => Seen.Add(decision);
    }

    [Fact]
    public async Task Rejeitar_oferece_a_decisao_ao_aprendizado_mas_aprovar_a_avaliacao_nao()
    {
        var id = await Delivered();
        Measured(Evaluation(gates: "passed"));
        var sink = new RecordingSink();
        var service = Service(lessons: sink);

        await service.DecideAsync(Reject(id, "Conferi a avaliação e concordo com ela.", kind: DecisionKinds.ApproveEvaluation), CancellationToken.None);
        Assert.Empty(sink.Seen);
        await service.DecideAsync(Reject(id), CancellationToken.None);

        Assert.Equal(DecisionKinds.Reject, Assert.Single(sink.Seen).Kind);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Com git, revisão e avaliação de entrega de verdade
    // ---------------------------------------------------------------------------------------------------------------------------------

    private ReviewRecord SaveReview(FileReviewStore reviews, string id, string key)
    {
        var at = _clock.UtcNow;
        var origin = new ReviewOrigin("jira", "int-1", key, "Titulo", "Task", $"https://tracker.example/{key}", null);
        var record = new ReviewRecord(ReviewContract.Version, id, _projectId, ReviewModes.Branch, "feat/abc-1-frete", "main", "feat/abc-1-frete", "0123456789abcdef0123456789abcdef01234567", at, at.AddSeconds(5),
            ReviewVerdicts.Approved, "Resumo.", new ReviewCounts(1, 1, 0, 0, 0, 0, new Dictionary<string, int>()), [], [], [], [], [], [], [], Origin: origin);
        reviews.Save(record);
        return record;
    }

    [Fact]
    public async Task Com_git_e_a_avaliacao_de_entrega_de_verdade_rejeitar_le_a_revisao_da_tarefa_analisa_e_reabre_so_o_que_a_causa_pede()
    {
        _project.Write("src/app.txt", "base\n");
        _project.Git("init", "-b", "main");
        _project.Git("add", "-A");
        _project.GitAt("2026-01-01T00:00:00Z", "commit", "-m", "base");
        var reviews = new FileReviewStore(_project.DataDir);
        var delivery = new DeliveryEvaluationService(_workspace, new GitChangeReader(new SystemProcessRunner(), new LocalProjectFilesFactory()), reviews,
            new ReviewDecisionService(_workspace, reviews, _clock, new MemoryAudit()), new LocalProjectFilesFactory());
        var reader = new PipelineEvidenceReader(new FileContextDeliveryStore(_project.DataDir), reviews, delivery,
            new TaskEnvironmentService(_workspace, new SystemProcessRunner(), new LocalProjectFilesFactory(), new LocalFileSystem(), _project.DataDir, _clock), _plans);
        var pipeline = new PipelineService(_workspace, _store, _clock, reader, _plans);
        var id = pipeline.Create(new PipelineCreateRequest(_projectId, "ABC-1", [], TaskKinds.Feature, TaskRisks.High, null, null, null, PipelineActors.Person)).View.Task.TaskId;
        var review = SaveReview(reviews, "rev-000000000001", "ABC-1");
        await pipeline.RegisterAsync(new PipelineRegisterRequest(_projectId, id, StepIds.CodeReview, ArtifactSources.Review, PipelineActors.Agent, null, null, new Dictionary<string, string>(), null, null, null, null, null, null, null), CancellationToken.None);
        var service = new IterationService(_workspace, _store, pipeline, new FileIterationStore(_project.DataDir), new IterationEvidenceReader(delivery, _plans), _clock);

        var analysis = await service.AnalyzeAsync(_projectId, id, [], null, CancellationToken.None);
        var outcome = await service.DecideAsync(Reject(id), CancellationToken.None);

        Assert.Equal(review.Id, analysis.EvaluationRef);
        Assert.False(string.IsNullOrEmpty(analysis.EvaluationInputsHash));
        Assert.Contains(analysis.Gates, new[] { "passed", "blocked", "needs_input" });
        Assert.Equal(analysis.EvaluationInputsHash, outcome.Decision.EvaluationInputsHash);
        // O artefato de revisão da tarefa continua registrado depois da rejeição.
        Assert.Contains(_store.Find(_projectId, id)!.Artifacts, item => item.Kind == ArtifactKinds.ReviewReport && item.Ref == review.Id);
        Assert.Equal(outcome.Decision.Preserved.Single(item => item.Kind == ArtifactKinds.ReviewReport).Ref, review.Id);
        // A avaliação veio de verdade: cada divergência tem regra e dado que a sustenta. Os passos ainda não tinham começado, então nada estava feito para reabrir.
        Assert.NotEmpty(outcome.Decision.Analysis!.Divergences);
        Assert.All(outcome.Decision.Analysis.Divergences, item => { Assert.StartsWith("R-", item.RuleId); Assert.NotEmpty(item.Evidence); });
        Assert.Contains(StepIds.Implementation, outcome.Decision.Analysis.StartSteps);
        Assert.All(outcome.Decision.Reopened, item => Assert.Equal(ReopenResults.AlreadyPending, item.Result));
    }
}
