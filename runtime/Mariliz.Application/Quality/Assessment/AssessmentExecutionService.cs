using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;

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
    IAuditLog audit)
{
    private ConcurrentDictionary<string, (string ProjectId, string RunId)> _running => assessments.Running;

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
    public AssessmentHistory History(string projectId)
    {
        var items = new List<AssessmentHistoryItem>();
        var totals = new List<ScenarioResult>();
        foreach (var record in assessments.List(projectId, QualityAssessmentService.MaxStored))
        {
            var execution = artifacts.FindExecution(projectId, record.Id);
            if (execution is { State: not ExecutionStates.Running }) totals.AddRange(execution.Scenarios);
            items.Add(new AssessmentHistoryItem(record.Id, record.CreatedAt, record.State, record.Environment.Kind, record.Environment.BaseUrl, execution?.State,
                execution?.FinishedAt, execution?.Totals, artifacts.FindReport(projectId, record.Id) is not null));
        }
        var counts = new AssessmentHistoryCounts(items.Count, items.Count(item => item.State == AssessmentStates.Open), items.Count(item => item.State == AssessmentStates.Cancelled),
            items.Count(item => item.ExecutionState is not null and not ExecutionStates.Running), ExecutionTotals.Of(totals));
        return new AssessmentHistory(counts, items);
    }

    public RunHandle Start(string projectId, string assessmentId, string planHash, IReadOnlyList<string> confirmedScenarios)
    {
        var record = assessments.RequireOpen(projectId, assessmentId);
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
        if (!tracker.TryStart(projectId, RunKinds.Assessment, out var run) || run is null) throw EngineErrors.RunInProgress();

        var journal = new RunJournal { RunId = run.RunId, ProjectId = projectId, Kind = RunKinds.Assessment, State = RunStates.Running, StartedAt = clock.UtcNow };
        RunJournalRecorder recorder;
        try
        {
            runs.SaveJournal(journal);
            run.Recorder = evt => runs.AppendEvent(run.ProjectId, run.RunId, evt);
            recorder = new RunJournalRecorder(run, journal, runs);
        }
        catch (Exception)
        {
            // Sem o diário a execução não começa, e o projeto não pode ficar com a vaga ocupada.
            run.Complete(RunStates.Failed, null);
            throw;
        }
        var confirmed = confirmedScenarios.Where(id => plan.Plan.Scenarios.Any(scenario => scenario.Id == id)).ToHashSet(StringComparer.Ordinal);
        _running[record.Id] = (projectId, run.RunId);

        run.Start(async () =>
        {
            assessments.SetStage(projectId, record.Id, StageNames.Approval, StageStates.Done, null);
            assessments.SetStage(projectId, record.Id, StageNames.Execution, StageStates.Running, null);
            assessments.SetStage(projectId, record.Id, StageNames.Report, StageStates.Pending, null);
            audit.Record(AuditActions.QualityAssessmentRunStarted, new JsonObject
            {
                ["projectId"] = projectId, ["assessmentId"] = record.Id, ["runId"] = run.RunId, ["planHash"] = plan.Hash,
                ["environmentKind"] = record.Environment.Kind, ["confirmedScenarios"] = new JsonArray([.. confirmed.Order(StringComparer.Ordinal).Select(id => (JsonNode?)id)])
            });
            run.SetState(RunStates.Running, "Executando o plano no navegador.");
            // Tudo o que depende do fim da execução acontece antes de run.completed: quem recebe o evento já encontra as
            // etapas, o resultado e a memória no estado final.
            void ReleaseCredentials()
            {
                if (secrets.Discard(record.Id))
                    audit.Record(AuditActions.QualityAssessmentCredentialsDiscarded, new JsonObject { ["projectId"] = projectId, ["assessmentId"] = record.Id, ["reason"] = "run_finished" });
            }

            void End(ExecutionRecord finished, string state, string? error)
            {
                ReleaseCredentials();
                Conclude(projectId, record.Id, run.RunId, plan.Hash, finished);
                Finish(journal, state, error);
                run.Complete(state, Result(record.Id, finished));
            }

            try
            {
                var finished = await executor.RunAsync(new ExecutionRequest(record, plan, run.RunId, confirmed, new JournalProgress(recorder), ReleaseCredentials), run.Cancellation.Token);
                End(finished, RunStateOf(finished), finished.State == ExecutionStates.Failed ? finished.Code : null);
            }
            catch (OperationCanceledException)
            {
                End(FailedRecord(projectId, record.Id, run.RunId, plan, ExecutionStates.Cancelled, ExecutionCodes.RunCancelled), RunStates.Cancelled, null);
            }
            catch (Exception failure) when (failure is not OutOfMemoryException && run.Cancellation.IsCancellationRequested)
            {
                // Cancelar ou apagar a avaliação no meio derruba a gravação do executor: isso é cancelamento, não falha.
                End(FailedRecord(projectId, record.Id, run.RunId, plan, ExecutionStates.Cancelled, ExecutionCodes.RunCancelled), RunStates.Cancelled, null);
            }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            {
                // Só o código: a mensagem de um erro de navegador pode trazer o que estava na tela.
                End(FailedRecord(projectId, record.Id, run.RunId, plan, ExecutionStates.Failed, ExecutionCodes.InternalError), RunStates.Failed, ExecutionCodes.InternalError);
            }
            finally
            {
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

    // O relatório sai de toda execução que acaba, inclusive a cancelada e a que falhou: quem lê precisa saber o que não rodou.
    private void WriteReport(string projectId, string assessmentId, ExecutionRecord finished)
    {
        try
        {
            if (assessments.Find(projectId, assessmentId) is not { } record) return;
            artifacts.SaveReport(projectId, assessmentId, AssessmentReportRenderer.Render(record, finished, artifacts.FindPlan(projectId, assessmentId)));
            assessments.SetStage(projectId, assessmentId, StageNames.Report, StageStates.Done, null);
        }
        catch (InvalidOperationException)
        {
            // A avaliação foi apagada no meio: não há onde gravar, e não deve renascer.
        }
    }

    // Quando o executor não chegou a gravar o fim, o motor grava: um resultado "em andamento" para sempre seria mentira.
    private ExecutionRecord FailedRecord(string projectId, string assessmentId, string runId, StoredPlan plan, string state, string code)
    {
        var current = artifacts.FindExecution(projectId, assessmentId);
        var done = current?.Scenarios ?? [];
        var scenarios = new List<ScenarioResult>(done);
        scenarios.AddRange(plan.Plan.Scenarios.Skip(done.Count).Select(scenario => new ScenarioResult(scenario.Id, scenario.Title, ScenarioStates.NotRun, code, ScenarioJudge.Reason(code), [], [], [])));
        var record = new ExecutionRecord(ExecutionContract.Version, assessmentId, runId, plan.Hash, state, current?.StartedAt ?? clock.UtcNow, clock.UtcNow, code,
            scenarios, ExecutionTotals.Of(scenarios), current?.Limitations ?? []);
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
