using Mariliz.Application.Boot;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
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

namespace Mariliz.Application.Tests;

// A tarefa do ciclo: transições válidas e inválidas, aplicabilidade por tipo e risco, idempotência, duplicados, reabertura do app, concorrência
// e os adaptadores de leitura. Arquivos e git reais; nada de modelo nem de rede.
public sealed class PipelineServiceTests : IDisposable
{
    private static readonly string Hash = new('a', 64);
    private static readonly string OtherHash = new('b', 64);

    private readonly TempProject _project = new();
    private readonly string _projectId;
    private readonly FakeClock _clock = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly FilePipelineStore _store;
    private readonly PipelineService _service;
    private readonly FileContextDeliveryStore _deliveries;
    private readonly FileReviewStore _reviews;
    private readonly FilePlanStore _plans;
    private readonly TaskEnvironmentService _environments;
    private readonly PipelineEvidenceReader _reader;

    public PipelineServiceTests()
    {
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = _workspace.Authorize(_project.Root).Project!.ProjectId;
        _store = new FilePipelineStore(_project.DataDir);
        _deliveries = new FileContextDeliveryStore(_project.DataDir);
        _reviews = new FileReviewStore(_project.DataDir);
        _plans = new FilePlanStore(_project.DataDir);
        _environments = new TaskEnvironmentService(_workspace, new SystemProcessRunner(), new LocalProjectFilesFactory(), new LocalFileSystem(), _project.DataDir, _clock);
        var delivery = new DeliveryEvaluationService(_workspace, new GitChangeReader(new SystemProcessRunner(), new LocalProjectFilesFactory()), _reviews,
            new ReviewDecisionService(_workspace, _reviews, _clock, new MemoryAudit()), new LocalProjectFilesFactory());
        _reader = new PipelineEvidenceReader(_deliveries, _reviews, delivery, _environments, _plans);
        _service = Service(_store);
    }

    public void Dispose() => _project.Dispose();

    private PipelineService Service(IPipelineStore store, IPipelineEvidence? evidence = null) => new(_workspace, store, _clock, evidence ?? _reader, _plans);

    private PipelineTaskView Create(string key = "ABC-1", string? kind = TaskKinds.Feature, string? risk = TaskRisks.High, string? request = null) =>
        _service.Create(new PipelineCreateRequest(_projectId, key, [], kind, risk, request, null, null, PipelineActors.Person)).View;

    private static PipelineStep Step(PipelineTaskView view, string id) => view.Task.Steps.Single(step => step.Id == id);

    private PipelineTaskView Get(string taskId) => _service.Get(_projectId, taskId, null);

    private static PipelineRegisterRequest Reg(string projectId, string taskId, string stepId, string actor = PipelineActors.Agent, string? hash = null, string? @ref = "ref-1",
        Dictionary<string, string>? facts = null, int? prNumber = null, string? branch = null, string? kind = null, string? risk = null) =>
        new(projectId, taskId, stepId, ArtifactSources.Declared, actor, hash ?? Hash, @ref, facts ?? [], prNumber, null, branch, null, null, kind, risk);

    private Task<PipelineOutcome> Register(string taskId, string stepId, string actor = PipelineActors.Agent, string? hash = null, string? @ref = "ref-1",
        Dictionary<string, string>? facts = null, int? prNumber = null, string? branch = null, string? kind = null, string? risk = null) =>
        _service.RegisterAsync(Reg(_projectId, taskId, stepId, actor, hash, @ref, facts, prNumber, branch, kind, risk), CancellationToken.None);

    private PipelineTaskView Advance(string taskId, string stepId, string to, string actor = PipelineActors.Agent, string? reason = null) =>
        _service.Advance(_projectId, taskId, stepId, to, reason, actor);

    // Registra a saída do passo do jeito que o contrato pede e o conclui: a rotina de quem cumpre o ciclo.
    private async Task<PipelineTaskView> Finish(string taskId, string stepId, string? branch = null, int prNumber = 7)
    {
        var step = Step(Get(taskId), stepId);
        var person = step.Owner == StepOwners.Person;
        Dictionary<string, string> facts = stepId switch
        {
            StepIds.PlanValidation => new() { [FactKeys.Decision] = "approved" },
            StepIds.Tests or StepIds.Evals => new() { [FactKeys.Result] = "passed" },
            StepIds.Evidence => new() { [FactKeys.Gates] = "passed" },
            _ => []
        };
        await Register(taskId, stepId, person ? PipelineActors.Person : PipelineActors.Agent, facts: facts, prNumber: stepId == StepIds.PullRequest ? prNumber : null,
            branch: stepId == StepIds.Workspace ? branch ?? "feat/abc-1-frete" : null);
        return Advance(taskId, stepId, StepStates.Done, person ? PipelineActors.Person : PipelineActors.Agent);
    }

    private async Task FinishAll(string taskId, string? branch = null, int prNumber = 7)
    {
        foreach (var step in Get(taskId).Task.Steps.Where(step => step.Applicability == Applicability.Required).OrderBy(step => step.Order))
            await Finish(taskId, step.Id, branch, prNumber);
    }

    private static async Task<EngineException> Refused(Func<Task> action) => await Assert.ThrowsAsync<EngineException>(action);

    private static EngineException Refused(Action action) => Assert.Throws<EngineException>(action);

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Criar e idempotência
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Criar_de_novo_para_o_mesmo_projeto_e_chave_devolve_a_mesma_tarefa()
    {
        var first = _service.Create(new PipelineCreateRequest(_projectId, "ABC-1", [], TaskKinds.Feature, TaskRisks.High, null, null, null, PipelineActors.Person));
        var again = _service.Create(new PipelineCreateRequest(_projectId, "abc-1", [], TaskKinds.Bugfix, TaskRisks.Low, null, null, null, PipelineActors.Agent));

        Assert.True(first.Created);
        Assert.False(again.Created);
        Assert.Equal(first.View.Task.TaskId, again.View.Task.TaskId);
        Assert.Equal(TaskKinds.Feature, again.View.Task.Classification.Kind);
        Assert.Single(_service.List(_projectId, null));
        Assert.StartsWith("tsk-", first.View.Task.TaskId);
    }

    [Fact]
    public void Chave_diferente_e_outra_tarefa_e_o_mesmo_taskId_nunca_muda()
    {
        var one = Create("ABC-1");
        var two = Create("ABC-2");

        Assert.NotEqual(one.Task.TaskId, two.Task.TaskId);
        Assert.Equal(one.Task.TaskId, _service.Get(_projectId, null, "ABC-1").Task.TaskId);
    }

    [Fact]
    public void Sem_tipo_e_risco_a_classificacao_sai_do_texto_do_pedido_pela_leitura_do_boot_e_o_texto_nao_e_guardado()
    {
        const string pedido = "Investigar por que o login falha, sem alterar nada. Segredo: não gravar isto.";
        var view = _service.Create(new PipelineCreateRequest(_projectId, "ABC-9", [], null, null, pedido, null, null, PipelineActors.Person)).View;

        Assert.Equal(new PipelineClassification(TaskKinds.Investigation, TaskRisks.Medium, "derived"), view.Task.Classification);
        Assert.DoesNotContain("Segredo", System.Text.Json.JsonSerializer.Serialize(view.Task));
        Assert.Equal(new PipelineClassification(TaskKinds.Other, TaskRisks.Medium, "default"), Create("ABC-10", null, null).Task.Classification);
    }

    [Fact]
    public void Tipo_ou_risco_fora_do_vocabulario_e_recusado()
    {
        Assert.Equal("INVALID_PARAMS", Refused(() => Create("ABC-1", "magia", TaskRisks.Low)).Code);
        Assert.Equal("INVALID_PARAMS", Refused(() => Create("ABC-1", TaskKinds.Bugfix, "altissimo")).Code);
        Assert.Equal("INVALID_PARAMS", Refused(() => Create("../x")).Code);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Aplicabilidade
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Investigacao_dispensa_testes_e_pr_sempre_com_motivo_e_sem_silencio()
    {
        var view = Create("ABC-1", TaskKinds.Investigation, TaskRisks.Low);

        foreach (var id in new[] { StepIds.Tests, StepIds.PullRequest, StepIds.Implementation, StepIds.Workspace, StepIds.CodeReview })
        {
            var step = Step(view, id);
            Assert.Equal(Applicability.Dismissed, step.Applicability);
            Assert.Equal(StepStates.Skipped, step.State);
            Assert.Equal(StateBasis.Policy, step.StateBasis);
            Assert.False(string.IsNullOrWhiteSpace(step.StateReason));
        }
        Assert.All(view.Task.Steps.Where(step => step.State == StepStates.Skipped), step => Assert.False(string.IsNullOrWhiteSpace(step.StateReason)));
        Assert.Contains(view.Task.History, item => item.StepId == StepIds.Tests && item.To == StepStates.Skipped);
        Assert.Equal([StepIds.Intake, StepIds.Context, StepIds.Knowledge], view.Task.Steps.Where(step => step.Applicability == Applicability.Required).Select(step => step.Id));
    }

    [Theory]
    [InlineData(TaskKinds.Feature, TaskRisks.High, Applicability.Required, Applicability.Required, Applicability.Required)]
    [InlineData(TaskKinds.Feature, TaskRisks.Medium, Applicability.Optional, Applicability.Optional, Applicability.Optional)]
    [InlineData(TaskKinds.Bugfix, TaskRisks.Low, Applicability.Dismissed, Applicability.Dismissed, Applicability.Dismissed)]
    [InlineData(TaskKinds.Security, TaskRisks.Low, Applicability.Required, Applicability.Required, Applicability.Required)]
    public void Validacao_do_plano_juizes_e_evals_seguem_o_tipo_e_o_risco(string kind, string risk, string plan, string judges, string evals)
    {
        var view = Create("ABC-1", kind, risk);

        Assert.Equal(plan, Step(view, StepIds.PlanValidation).Applicability);
        Assert.Equal(judges, Step(view, StepIds.Judges).Applicability);
        Assert.Equal(evals, Step(view, StepIds.Evals).Applicability);
        // Revisão, testes e consolidação valem para toda mudança, qualquer que seja o risco.
        Assert.All(new[] { StepIds.Tests, StepIds.CodeReview, StepIds.Evidence, StepIds.PullRequest }, id => Assert.Equal(Applicability.Required, Step(view, id).Applicability));
    }

    [Fact]
    public void O_contrato_tem_16_passos_em_ordem_e_cada_tipo_de_artefato_tem_um_so_produtor()
    {
        Assert.Equal(16, PipelineCatalog.All.Count);
        Assert.Equal(Enumerable.Range(1, 16), PipelineCatalog.All.Select(step => step.Order));
        Assert.Equal(16, PipelineCatalog.All.Select(step => step.Output).Distinct().Count());
        foreach (var step in PipelineCatalog.All)
            foreach (var input in step.Inputs)
                Assert.True(PipelineCatalog.ProducerOf(input)!.Order < step.Order, $"{step.Id} lê '{input}', que só sai depois dele.");
        Assert.Equal(16, Create().Task.Steps.Count);
    }

    [Fact]
    public async Task Reclassificar_pela_avaliacao_de_risco_recalcula_o_que_se_aplica()
    {
        var created = Create("ABC-1", TaskKinds.Bugfix, TaskRisks.Low);
        Assert.Equal(StepStates.Skipped, Step(created, StepIds.Judges).State);
        await Finish(created.Task.TaskId, StepIds.Intake);

        var outcome = await Register(created.Task.TaskId, StepIds.Risk, kind: TaskKinds.Security, risk: TaskRisks.High);

        Assert.Equal((TaskKinds.Security, TaskRisks.High), (outcome.View.Task.Classification.Kind, outcome.View.Task.Classification.Risk));
        var judges = Step(outcome.View, StepIds.Judges);
        Assert.Equal((Applicability.Required, StepStates.Pending, null), (judges.Applicability, judges.State, judges.StateBasis));
        Assert.Contains(outcome.View.Task.History, item => item.Kind == "classification");

        // E de volta: o que ainda não começou e deixou de se aplicar é dispensado de novo, com motivo.
        var back = await Register(created.Task.TaskId, StepIds.Risk, hash: OtherHash, kind: TaskKinds.Investigation);
        Assert.Equal(StepStates.Skipped, Step(back.View, StepIds.Tests).State);
        Assert.False(string.IsNullOrWhiteSpace(Step(back.View, StepIds.Tests).StateReason));
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // A guarda de transição
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Concluir_sem_a_saida_registrada_e_recusado_e_o_erro_diz_o_que_falta()
    {
        var view = Create();

        var error = Refused(() => Advance(view.Task.TaskId, StepIds.Intake, StepStates.Done));

        Assert.Equal(PipelineErrors.OutputMissing, error.Code);
        Assert.Contains("ticket_snapshot", error.Message);
        Assert.Equal(StepStates.Pending, Step(Get(view.Task.TaskId), StepIds.Intake).State);
        var readiness = Get(view.Task.TaskId).Readiness.Single(item => item.StepId == StepIds.Intake);
        Assert.Contains(readiness.Missing, gap => gap is { Kind: "output", Ref: "ticket_snapshot" });
        Assert.False(readiness.CanComplete);
    }

    [Fact]
    public async Task Pular_um_passo_obrigatorio_e_recusado()
    {
        var view = Create();
        await Register(view.Task.TaskId, StepIds.Context);

        var error = Refused(() => Advance(view.Task.TaskId, StepIds.Context, StepStates.Done));

        Assert.Equal(PipelineErrors.StepOrder, error.Code);
        Assert.Contains("Entrada da tarefa", error.Message);
        Assert.Equal(PipelineErrors.StepOrder, Refused(() => Advance(view.Task.TaskId, StepIds.TechPlan, StepStates.Running)).Code);
    }

    [Fact]
    public async Task Um_passo_obrigatorio_nao_se_dispensa_e_o_opcional_so_com_motivo()
    {
        var view = Create("ABC-1", TaskKinds.Feature, TaskRisks.Medium);
        Assert.Equal(PipelineErrors.StepRequired, Refused(() => _service.Skip(_projectId, view.Task.TaskId, StepIds.Tests, "não precisa", PipelineActors.Person)).Code);
        Assert.Equal("INVALID_PARAMS", Refused(() => _service.Skip(_projectId, view.Task.TaskId, StepIds.Judges, "  ", PipelineActors.Person)).Code);

        var skipped = _service.Skip(_projectId, view.Task.TaskId, StepIds.Judges, "Mudança pequena, sem juiz.", PipelineActors.Person);

        var judges = Step(skipped, StepIds.Judges);
        Assert.Equal((StepStates.Skipped, StateBasis.Declared, "Mudança pequena, sem juiz."), (judges.State, judges.StateBasis, judges.StateReason));
        Assert.Contains(skipped.Task.History, item => item is { Kind: "step", StepId: StepIds.Judges, To: StepStates.Skipped, Actor: PipelineActors.Person });
        // Passo dispensado pela política também não anda.
        var dismissed = Create("ABC-2", TaskKinds.Bugfix, TaskRisks.Low);
        Assert.Equal(PipelineErrors.TransitionInvalid, Refused(() => Advance(dismissed.Task.TaskId, StepIds.Judges, StepStates.Running)).Code);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task O_agente_nao_conclui_o_passo_de_uma_pessoa()
    {
        var view = Create();
        foreach (var id in new[] { StepIds.Intake, StepIds.Context, StepIds.Feasibility, StepIds.Knowledge, StepIds.Impact, StepIds.Risk, StepIds.TechPlan })
            await Finish(view.Task.TaskId, id);

        var declared = await Refused(() => Register(view.Task.TaskId, StepIds.PlanValidation, PipelineActors.Agent, facts: new() { [FactKeys.Decision] = "approved" }));
        Assert.Equal(PipelineErrors.OwnerMismatch, declared.Code);

        await Register(view.Task.TaskId, StepIds.PlanValidation, PipelineActors.Person, facts: new() { [FactKeys.Decision] = "approved" });
        Assert.Equal(PipelineErrors.OwnerMismatch, Refused(() => Advance(view.Task.TaskId, StepIds.PlanValidation, StepStates.Done, PipelineActors.Agent)).Code);
        Assert.Equal(StepStates.Done, Step(Advance(view.Task.TaskId, StepIds.PlanValidation, StepStates.Done, PipelineActors.Person), StepIds.PlanValidation).State);
    }

    [Fact]
    public async Task O_criterio_de_aprovacao_le_os_fatos_do_artefato()
    {
        var view = Create();
        foreach (var id in new[] { StepIds.Intake, StepIds.Context, StepIds.Feasibility, StepIds.Knowledge, StepIds.Impact, StepIds.Risk, StepIds.TechPlan, StepIds.PlanValidation, StepIds.Workspace, StepIds.Implementation })
            await Finish(view.Task.TaskId, id);

        await Register(view.Task.TaskId, StepIds.Tests, facts: new() { [FactKeys.Result] = "failed" });
        var error = Refused(() => Advance(view.Task.TaskId, StepIds.Tests, StepStates.Done));
        Assert.Equal(PipelineErrors.CriterionNotMet, error.Code);
        Assert.Contains("result=passed", error.Message);

        // Teste que falhou é falha do passo, não "feito": o motivo fica no registro.
        var failed = Advance(view.Task.TaskId, StepIds.Tests, StepStates.Failed, reason: "2 testes falharam.");
        Assert.Equal(TaskStatuses.Blocked, failed.Status);
        Assert.Equal("2 testes falharam.", Step(failed, StepIds.Tests).StateReason);
        Assert.Equal("INVALID_PARAMS", Refused(() => Advance(view.Task.TaskId, StepIds.Tests, StepStates.Blocked)).Code);
    }

    [Fact]
    public async Task Voltar_de_done_ou_de_failed_sem_reabrir_e_recusado_e_so_se_anda_para_os_estados_do_contrato()
    {
        var view = Create("ABC-1", TaskKinds.Investigation, TaskRisks.Low);
        await Finish(view.Task.TaskId, StepIds.Intake);

        Assert.Equal(PipelineErrors.TransitionInvalid, Refused(() => Advance(view.Task.TaskId, StepIds.Intake, StepStates.Running)).Code);
        Assert.Equal(PipelineErrors.TransitionInvalid, Refused(() => Advance(view.Task.TaskId, StepIds.Intake, StepStates.Failed, reason: "x")).Code);
        Assert.Equal("INVALID_PARAMS", Refused(() => Advance(view.Task.TaskId, StepIds.Intake, StepStates.Skipped)).Code);
        Assert.Equal("INVALID_PARAMS", Refused(() => Advance(view.Task.TaskId, StepIds.Intake, StepStates.Pending)).Code);
        // Registrar outra saída num passo já concluído também exige reabrir.
        Assert.Equal(PipelineErrors.TransitionInvalid, (await Refused(() => Register(view.Task.TaskId, StepIds.Intake, hash: OtherHash))).Code);
        // Repetir o mesmo estado é idempotente.
        Assert.Equal(StepStates.Done, Step(Advance(view.Task.TaskId, StepIds.Intake, StepStates.Done), StepIds.Intake).State);
    }

    [Fact]
    public async Task Bloqueado_volta_a_andar_e_o_motivo_e_obrigatorio()
    {
        var view = Create();
        Assert.Equal("INVALID_PARAMS", Refused(() => Advance(view.Task.TaskId, StepIds.Intake, StepStates.Blocked)).Code);

        var blocked = Advance(view.Task.TaskId, StepIds.Intake, StepStates.Blocked, reason: "Falta acesso ao tracker.");
        Assert.Equal(TaskStatuses.Blocked, blocked.Status);
        var running = Advance(view.Task.TaskId, StepIds.Intake, StepStates.Running);
        Assert.Null(Step(running, StepIds.Intake).StateReason);
        Assert.NotNull(Step(running, StepIds.Intake).StartedAt);
        await Task.CompletedTask;
    }

    [Fact]
    public void A_guarda_pede_a_entrada_dos_passos_obrigatorios_anteriores_mesmo_quando_a_ordem_esta_satisfeita()
    {
        var view = Create();
        var step = Step(view, StepIds.Context);
        // Um registro adulterado à mão: o passo anterior marcado como feito, mas sem o artefato.
        var tampered = view.Task with { Steps = [.. view.Task.Steps.Select(item => item.Id == StepIds.Intake ? item with { State = StepStates.Done } : item)] };

        var gaps = PipelineGuard.StartGaps(tampered, step);

        Assert.Contains(gaps, gap => gap is { Kind: "input", Ref: ArtifactKinds.TicketSnapshot });
        Assert.DoesNotContain(gaps, gap => gap.Kind == "order");
    }

    [Fact]
    public async Task Artefato_declarado_so_aceita_hash_referencia_e_fatos_bem_formados_e_nunca_segredo()
    {
        var view = Create();
        var id = view.Task.TaskId;

        Assert.Equal("INVALID_PARAMS", (await Refused(() => Register(id, StepIds.Intake, hash: "xyz"))).Code);
        Assert.Equal("INVALID_PARAMS", (await Refused(() => Register(id, StepIds.Intake, hash: new string('a', 65)))).Code);
        Assert.Equal("INVALID_PARAMS", (await Refused(() => Register(id, StepIds.Intake, @ref: "tem espaço e conteúdo do ticket"))).Code);
        Assert.Equal("INVALID_PARAMS", (await Refused(() => Register(id, StepIds.Intake, @ref: "../../etc/passwd"))).Code);
        Assert.Equal("INVALID_PARAMS", (await Refused(() => Register(id, StepIds.Intake, @ref: "AKIAABCDEFGHIJKLMNOP"))).Code);
        Assert.Equal("INVALID_PARAMS", (await Refused(() => Register(id, StepIds.Intake, facts: new() { ["Result"] = "x" }))).Code);
        Assert.Equal("INVALID_PARAMS", (await Refused(() => Register(id, StepIds.Intake, facts: new() { ["note"] = "duas palavras" }))).Code);
        Assert.Equal("INVALID_PARAMS", (await Refused(() => Register(id, "inexistente"))).Code);
        Assert.Equal("INVALID_PARAMS", Refused(() => Advance(id, StepIds.Intake, StepStates.Blocked, reason: "token AKIAABCDEFGHIJKLMNOP")).Code);
        Assert.Empty(Get(id).Task.Artifacts);
    }

    [Fact]
    public async Task Registrar_de_novo_o_mesmo_artefato_nao_duplica_e_outro_hash_substitui_o_anterior()
    {
        var view = Create();
        var id = view.Task.TaskId;
        var first = await Register(id, StepIds.Intake);
        var same = await Register(id, StepIds.Intake);

        Assert.True(first.Created);
        Assert.False(same.Created);
        Assert.Single(same.View.Task.Artifacts);

        var replaced = await Register(id, StepIds.Intake, hash: OtherHash);
        Assert.Equal(2, replaced.View.Task.Artifacts.Count);
        Assert.Equal([true, false], replaced.View.Task.Artifacts.Select(item => item.Superseded));
        Assert.Equal(OtherHash, PipelineGuard.LatestOf(replaced.View.Task, ArtifactKinds.TicketSnapshot)!.Hash);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Reabrir
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Reabrir_devolve_o_passo_e_os_que_dependiam_dele_e_solta_branch_e_pr()
    {
        var view = Create();
        await FinishAll(view.Task.TaskId);
        var done = Get(view.Task.TaskId);
        Assert.Equal(TaskStatuses.Done, done.Status);
        Assert.Null(done.CurrentStep);
        Assert.Equal("feat/abc-1-frete", done.Task.Branch);
        Assert.Equal(7, done.Task.PullRequest!.Number);

        var reopened = _service.Reopen(_projectId, view.Task.TaskId, StepIds.Workspace, "A branch estava errada.", PipelineActors.Person);

        Assert.Equal(TaskStatuses.Open, reopened.Status);
        Assert.Equal(StepIds.Workspace, reopened.CurrentStep);
        Assert.Equal(StepStates.Pending, Step(reopened, StepIds.Implementation).State);
        Assert.Equal(StepStates.Pending, Step(reopened, StepIds.PullRequest).State);
        Assert.Equal(StepStates.Done, Step(reopened, StepIds.TechPlan).State);
        Assert.Null(reopened.Task.Branch);
        Assert.Null(reopened.Task.PullRequest);
        Assert.All(reopened.Task.Artifacts.Where(item => item.StepId is StepIds.Workspace or StepIds.Implementation or StepIds.PullRequest), item => Assert.True(item.Superseded));
        Assert.Contains(reopened.Task.History, item => item is { Kind: "step", StepId: StepIds.Workspace, Reason: "A branch estava errada." });
        // A saída do passo reaberto deixou de valer: concluir exige registrar de novo.
        Assert.Equal(PipelineErrors.OutputMissing, Refused(() => Advance(view.Task.TaskId, StepIds.Workspace, StepStates.Done)).Code);
        Assert.Equal(PipelineErrors.TransitionInvalid, Refused(() => _service.Reopen(_projectId, view.Task.TaskId, StepIds.Implementation, "de novo", PipelineActors.Person)).Code);
        Assert.Equal("INVALID_PARAMS", Refused(() => _service.Reopen(_projectId, view.Task.TaskId, StepIds.Workspace, "", PipelineActors.Person)).Code);
    }

    [Fact]
    public void Passo_dispensado_pela_politica_nao_se_reabre_e_o_caminho_e_corrigir_o_risco()
    {
        var view = Create("ABC-1", TaskKinds.Investigation, TaskRisks.Low);

        Assert.Equal(PipelineErrors.TransitionInvalid, Refused(() => _service.Reopen(_projectId, view.Task.TaskId, StepIds.Tests, "quero testar", PipelineActors.Person)).Code);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // O ciclo inteiro
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Os_16_passos_de_uma_feature_de_risco_alto_levam_a_tarefa_a_done_com_historico_completo()
    {
        var view = Create();
        await FinishAll(view.Task.TaskId);
        var done = Get(view.Task.TaskId);

        Assert.Equal(TaskStatuses.Done, done.Status);
        Assert.All(done.Task.Steps, step => Assert.Equal(StepStates.Done, step.State));
        Assert.Equal(16, done.Task.Artifacts.Count);
        Assert.All(done.Task.Artifacts, artifact => Assert.Equal(ArtifactBasis.Declared, artifact.Basis));
        Assert.Equal(16, done.Task.History.Count(item => item is { Kind: "step", To: StepStates.Done }));
        Assert.All(done.Task.Steps, step => Assert.NotNull(step.FinishedAt));
    }

    [Fact]
    public async Task Investigacao_conclui_so_com_intake_contexto_e_conhecimento()
    {
        var view = Create("ABC-1", TaskKinds.Investigation, TaskRisks.Low);
        await FinishAll(view.Task.TaskId);

        Assert.Equal(TaskStatuses.Done, Get(view.Task.TaskId).Status);
        Assert.Equal(StepStates.Pending, Step(Get(view.Task.TaskId), StepIds.Impact).State);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Duplicados
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_mesma_branch_ligada_a_outra_tarefa_e_recusada_com_codigo_estruturado()
    {
        var one = Create("ABC-1", TaskKinds.Bugfix, TaskRisks.Low);
        var two = Create("ABC-2", TaskKinds.Bugfix, TaskRisks.Low);
        await Finish(one.Task.TaskId, StepIds.Intake);
        await Finish(two.Task.TaskId, StepIds.Intake);
        await RunUntilWorkspace(one.Task.TaskId);
        await RunUntilWorkspace(two.Task.TaskId);
        await Register(one.Task.TaskId, StepIds.Workspace, branch: "fix/abc-1-frete");

        var error = await Refused(() => Register(two.Task.TaskId, StepIds.Workspace, branch: "fix/abc-1-frete"));

        Assert.Equal(PipelineErrors.BranchDuplicate, error.Code);
        Assert.Contains(one.Task.TaskId, error.Message);
        Assert.Null(Get(two.Task.TaskId).Task.Branch);
        // Outra branch para a segunda tarefa passa; e a primeira não troca de branch sem reabrir.
        await Register(two.Task.TaskId, StepIds.Workspace, branch: "fix/abc-2-frete");
        Assert.Equal(PipelineErrors.BindingConflict, (await Refused(() => Register(one.Task.TaskId, StepIds.Workspace, hash: OtherHash, branch: "fix/outra"))).Code);
    }

    private async Task RunUntilWorkspace(string taskId)
    {
        foreach (var step in Get(taskId).Task.Steps.Where(step => step.Applicability == Applicability.Required && step.Order < 9 && step.State != StepStates.Done).OrderBy(step => step.Order))
            await Finish(taskId, step.Id);
    }

    [Fact]
    public async Task O_mesmo_pull_request_em_outra_tarefa_e_recusado_e_o_numero_nao_muda_sem_reabrir()
    {
        var one = Create("ABC-1", TaskKinds.Bugfix, TaskRisks.Low);
        var two = Create("ABC-2", TaskKinds.Bugfix, TaskRisks.Low);
        await FinishAll(one.Task.TaskId, "fix/abc-1");
        await FinishAll(two.Task.TaskId, "fix/abc-2", prNumber: 8);
        _service.Reopen(_projectId, two.Task.TaskId, StepIds.PullRequest, "PR errado.", PipelineActors.Person);

        var error = await Refused(() => Register(two.Task.TaskId, StepIds.PullRequest, prNumber: 7));

        Assert.Equal(PipelineErrors.PullRequestDuplicate, error.Code);
        // Com o passo concluído é preciso reabrir; com ele aberto e outro número já ligado, o conflito é com a própria tarefa.
        Assert.Equal(PipelineErrors.TransitionInvalid, (await Refused(() => Register(one.Task.TaskId, StepIds.PullRequest, hash: OtherHash, prNumber: 9))).Code);
        await Register(two.Task.TaskId, StepIds.PullRequest, prNumber: 8);
        Assert.Equal(PipelineErrors.BindingConflict, (await Refused(() => Register(two.Task.TaskId, StepIds.PullRequest, hash: OtherHash, prNumber: 9))).Code);
        Assert.Equal("INVALID_PARAMS", (await Refused(() => Register(two.Task.TaskId, StepIds.PullRequest, prNumber: 0))).Code);
        Assert.Equal("INVALID_PARAMS", (await Refused(() => _service.RegisterAsync(Reg(_projectId, two.Task.TaskId, StepIds.PullRequest, prNumber: 11) with { PrUrl = "https://u:p4ssw0rd@host/x/pull/11" }, CancellationToken.None))).Code);
    }

    [Fact]
    public async Task A_mesma_worktree_em_outra_tarefa_e_recusada()
    {
        var path = Path.Combine(_project.DataDir, "tasks", "uma-pasta");
        var fake = new FakeEvidence(task => new PipelineEvidence(StepIds.Workspace, ArtifactKinds.TaskEnvironment, Hash, "branch-" + task.Key.ToLowerInvariant(), new Dictionary<string, string>(),
            "branch-" + task.Key.ToLowerInvariant(), path));
        var service = Service(_store, fake);
        var one = Create("ABC-1", TaskKinds.Bugfix, TaskRisks.Low);
        var two = Create("ABC-2", TaskKinds.Bugfix, TaskRisks.Low);
        await RunUntilWorkspace(one.Task.TaskId);
        await RunUntilWorkspace(two.Task.TaskId);

        await service.RegisterAsync(Reg(_projectId, one.Task.TaskId, StepIds.Workspace) with { Source = ArtifactSources.TaskEnvironment }, CancellationToken.None);
        var error = await Refused(() => service.RegisterAsync(Reg(_projectId, two.Task.TaskId, StepIds.Workspace) with { Source = ArtifactSources.TaskEnvironment }, CancellationToken.None));

        Assert.Equal(PipelineErrors.WorktreeDuplicate, error.Code);
        Assert.Equal(Path.GetFullPath(path), Get(one.Task.TaskId).Task.WorktreePath);
        Assert.Null(Get(two.Task.TaskId).Task.WorktreePath);
    }

    private sealed class FakeEvidence(Func<PipelineTask, PipelineEvidence> read) : IPipelineEvidence
    {
        public Task<PipelineEvidence> ReadAsync(PipelineTask task, string source, EvidenceQuery query, CancellationToken ct) => Task.FromResult(read(task));
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Persistência e concorrência
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Depois_de_fechar_o_app_uma_instancia_nova_le_o_mesmo_estado_e_a_mesma_trilha()
    {
        var view = Create("ABC-1", TaskKinds.Feature, TaskRisks.Medium);
        await Finish(view.Task.TaskId, StepIds.Intake);
        await Finish(view.Task.TaskId, StepIds.Context);
        _service.Skip(_projectId, view.Task.TaskId, StepIds.Judges, "Sem juiz nesta mudança.", PipelineActors.Person);
        var before = Get(view.Task.TaskId);

        var reopenedApp = Service(new FilePipelineStore(_project.DataDir));
        var after = reopenedApp.Get(_projectId, view.Task.TaskId, null);

        Assert.Equal(before.Task.TaskId, after.Task.TaskId);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(before), System.Text.Json.JsonSerializer.Serialize(after));
        Assert.Equal(StepStates.Done, Step(after, StepIds.Context).State);
        Assert.Equal(before.Task.History.Count, after.Task.History.Count);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_project.DataDir, "projects", _projectId, "pipeline"), "*.tmp"));
        Assert.Equal(view.Task.TaskId, Assert.Single(reopenedApp.List(_projectId, null)).TaskId);
    }

    [Fact]
    public void Registro_ilegivel_ou_de_outro_lugar_vai_para_quarentena_e_nao_derruba_os_outros()
    {
        var good = Create("ABC-1");
        var folder = Path.Combine(_project.DataDir, "projects", _projectId, "pipeline");
        File.WriteAllText(Path.Combine(folder, "tsk-000000000001.json"), "{ não é json");
        File.Copy(Path.Combine(folder, good.Task.TaskId + ".json"), Path.Combine(folder, "tsk-000000000002.json"));

        var listed = _service.List(_projectId, null);

        Assert.Equal(good.Task.TaskId, Assert.Single(listed).TaskId);
        Assert.Equal(2, Directory.EnumerateFiles(folder, "*.corrupt-*").Count());
        Assert.Equal(PipelineErrors.NotFound, Refused(() => _service.Get(_projectId, "tsk-000000000002", null)).Code);
    }

    [Fact]
    public async Task Varias_criacoes_simultaneas_da_mesma_tarefa_viram_uma_so_mesmo_com_instancias_separadas()
    {
        var services = Enumerable.Range(0, 4).Select(_ => Service(new FilePipelineStore(_project.DataDir))).ToList();

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 32).Select(i => Task.Run(() =>
            services[i % services.Count].Create(new PipelineCreateRequest(_projectId, "ABC-1", [], TaskKinds.Feature, TaskRisks.High, null, null, null, PipelineActors.Person)))));

        Assert.Single(outcomes.Select(item => item.View.Task.TaskId).Distinct());
        Assert.Equal(1, outcomes.Count(item => item.Created));
        Assert.Single(_service.List(_projectId, null));
        Assert.Single(Directory.EnumerateFiles(Path.Combine(_project.DataDir, "projects", _projectId, "pipeline"), "tsk-*.json"));
    }

    [Fact]
    public async Task Duas_tarefas_disputando_o_mesmo_pull_request_ao_mesmo_tempo_deixam_so_uma_com_ele()
    {
        var tasks = new List<string>();
        for (var i = 1; i <= 6; i++)
        {
            var created = Create($"ABC-{i}", TaskKinds.Bugfix, TaskRisks.Low);
            await FinishAll(created.Task.TaskId, $"fix/abc-{i}", prNumber: 100 + i);
            _service.Reopen(_projectId, created.Task.TaskId, StepIds.PullRequest, "refazer", PipelineActors.Person);
            tasks.Add(created.Task.TaskId);
        }
        var services = tasks.Select(_ => Service(new FilePipelineStore(_project.DataDir))).ToList();

        var results = await Task.WhenAll(tasks.Select((id, i) => Task.Run(async () =>
        {
            try
            {
                await services[i].RegisterAsync(Reg(_projectId, id, StepIds.PullRequest, prNumber: 500), CancellationToken.None);
                return (string?)null;
            }
            catch (EngineException ex)
            {
                return ex.Code;
            }
        })));

        Assert.Equal(1, results.Count(code => code is null));
        Assert.All(results.Where(code => code is not null), code => Assert.Equal(PipelineErrors.PullRequestDuplicate, code));
        Assert.Single(_service.List(_projectId, null).Where(item => item.PullRequest?.Number == 500));
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Adaptadores de leitura
    // ---------------------------------------------------------------------------------------------------------------------------------

    private ContextDeliveryRecord Deliver(string? taskKey)
    {
        var at = _clock.UtcNow;
        var record = new ContextDeliveryRecord(ContextDeliveryIds.New(at), at, _projectId, ContextIntents.Bootstrap, null, new ContextDestination(ContextChannels.Cli),
            ContextConsumer.Ide, "ctx-abc", null, 4000, 1490, "tiktoken", at, false, "0123456789abcdef",
            [new ContextDeliverySource("code", "file", "ref", "0123456789abcdef", "inferred", "current", null)], 0, TaskKey: taskKey);
        _deliveries.Append(record);
        return record;
    }

    private Task<PipelineOutcome> From(string taskId, string stepId, string source, string? sourceId = null, string? branch = null, int? version = null) =>
        _service.RegisterAsync(Reg(_projectId, taskId, stepId, PipelineActors.Engine) with { Source = source, SourceId = sourceId, Branch = branch, SourceVersion = version }, CancellationToken.None);

    [Fact]
    public async Task A_entrega_de_contexto_da_tarefa_vira_artefato_observado_e_a_de_outra_tarefa_e_recusada()
    {
        var view = Create("ABC-1");
        await Finish(view.Task.TaskId, StepIds.Intake);
        Deliver("ABC-2");
        Assert.Equal(PipelineErrors.SourceNotFound, (await Refused(() => From(view.Task.TaskId, StepIds.Context, ArtifactSources.ContextDelivery))).Code);

        var mine = Deliver("abc-1");
        var outcome = await From(view.Task.TaskId, StepIds.Context, ArtifactSources.ContextDelivery);

        var artifact = Assert.Single(outcome.View.Task.Artifacts, item => item.Kind == ArtifactKinds.ContextPackage);
        Assert.Equal((ArtifactBasis.Observed, ArtifactSources.ContextDelivery, mine.PackageHash, mine.Id), (artifact.Basis, artifact.Source, artifact.Hash, artifact.Ref));
        Assert.Equal("implementer", artifact.Facts["role"]);
        var other = Deliver("ABC-2");
        Assert.Equal(PipelineErrors.SourceMismatch, (await Refused(() => From(view.Task.TaskId, StepIds.Context, ArtifactSources.ContextDelivery, other.Id))).Code);
        // A fonte alimenta um passo só: pedir o contexto no passo errado é recusado.
        Assert.Equal(PipelineErrors.ArtifactInvalid, (await Refused(() => From(view.Task.TaskId, StepIds.Impact, ArtifactSources.ContextDelivery))).Code);
        Assert.Equal("INVALID_PARAMS", (await Refused(() => From(view.Task.TaskId, StepIds.Context, "inventada"))).Code);
    }

    private void GitProject()
    {
        _project.Write("src/app.txt", "base\n");
        _project.Git("init", "-b", "main");
        _project.Git("add", "-A");
        _project.GitAt("2026-01-01T00:00:00Z", "commit", "-m", "base");
    }

    [Fact]
    public async Task O_ambiente_da_tarefa_liga_branch_e_worktree_lidas_do_git_de_verdade()
    {
        GitProject();
        var view = Create("ABC-1", TaskKinds.Bugfix, TaskRisks.Low);
        const string branch = "spock/fix/abc-1-frete";
        Assert.Equal(PipelineErrors.SourceNotFound, (await Refused(() => From(view.Task.TaskId, StepIds.Workspace, ArtifactSources.TaskEnvironment, branch: branch))).Code);

        var env = await _environments.PrepareAsync(_projectId, branch, "TAREFA: ABC-1\n", CancellationToken.None);
        var outcome = await From(view.Task.TaskId, StepIds.Workspace, ArtifactSources.TaskEnvironment, branch: branch);

        Assert.Equal(branch, outcome.View.Task.Branch);
        Assert.Equal(Path.GetFullPath(env.WorktreePath!), outcome.View.Task.WorktreePath);
        var artifact = Assert.Single(outcome.View.Task.Artifacts);
        Assert.Equal(ArtifactBasis.Observed, artifact.Basis);
        Assert.Matches("^[0-9a-f]{64}$", artifact.Hash);
        // Outra tarefa não leva a mesma branch.
        var other = Create("ABC-2", TaskKinds.Bugfix, TaskRisks.Low);
        Assert.Equal(PipelineErrors.BranchDuplicate, (await Refused(() => From(other.Task.TaskId, StepIds.Workspace, ArtifactSources.TaskEnvironment, branch: branch))).Code);
    }

    private ReviewRecord SaveReview(string id, string? key, string? branch = null, string? head = null)
    {
        var at = _clock.UtcNow;
        var origin = key is null ? null : new ReviewOrigin("jira", "int-1", key, "Titulo", "Task", $"https://tracker.example/{key}", null);
        var record = new ReviewRecord(ReviewContract.Version, id, _projectId, ReviewModes.Branch, branch, "main", head ?? branch, "0123456789abcdef0123456789abcdef01234567", at, at.AddSeconds(5),
            ReviewVerdicts.Approved, "Resumo.", new ReviewCounts(1, 1, 0, 0, 0, 0, new Dictionary<string, int>()), [], [], [], [], [], [], [], Origin: origin);
        _reviews.Save(record);
        return record;
    }

    [Fact]
    public async Task A_revisao_do_item_e_a_avaliacao_da_entrega_viram_artefatos_observados_com_os_gates()
    {
        GitProject();
        var view = Create("ABC-1");
        SaveReview("rev-000000000009", "ABC-2");
        Assert.Equal(PipelineErrors.SourceNotFound, (await Refused(() => From(view.Task.TaskId, StepIds.CodeReview, ArtifactSources.Review))).Code);
        Assert.Equal(PipelineErrors.SourceMismatch, (await Refused(() => From(view.Task.TaskId, StepIds.CodeReview, ArtifactSources.Review, "rev-000000000009"))).Code);

        var review = SaveReview("rev-000000000001", "ABC-1");
        var reviewed = await From(view.Task.TaskId, StepIds.CodeReview, ArtifactSources.Review);
        var artifact = Assert.Single(reviewed.View.Task.Artifacts);
        Assert.Equal((review.Id, ArtifactBasis.Observed, ArtifactKinds.ReviewReport), (artifact.Ref, artifact.Basis, artifact.Kind));
        Assert.Matches("^[0-9a-f]{64}$", artifact.Hash);

        var evaluated = await From(view.Task.TaskId, StepIds.Evidence, ArtifactSources.DeliveryEvaluation);
        var evaluation = Assert.Single(evaluated.View.Task.Artifacts, item => item.Kind == ArtifactKinds.DeliveryEvaluation);
        Assert.Equal(review.Id, evaluation.Ref);
        Assert.Contains(evaluation.Facts[FactKeys.Gates], new[] { "passed", "blocked", "needs_input" });
        Assert.Equal(ArtifactBasis.Observed, evaluation.Basis);
    }

    [Fact]
    public async Task Uma_revisao_da_branch_ligada_a_tarefa_tambem_vale_mesmo_sem_item_de_origem()
    {
        var view = Create("ABC-1", TaskKinds.Bugfix, TaskRisks.Low);
        await RunUntilWorkspace(view.Task.TaskId);
        await Register(view.Task.TaskId, StepIds.Workspace, branch: "fix/abc-1");
        SaveReview("rev-000000000003", null, "fix/abc-1");

        var outcome = await From(view.Task.TaskId, StepIds.CodeReview, ArtifactSources.Review);

        Assert.Equal("rev-000000000003", Assert.Single(outcome.View.Task.Artifacts, item => item.Kind == ArtifactKinds.ReviewReport).Ref);
    }

    [Fact]
    public async Task Uma_revisao_por_branch_vale_quando_o_head_lido_e_a_branch_da_tarefa_mesmo_com_a_pasta_noutra_branch()
    {
        var view = Create("ABC-1", TaskKinds.Bugfix, TaskRisks.Low);
        await RunUntilWorkspace(view.Task.TaskId);
        await Register(view.Task.TaskId, StepIds.Workspace, branch: "fix/abc-1");
        // A pasta original estava noutra branch quando a revisão leu a da tarefa: `Branch` é a da pasta e `Head` é a lida.
        SaveReview("rev-000000000004", null, "docs/outra", head: "fix/abc-2");
        Assert.Equal(PipelineErrors.SourceNotFound, (await Refused(() => From(view.Task.TaskId, StepIds.CodeReview, ArtifactSources.Review))).Code);

        SaveReview("rev-000000000005", null, "docs/outra", head: "fix/abc-1");
        var outcome = await From(view.Task.TaskId, StepIds.CodeReview, ArtifactSources.Review);

        Assert.Equal("rev-000000000005", Assert.Single(outcome.View.Task.Artifacts, item => item.Kind == ArtifactKinds.ReviewReport).Ref);
    }

    [Fact]
    public async Task O_plano_aprovado_do_ep3_liga_a_tarefa_e_vira_a_aprovacao_do_passo_da_pessoa()
    {
        _project.Write("src/Billing/Invoice.cs", "class Invoice {}\n");
        var planning = new PlanningService(_workspace, new ProjectPlanningSignals(_workspace, new TestFilesFactory(), new SystemProcessRunner()), _plans, _clock);
        const string text = "Descrição suficiente para o planejamento.\n\nCritérios de aceite:\n- a nota sai certa\n- o total confere\nMexe em src/Billing/Invoice.cs.";
        PlanItemInput Item(string key) => new(key, $"Tarefa {key}", "Task", "Medium", "To Do", StatusCategories.Todo, text, [], [], null, [], [], ["a nota sai certa"]);
        var plan = (await planning.AnalyzeAsync(_projectId, new PlanInput([Item("ABC-1"), Item("ABC-2")], new PlanOptions(2, [])), null, null, CancellationToken.None)).Plan;

        var outsider = Refused(() => _service.Create(new PipelineCreateRequest(_projectId, "ABC-7", [], TaskKinds.Feature, TaskRisks.High, null, plan.PlanId, null, PipelineActors.Person)));
        Assert.Equal(PipelineErrors.PlanMismatch, outsider.Code);

        var created = _service.Create(new PipelineCreateRequest(_projectId, "ABC-1", [], TaskKinds.Feature, TaskRisks.High, null, plan.PlanId, null, PipelineActors.Person)).View;
        Assert.Equal(new PipelinePlanLink(plan.PlanId, 1, plan.ContentHash, PlanStatuses.Proposed), created.Task.Plan);
        foreach (var id in new[] { StepIds.Intake, StepIds.Context, StepIds.Feasibility, StepIds.Knowledge, StepIds.Impact, StepIds.Risk, StepIds.TechPlan })
            await Finish(created.Task.TaskId, id);

        // Plano ainda só proposto: não vale como aprovação.
        Assert.Equal(PipelineErrors.SourceMismatch, (await Refused(() => From(created.Task.TaskId, StepIds.PlanValidation, ArtifactSources.Plan))).Code);
        planning.Approve(_projectId, plan.PlanId, 1, plan.ContentHash);
        var outcome = await From(created.Task.TaskId, StepIds.PlanValidation, ArtifactSources.Plan);

        var artifact = Assert.Single(outcome.View.Task.Artifacts, item => item.Kind == ArtifactKinds.PlanApproval);
        Assert.Equal((ArtifactBasis.Observed, plan.ContentHash, $"{plan.PlanId}@v1", "approved"), (artifact.Basis, artifact.Hash, artifact.Ref, artifact.Facts[FactKeys.Decision]));
        Assert.Equal(StepStates.Done, Step(Advance(created.Task.TaskId, StepIds.PlanValidation, StepStates.Done, PipelineActors.Person), StepIds.PlanValidation).State);
        // Repetir a criação com o plano devolve a mesma tarefa, e o vínculo acompanha a versão aprovada.
        var again = _service.Create(new PipelineCreateRequest(_projectId, "ABC-1", [], null, null, null, plan.PlanId, 1, PipelineActors.Person));
        Assert.False(again.Created);
        Assert.Equal(created.Task.TaskId, again.View.Task.TaskId);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Listar
    // ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_lista_resume_o_andamento_e_filtra_por_estado()
    {
        var open = Create("ABC-1", TaskKinds.Investigation, TaskRisks.Low);
        var done = Create("ABC-2", TaskKinds.Investigation, TaskRisks.Low);
        await FinishAll(done.Task.TaskId);

        var all = _service.List(_projectId, null);
        var onlyDone = _service.List(_projectId, TaskStatuses.Done);

        Assert.Equal(2, all.Count);
        Assert.Equal(done.Task.TaskId, Assert.Single(onlyDone).TaskId);
        Assert.Equal((3, 3), (onlyDone[0].RequiredDone, onlyDone[0].RequiredTotal));
        Assert.Equal((0, StepIds.Intake), (all.Single(item => item.TaskId == open.Task.TaskId).RequiredDone, all.Single(item => item.TaskId == open.Task.TaskId).CurrentStep));
        Assert.Equal("INVALID_PARAMS", Refused(() => _service.List(_projectId, "qualquer")).Code);
    }

    [Fact]
    public void Projeto_nao_autorizado_e_tarefa_inexistente_sao_recusados()
    {
        Assert.ThrowsAny<Exception>(() => _service.Get("p-000000000000", "tsk-000000000000", null));
        Assert.Equal(PipelineErrors.NotFound, Refused(() => _service.Get(_projectId, "tsk-000000000000", null)).Code);
        Assert.Equal("INVALID_PARAMS", Refused(() => _service.Get(_projectId, "../x", null)).Code);
        Assert.Equal("INVALID_PARAMS", Refused(() => _service.Get(_projectId, null, null)).Code);
    }
}
