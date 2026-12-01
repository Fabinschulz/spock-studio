using Mariliz.Application.Execution;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Workflows;

// Uma execução "em andamento" ao subir perdeu o processo que a tocava e não vai terminar sozinha: vira falha. Só running é tocado: awaiting_approval continua retomável e o harness tem recuperação própria. O motor é único por pasta de dados, então nenhuma execução running pertence a outro processo vivo.
public static class WorkflowRecovery
{
    public const string EngineRestarted = "ENGINE_RESTARTED";

    // Roda na partida, antes de qualquer pedido: um arquivo travado ou somente leitura não pode impedir o motor de subir. O que
    // falhou fica como estava, é avisado em onSkipped e a varredura segue; a próxima partida tenta de novo.
    public static int MarkInterrupted(IRunStore store, IClock clock, Action<string>? onSkipped = null)
    {
        var count = 0;
        foreach (var projectId in Listed(store.ListProjectIds, "A lista de projetos", onSkipped))
        {
            foreach (var runId in Listed(() => store.ListRunIds(projectId), $"A lista de execuções do projeto {projectId}", onSkipped))
            {
                try
                {
                    if (Mark(store, clock, projectId, runId)) count++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    onSkipped?.Invoke($"O diário da execução {runId} do projeto {projectId} não pôde ser lido ou gravado ({ex.GetType().Name}); ela não foi conferida nesta partida.");
                }
            }
        }
        return count;
    }

    private static bool Mark(IRunStore store, IClock clock, string projectId, string runId)
    {
        if (store.LoadJournal(projectId, runId) is not { Kind: WorkflowService.Kind, State: RunStates.Running } journal) return false;

        ActionGovernance.SkipPending(journal);
        journal.State = RunStates.Failed;
        journal.FinishedAt = clock.UtcNow;
        journal.Error = EngineRestarted;
        store.SaveJournal(journal);
        return true;
    }

    private static IReadOnlyList<string> Listed(Func<IReadOnlyList<string>> list, string what, Action<string>? onSkipped)
    {
        try
        {
            return list();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            onSkipped?.Invoke($"{what} não pôde ser lida ({ex.GetType().Name}); a conferência fica para a próxima partida.");
            return [];
        }
    }
}
