using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Assessment.Data;

namespace Mariliz.Application.Quality.Assessment;

public sealed record PlanSubmission(StoredPlan? Stored, IReadOnlyList<PlanProblem> Problems)
{
    public bool Accepted => Stored is not null;
}

/// <summary>
/// O plano de testes de uma avaliação e a execução dele. O plano é conferido pelo motor e gravado com o hash; a execução só
/// roda o plano cujo hash a pessoa aprovou, como uma execução em segundo plano que aparece no histórico como as outras. As
/// credenciais de teste saem da memória quando a execução termina, de qualquer jeito que termine.
/// </summary>
public sealed class AssessmentExecutionService(
    QualityAssessmentService assessments,
    IAssessmentArtifacts artifacts,
    ScenarioExecutor executor,
    RunTracker tracker,
    IRunStore runs,
    AssessmentSecrets secrets,
    IClock clock,
    IAuditLog audit,
    TestDataService? data = null,
    LiveFrameStore? frames = null,
    ExecutionPauseStore? pauses = null)
{
    private ConcurrentDictionary<string, (string ProjectId, string RunId)> _running => assessments.Running;

    // A linha do tempo da execução em andamento, para o pedido de pausa da pessoa entrar nela com o horário em que ela pediu.
    private readonly ConcurrentDictionary<string, ExecutionTimeline> _timelines = new(StringComparer.Ordinal);

    public PlanSubmission SetPlan(string projectId, string assessmentId, JsonNode? planNode)
    {
        var record = assessments.RequireOpen(projectId, assessmentId);
        // Trocar o plano no meio deixaria o resultado gravado com um hash e o plano em disco com outro.
        if (_running.ContainsKey(record.Id)) throw EngineErrors.RunInProgress();
        AssessmentPlan? plan;
        try
        {
            plan = planNode?.Deserialize<AssessmentPlan>(PlanJson.Strict);
        }
        catch (JsonException failure)
        {
            // Só o caminho do campo: o texto do erro pode trazer pedaços do plano.
            return new PlanSubmission(null, [new PlanProblem(PlanProblems.Unreadable, failure.Path ?? "plan", "O plano não segue o formato: campo desconhecido, ausente ou de tipo errado.")]);
        }

        var check = PlanValidator.Check(plan, secrets.RedactorFor(record.Id));
        if (!check.Accepted) return new PlanSubmission(null, check.Problems);

        var stored = new StoredPlan(check.Hash!, clock.UtcNow, check.Plan!);
        artifacts.SavePlan(projectId, record.Id, stored);
        assessments.SetStage(projectId, record.Id, StageNames.Planning, StageStates.Done, null);
        // Um plano novo ainda não foi aprovado nem executado.
        assessments.SetStage(projectId, record.Id, StageNames.Approval, StageStates.Pending, null);
        assessments.SetStage(projectId, record.Id, StageNames.Execution, StageStates.Pending, null);
        assessments.SetStage(projectId, record.Id, StageNames.Judgment, StageStates.Pending, null);
        assessments.SetStage(projectId, record.Id, StageNames.Report, StageStates.Pending, null);
        audit.Record(AuditActions.QualityAssessmentPlanSet, new JsonObject
        {
            ["projectId"] = projectId, ["assessmentId"] = record.Id, ["planHash"] = stored.Hash, ["scenarios"] = stored.Plan.Scenarios.Count
        });
        return new PlanSubmission(stored, []);
    }

    public StoredPlan? GetPlan(string projectId, string assessmentId)
    {
        var view = assessments.Detail(projectId, assessmentId);
        return artifacts.FindPlan(projectId, view.Assessment.Id);
    }

    public IReadOnlyList<PlanVersion> GetPlanVersions(string projectId, string assessmentId)
    {
        var view = assessments.Detail(projectId, assessmentId);
        return artifacts.FindPlanVersions(projectId, view.Assessment.Id);
    }

    public ExecutionRecord? GetExecution(string projectId, string assessmentId)
    {
        var view = assessments.Detail(projectId, assessmentId);
        return artifacts.FindExecution(projectId, view.Assessment.Id);
    }

    // O relatório da última execução, lido do que está gravado: não consulta a aplicação nem a memória de credenciais.
    public AssessmentReportView? GetReport(string projectId, string assessmentId)
    {
        var view = assessments.Detail(projectId, assessmentId);
        if (artifacts.FindExecution(projectId, view.Assessment.Id) is not { } execution || artifacts.FindReport(projectId, view.Assessment.Id) is not { } markdown) return null;
        return new AssessmentReportView(markdown, execution.RunId, execution.PlanHash, execution.State, execution.FinishedAt);
    }

    // O histórico do projeto: cada avaliação com o que a última execução dela deu, e as contagens que saem desses mesmos registros.
    public AssessmentHistory History(string projectId) => AssessmentHistoryReader.Read(projectId, assessments.List(projectId, QualityAssessmentService.MaxStored), artifacts);

    /// <summary>O gráfico de tendência só aparece com este número de execuções terminadas; abaixo dele, só a tabela de contagens.</summary>
    public const int TrendMinimum = 10;

    /// <summary>O que a execução precisa ter conferido antes de ocupar a vaga do projeto.</summary>
    private sealed record Ready(AssessmentRecord Record, StoredPlan Plan, BrowserViewport? Size, bool UseData);

    // Tudo o que pode recusar a execução sem tocar em nada: o erro volta para a pessoa em vez de virar falha de uma execução em segundo plano.
    private Ready RequireReady(string projectId, string assessmentId, string planHash, DataApproval? dataApproval, string? viewport)
    {
        var record = assessments.RequireOpen(projectId, assessmentId);
        var size = viewport is null ? null : BrowserViewports.Find(viewport)
            ?? throw new EngineException(ExecutionErrors.ViewportUnknown, "Tamanho de janela desconhecido. Use desktop, laptop, tablet ou mobile.");
        var plan = artifacts.FindPlan(projectId, record.Id)
            ?? throw new EngineException(ExecutionErrors.PlanMissing, "Esta avaliação não tem um plano de testes. Registre o plano antes de executar.");
        // A aprovação vale para um plano só: se ele mudou depois que a pessoa o viu, não roda.
        if (!string.Equals(plan.Hash, planHash, StringComparison.Ordinal))
            throw new EngineException(ExecutionErrors.PlanChanged, "O plano mudou depois da aprovação. Revise e aprove de novo.");
        if (record.Stages.FirstOrDefault(stage => stage.Name == StageNames.Environment)?.State != StageStates.Done)
            throw new EngineException(ExecutionErrors.EnvironmentNotReady, "O ambiente ainda não passou na conferência. Confira o ambiente antes de executar.");
        // A senha pode ter sido informada depois do plano: se ela aparece em algum texto do plano, não roda.
        var recheck = PlanValidator.Check(plan.Plan, secrets.RedactorFor(record.Id));
        if (!recheck.Accepted)
            throw new EngineException(ExecutionErrors.PlanHasSecret, "O plano traz a senha de teste em algum texto. Use a referência à credencial.");
        // O que roda é o plano normalizado e conferido, e ele tem de ser o aprovado: um plan.json editado à mão com hash refeito não passa.
        if (!string.Equals(recheck.Hash, plan.Hash, StringComparison.Ordinal))
            throw new EngineException(ExecutionErrors.PlanMissing, "O plano gravado não confere com o hash aprovado. Registre o plano de novo.");
        plan = plan with { Plan = recheck.Plan! };
        if (ScenarioExecutor.NeedsBrowser(plan.Plan) && executor.BrowserAvailability is { Available: false } unavailable)
            throw new EngineException(ExecutionErrors.BrowserUnavailable, unavailable.Reason ?? "O componente de navegador não está disponível.");
        // Escrever no banco de teste é outra aprovação, presa à impressão do plano de dados: sem ela, ou com o plano mudado, nada roda.
        var useData = data is not null && data.HasPlan(projectId, record.Id);
        if (useData) data!.RequireReady(record, dataApproval);
        return new Ready(record, plan, size, useData);
    }

    /// <summary>
    /// As mesmas conferências de <see cref="Start"/>, sem iniciar nada: para quem precisa de mais de uma execução começando junto saber antes
    /// se todas podem. Entre esta conferência e o início outra execução ainda pode ocupar a vaga do projeto.
    /// </summary>
    public void RequireStartable(string projectId, string assessmentId, string planHash, DataApproval? dataApproval = null)
    {
        RequireReady(projectId, assessmentId, planHash, dataApproval, null);
        if (tracker.IsBusy(projectId)) throw EngineErrors.RunInProgress();
    }

    /// <summary>A impressão do plano de dados de teste da avaliação; nula quando ela não tem plano de dados.</summary>
    public string? DataPlanHash(string projectId, string assessmentId) => data?.GetPlan(projectId, assessmentId)?.Hash;

    /// <summary>A execução em curso desta avaliação, pelo id; nula quando não há.</summary>
    public string? ActiveRun(string assessmentId) => _running.TryGetValue(assessmentId, out var running) ? running.RunId : null;

    /// <summary>Interrompe a execução em curso e deixa a avaliação aberta. Sem execução em curso não faz nada.</summary>
    public void StopRun(string projectId, string assessmentId) => CancelRun(projectId, assessmentId);

    /// <param name="dataApproval">A aprovação do plano de dados de teste. Havendo plano de dados na avaliação, sem ela a execução não roda.</param>
    /// <param name="liveView">A pessoa pediu para acompanhar a página: o motor guarda os últimos quadros na memória, e só lá.</param>
    /// <param name="viewport">Um dos tamanhos de <see cref="BrowserViewports"/>; nulo vale o padrão. Qualquer outro valor é recusado antes de a execução começar.</param>
    public RunHandle Start(string projectId, string assessmentId, string planHash, IReadOnlyList<string> confirmedScenarios, DataApproval? dataApproval = null, bool liveView = false, string? viewport = null)
    {
        var (record, plan, size, useData) = RequireReady(projectId, assessmentId, planHash, dataApproval, viewport);
        if (!tracker.TryStart(projectId, RunKinds.Assessment, out var run) || run is null) throw EngineErrors.RunInProgress();

        var journal = new RunJournal { RunId = run.RunId, ProjectId = projectId, Kind = RunKinds.Assessment, State = RunStates.Running, StartedAt = clock.UtcNow };
        RunJournalRecorder recorder;
        try
        {
            runs.SaveJournal(journal);
            run.Recorder = evt => runs.AppendEvent(run.ProjectId, run.RunId, evt);
            recorder = new RunJournalRecorder(run, journal, runs);
            // Mandar executar o plano é a aprovação dele: a versão aprovada fica guardada como foi, antes de qualquer passo rodar.
            var (versions, approved, created) = PlanVersions.Approve(artifacts.FindPlanVersions(projectId, record.Id), plan, clock.UtcNow);
            if (created)
            {
                artifacts.SavePlanVersions(projectId, record.Id, versions);
                audit.Record(AuditActions.QualityAssessmentPlanApproved, new JsonObject
                {
                    ["projectId"] = projectId, ["assessmentId"] = record.Id, ["planHash"] = approved.Hash, ["version"] = approved.Number, ["scenarios"] = approved.Scenarios.Count
                });
            }
        }
        catch (Exception)
        {
            // Sem o diário a execução não começa, e o projeto não pode ficar com a vaga ocupada.
            run.Complete(RunStates.Failed, null);
            throw;
        }
        var confirmed = confirmedScenarios.Where(id => plan.Plan.Scenarios.Any(scenario => scenario.Id == id)).ToHashSet(StringComparer.Ordinal);
        _running[record.Id] = (projectId, run.RunId);
        var timeline = new ExecutionTimeline(clock);
        _timelines[record.Id] = timeline;

        run.Start(async () =>
        {
            assessments.SetStage(projectId, record.Id, StageNames.Approval, StageStates.Done, null);
            assessments.SetStage(projectId, record.Id, StageNames.Execution, StageStates.Running, null);
            assessments.SetStage(projectId, record.Id, StageNames.Report, StageStates.Pending, null);
            audit.Record(AuditActions.QualityAssessmentRunStarted, new JsonObject
            {
                ["projectId"] = projectId, ["assessmentId"] = record.Id, ["runId"] = run.RunId, ["planHash"] = plan.Hash,
                ["environmentKind"] = record.Environment.Kind, ["liveView"] = liveView && frames is not null, ["confirmedScenarios"] = new JsonArray([.. confirmed.Order(StringComparer.Ordinal).Select(id => (JsonNode?)id)])
            });
            run.SetState(RunStates.Running, "Executando o plano no navegador.");
            // Tudo o que depende do fim da execução acontece antes de run.completed: quem recebe o evento já encontra as
            // etapas, o resultado e a memória no estado final.
            void ReleaseCredentials()
            {
                if (secrets.Discard(record.Id))
                    audit.Record(AuditActions.QualityAssessmentCredentialsDiscarded, new JsonObject { ["projectId"] = projectId, ["assessmentId"] = record.Id, ["reason"] = "run_finished" });
            }

            DataPreparation? dataRun = null;

            // As linhas que o Spock criou no banco de teste saem antes de o relatório nascer: ele diz o que foi criado e o que foi limpo.
            async Task FinishData()
            {
                if (dataRun is null || data is null) return;
                var prepared = dataRun;
                dataRun = null;
                try
                {
                    await data.CleanupAsync(prepared, CancellationToken.None);
                }
                catch (Exception failure) when (failure is not OutOfMemoryException)
                {
                    // O inventário já está gravado: a pessoa pode limpar pela tela. O relatório vai dizer o que restou.
                }
                data.ReleaseWriteCredentials(projectId, record.Id);
                var inventory = data.FindInventory(projectId, record.Id);
                var left = TestDataService.Cleanable(inventory);
                assessments.SetStage(projectId, record.Id, StageNames.Data,
                    left > 0 ? StageStates.Failed : inventory?.PrepareCode is not null ? StageStates.Failed : StageStates.Done,
                    left > 0 ? $"{left} linha(s) criadas pelo Spock continuam no banco de teste. Limpe pela tela de dados de teste."
                        : inventory?.PrepareCode);
            }

            async Task End(ExecutionRecord finished, string state, string? error)
            {
                ReleaseCredentials();
                await FinishData();
                Conclude(projectId, record.Id, run.RunId, plan.Hash, finished);
                Finish(journal, state, error);
                run.Complete(state, Result(record.Id, finished));
            }

            try
            {
                if (useData)
                {
                    assessments.SetStage(projectId, record.Id, StageNames.Data, StageStates.Running, null);
                    run.SetState(RunStates.Running, "Criando os dados de teste no banco de teste.");
                    dataRun = await data!.PrepareAsync(record, run.RunId, run.Cancellation.Token);
                    if (dataRun.FailureCode is { } dataFailure)
                    {
                        // Os cenários dependem dos dados: sem eles, nenhum roda. O resultado anterior sai, para não passar por este.
                        artifacts.ClearExecution(projectId, record.Id);
                        await End(FailedRecord(projectId, record.Id, run.RunId, plan, timeline, ExecutionStates.Failed, dataFailure), RunStates.Failed, dataFailure);
                        return;
                    }
                    run.SetState(RunStates.Running, "Executando o plano no navegador.");
                }
                // O quadro de uma execução anterior sai em toda execução nova, peça ou não a visualização.
                var sink = frames?.Begin(record.Id);
                var pause = pauses?.Begin(record.Id);
                var finished = await executor.RunAsync(new ExecutionRequest(record, plan, run.RunId, confirmed, new JournalProgress(recorder), ReleaseCredentials, liveView ? sink : null, pause, size, timeline, EvidenceImages: true), run.Cancellation.Token);
                await End(finished, RunStateOf(finished), finished.State == ExecutionStates.Failed ? finished.Code : null);
            }
            catch (OperationCanceledException)
            {
                await End(FailedRecord(projectId, record.Id, run.RunId, plan, timeline, ExecutionStates.Cancelled, ExecutionCodes.RunCancelled), RunStates.Cancelled, null);
            }
            catch (Exception failure) when (failure is not OutOfMemoryException && run.Cancellation.IsCancellationRequested)
            {
                // Cancelar ou apagar a avaliação no meio derruba a gravação do executor: isso é cancelamento, não falha.
                await End(FailedRecord(projectId, record.Id, run.RunId, plan, timeline, ExecutionStates.Cancelled, ExecutionCodes.RunCancelled), RunStates.Cancelled, null);
            }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            {
                // Só o código: a mensagem de um erro de navegador pode trazer o que estava na tela.
                await End(FailedRecord(projectId, record.Id, run.RunId, plan, timeline, ExecutionStates.Failed, ExecutionCodes.InternalError), RunStates.Failed, ExecutionCodes.InternalError);
            }
            finally
            {
                // Terminou, de qualquer jeito: a pausa não pode sobrar para a execução seguinte.
                pauses?.Clear(record.Id);
                _timelines.TryRemove(record.Id, out _);
                _running.TryRemove(record.Id, out _);
            }
        });
        return run;
    }

    // Cancelar a avaliação cancela a execução em curso, e a execução cancelada solta as credenciais.
    public AssessmentView Cancel(string projectId, string assessmentId)
    {
        CancelRun(projectId, assessmentId);
        return assessments.Cancel(projectId, assessmentId);
    }

    public void Remove(string projectId, string assessmentId)
    {
        CancelRun(projectId, assessmentId);
        assessments.Remove(projectId, assessmentId);
        frames?.Clear(assessmentId);
    }

    // O quadro mais novo da execução em curso, ou, com afterSeq, o próximo que quem lê ainda não tem. Vem da memória, e quem lê precisa
    // ser do projeto da avaliação.
    public LiveFrame? GetFrame(string projectId, string assessmentId, long? afterSeq)
    {
        var view = assessments.Detail(projectId, assessmentId);
        return frames?.Next(view.Assessment.Id, afterSeq);
    }

    /// <summary>
    /// A imagem de uma evidência (PNG) desta avaliação, pelo arquivo que o resultado registrou. Só lê o que o resultado aponta e que ainda
    /// confere com o hash: um caminho qualquer não abre arquivo nenhum.
    /// </summary>
    public EvidenceImage GetEvidenceImage(string projectId, string assessmentId, string file)
    {
        var view = assessments.Detail(projectId, assessmentId);
        var evidence = artifacts.FindExecution(projectId, view.Assessment.Id)?.Scenarios?.SelectMany(scenario => scenario.Evidence)
            .FirstOrDefault(item => item.Kind == "screenshot" && item.File == file)
            ?? throw new EngineException(ExecutionErrors.EvidenceNotFound, "Esta avaliação não tem essa imagem.");
        var bytes = artifacts.ReadEvidence(projectId, view.Assessment.Id, evidence)
            ?? throw new EngineException(ExecutionErrors.EvidenceNotFound, "A imagem não está mais no disco ou não confere com o hash registrado.");
        return new EvidenceImage("image/png", bytes, evidence.Sha256);
    }

    /// <summary>Pausa ou retoma a execução em curso desta avaliação. O passo que roda agora termina; o seguinte espera.</summary>
    public bool SetPaused(string projectId, string assessmentId, bool paused)
    {
        var view = assessments.Detail(projectId, assessmentId);
        // O projeto precisa ser o da execução: o id sozinho não dá a ninguém o direito de pausar a de outro projeto.
        if (!_running.TryGetValue(view.Assessment.Id, out var running) || running.ProjectId != projectId)
            throw new EngineException(ExecutionErrors.NotRunning, "Esta avaliação não tem uma execução em andamento.");
        var before = pauses?.IsPaused(view.Assessment.Id) ?? false;
        pauses?.Set(view.Assessment.Id, paused);
        var now = pauses?.IsPaused(view.Assessment.Id) ?? false;
        // Só uma mudança de estado é um fato: pedir a pausa de quem já está pausado não entra na linha do tempo nem na auditoria.
        if (now != before)
        {
            _timelines.TryGetValue(view.Assessment.Id, out var timeline);
            timeline?.Add(now ? TimelineKinds.Paused : TimelineKinds.Resumed);
            audit.Record(now ? AuditActions.QualityAssessmentRunPaused : AuditActions.QualityAssessmentRunResumed, new JsonObject
            {
                ["projectId"] = projectId, ["assessmentId"] = view.Assessment.Id, ["runId"] = running.RunId
            });
        }
        return now;
    }

    public bool IsPaused(string projectId, string assessmentId)
    {
        var view = assessments.Detail(projectId, assessmentId);
        return pauses?.IsPaused(view.Assessment.Id) ?? false;
    }

    private void CancelRun(string projectId, string assessmentId)
    {
        // O projeto precisa ser o da execução: o id sozinho não dá a ninguém o direito de cancelar a de outro projeto.
        if (_running.TryGetValue(assessmentId, out var running) && running.ProjectId == projectId) tracker.Cancel(running.RunId);
    }

    private void Conclude(string projectId, string assessmentId, string runId, string planHash, ExecutionRecord finished)
    {
        var (execution, judgment) = finished.State switch
        {
            ExecutionStates.Finished => (new AssessmentStage(StageNames.Execution, StageStates.Done, null), new AssessmentStage(StageNames.Judgment, StageStates.Done, null)),
            ExecutionStates.Cancelled => (new AssessmentStage(StageNames.Execution, StageStates.Skipped, "A execução foi cancelada."), new AssessmentStage(StageNames.Judgment, StageStates.Pending, null)),
            _ => (new AssessmentStage(StageNames.Execution, StageStates.Failed, finished.Code), new AssessmentStage(StageNames.Judgment, StageStates.Pending, null))
        };
        assessments.SetStage(projectId, assessmentId, execution.Name, execution.State, execution.Reason);
        assessments.SetStage(projectId, assessmentId, judgment.Name, judgment.State, judgment.Reason);
        WriteReport(projectId, assessmentId, finished);
        audit.Record(AuditActions.QualityAssessmentRunFinished, new JsonObject
        {
            ["projectId"] = projectId,
            ["assessmentId"] = assessmentId,
            ["runId"] = runId,
            ["planHash"] = planHash,
            ["state"] = finished.State,
            ["passed"] = finished.Totals.Passed,
            ["failed"] = finished.Totals.Failed,
            ["blocked"] = finished.Totals.Blocked,
            ["inconclusive"] = finished.Totals.Inconclusive,
            ["notRun"] = finished.Totals.NotRun
        });
    }

    // O inventário só entra no relatório da execução que o criou: um inventário de uma execução anterior não descreve esta.
    private DataInventory? InventoryOf(string projectId, string assessmentId, ExecutionRecord execution) =>
        data?.FindInventory(projectId, assessmentId) is { } inventory && inventory.RunId == execution.RunId ? inventory : null;

    /// <summary>Refaz o relatório da última execução com o inventário de agora: a limpeza feita depois pela pessoa muda o que o relatório diz.</summary>
    public void RefreshReport(string projectId, string assessmentId)
    {
        if (artifacts.FindExecution(projectId, assessmentId) is { State: not ExecutionStates.Running } execution) WriteReport(projectId, assessmentId, execution);
    }

    // O relatório sai de toda execução que acaba, inclusive a cancelada e a que falhou: quem lê precisa saber o que não rodou.
    private void WriteReport(string projectId, string assessmentId, ExecutionRecord finished)
    {
        try
        {
            if (assessments.Find(projectId, assessmentId) is not { } record) return;
            artifacts.SaveReport(projectId, assessmentId, AssessmentReportRenderer.Render(record, finished, artifacts.FindPlan(projectId, assessmentId), InventoryOf(projectId, assessmentId, finished), artifacts.FindPlanVersions(projectId, assessmentId), artifacts.FindSurface(projectId, assessmentId)));
            assessments.SetStage(projectId, assessmentId, StageNames.Report, StageStates.Done, null);
        }
        catch (InvalidOperationException)
        {
            // A avaliação foi apagada no meio: não há onde gravar, e não deve renascer.
        }
    }

    // Quando o executor não chegou a gravar o fim, o motor grava: um resultado "em andamento" para sempre seria mentira.
    private ExecutionRecord FailedRecord(string projectId, string assessmentId, string runId, StoredPlan plan, ExecutionTimeline timeline, string state, string code)
    {
        var current = artifacts.FindExecution(projectId, assessmentId);
        var done = current?.Scenarios ?? [];
        var scenarios = new List<ScenarioResult>(done);
        scenarios.AddRange(plan.Plan.Scenarios.Skip(done.Count).Select(scenario => new ScenarioResult(scenario.Id, scenario.Title, ScenarioStates.NotRun, code, ScenarioJudge.Reason(code), [], [], [])));
        // Quando o executor já fechou a linha do tempo, esta chamada não repete o fim.
        timeline.Finish(state, code);
        var record = new ExecutionRecord(ExecutionContract.Version, assessmentId, runId, plan.Hash, state, current?.StartedAt ?? clock.UtcNow, clock.UtcNow, code,
            scenarios, ExecutionTotals.Of(scenarios), current?.Limitations ?? [], timeline.Snapshot());
        try
        {
            artifacts.SaveExecution(projectId, assessmentId, record);
        }
        catch (InvalidOperationException)
        {
            // A avaliação foi apagada no meio: não há onde gravar, e não deve renascer.
        }
        return record;
    }

    private static string RunStateOf(ExecutionRecord record) => record.State switch
    {
        ExecutionStates.Cancelled => RunStates.Cancelled,
        ExecutionStates.Failed => RunStates.Failed,
        _ => record.Totals.Failed + record.Totals.Blocked + record.Totals.Inconclusive + record.Totals.NotRun > 0 ? RunStates.CompletedWithLimitations : RunStates.Completed
    };

    private void Finish(RunJournal journal, string state, string? error)
    {
        journal.State = state;
        journal.Error = error;
        journal.FinishedAt = clock.UtcNow;
        runs.SaveJournal(journal);
    }

    private static JsonObject Result(string assessmentId, ExecutionRecord record) => new()
    {
        ["kind"] = RunKinds.Assessment,
        ["assessmentId"] = assessmentId,
        ["planHash"] = record.PlanHash,
        ["state"] = record.State,
        ["code"] = record.Code,
        ["totals"] = IntegrationJson.Node(record.Totals)
    };

    private sealed class JournalProgress(RunJournalRecorder recorder) : IExecutionProgress
    {
        private JournalStep? _current;

        public void ScenarioStarted(int index, int total, PlanScenario scenario) =>
            _current = recorder.BeginStep(scenario.Id, $"{scenario.Title} ({index + 1} de {total})");

        public void ScenarioFinished(ScenarioResult result)
        {
            if (_current is null) return;
            recorder.CompleteStep(_current, result.State == ScenarioStates.Passed ? StepStatus.Completed : StepStatus.Failed, result.Code is null ? result.State : $"{result.State}: {result.Code}");
            _current = null;
        }
    }
}
