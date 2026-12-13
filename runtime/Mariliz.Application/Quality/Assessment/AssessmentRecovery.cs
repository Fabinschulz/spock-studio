using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Assessment.Data;

namespace Mariliz.Application.Quality.Assessment;

/// <summary>
/// Uma execução que a queda do motor deixou "em andamento" não vai terminar. Na subida, o diário vira falha e o resultado vira
/// interrompido: o cenário que estava rodando fica inconclusivo e os que não começaram ficam não executados. A credencial já
/// não existe: estava só na memória.
/// </summary>
public static class AssessmentRecovery
{
    public static int MarkInterrupted(IRunStore runs, IAssessmentStore store, IAssessmentArtifacts artifacts, IClock clock, Action<string>? onSkipped = null, IAssessmentDataStore? data = null)
    {
        var count = 0;
        foreach (var projectId in runs.ListProjectIds())
        {
            try
            {
                foreach (var runId in runs.ListRunIds(projectId))
                {
                    if (runs.LoadJournal(projectId, runId) is not { Kind: RunKinds.Assessment, State: RunStates.Running } journal) continue;
                    journal.State = RunStates.Failed;
                    journal.Error = ExecutionCodes.EngineRestarted;
                    journal.FinishedAt = clock.UtcNow;
                    runs.SaveJournal(journal);
                    count++;
                }
                foreach (var record in store.List(projectId))
                    if (artifacts.FindExecution(projectId, record.Id) is { State: ExecutionStates.Running } execution)
                        Interrupt(projectId, record, execution, store, artifacts, clock, data);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                onSkipped?.Invoke($"Avaliação do projeto {projectId} não pôde ser recuperada: {failure.GetType().Name}.");
            }
        }
        return count;
    }

    private static void Interrupt(string projectId, AssessmentRecord record, ExecutionRecord execution, IAssessmentStore store, IAssessmentArtifacts artifacts, IClock clock, IAssessmentDataStore? data)
    {
        var scenarios = new List<ScenarioResult>(execution.Scenarios);
        if (artifacts.FindPlan(projectId, record.Id) is { } plan)
        {
            var missing = plan.Plan.Scenarios.Skip(scenarios.Count).ToList();
            for (var index = 0; index < missing.Count; index++)
            {
                // Os cenários rodam um por vez: o primeiro que falta é o que estava em curso, e não se sabe como terminou.
                var state = index == 0 ? ScenarioStates.Inconclusive : ScenarioStates.NotRun;
                scenarios.Add(new ScenarioResult(missing[index].Id, missing[index].Title, state, ExecutionCodes.EngineRestarted,
                    ScenarioJudge.Reason(ExecutionCodes.EngineRestarted), [], [], []));
            }
        }
        var interrupted = execution with
        {
            State = ExecutionStates.Interrupted,
            FinishedAt = clock.UtcNow,
            Code = ExecutionCodes.EngineRestarted,
            Scenarios = scenarios,
            Totals = ExecutionTotals.Of(scenarios)
        };
        artifacts.SaveExecution(projectId, record.Id, interrupted);
        // Quem abrir a avaliação depois da queda encontra o relatório do que rodou e do que não rodou, e do que ficou criado no banco.
        var inventory = data?.FindInventory(projectId, record.Id) is { } found && found.RunId == execution.RunId ? found : null;
        artifacts.SaveReport(projectId, record.Id, AssessmentReportRenderer.Render(record, interrupted, artifacts.FindPlan(projectId, record.Id), inventory, artifacts.FindPlanVersions(projectId, record.Id), artifacts.FindSurface(projectId, record.Id)));
        store.Save(record with
        {
            UpdatedAt = clock.UtcNow,
            Stages =
            [
                .. record.Stages.Select(stage => stage.Name switch
                {
                    StageNames.Execution => new AssessmentStage(stage.Name, StageStates.Failed, ExecutionCodes.EngineRestarted),
                    StageNames.Report => new AssessmentStage(stage.Name, StageStates.Done, null),
                    _ => stage
                })
            ]
        });
    }
}
