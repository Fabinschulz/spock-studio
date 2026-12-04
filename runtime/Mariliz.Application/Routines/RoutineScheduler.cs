using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Routines;

/// <summary>
/// Dispara rotinas por intervalo ou por evento interno enquanto o motor está vivo.
/// Não há serviço do sistema operacional: com o app fechado nada roda.
/// </summary>
public sealed class RoutineScheduler(RoutineService routines, IRoutineStore store, WorkspaceAuthorizer workspace, IClock clock)
{
    public static readonly IReadOnlyList<int> Intervals = [1, 6, 12, 24, 168];

    /// <summary>Roda as rotinas de intervalo vencidas. Projeto ocupado fica para a próxima volta.</summary>
    public int RunDue()
    {
        var ran = 0;
        foreach (var routine in store.All().Where(IsDueInterval))
        {
            if (!workspace.TryGetRoot(routine.ProjectId, out _)) continue;
            if (TryStart(routine, RoutineTriggers.Interval)) ran++;
        }
        return ran;
    }

    /// <summary>Dispara rotinas ativas que escutam o evento informado neste projeto.</summary>
    public int HandleEvent(string projectId, string eventKind)
    {
        if (string.IsNullOrWhiteSpace(projectId) || string.IsNullOrWhiteSpace(eventKind)) return 0;
        if (!RoutineEventKinds.All.Contains(eventKind)) return 0;
        var ran = 0;
        foreach (var routine in store.All().Where(item =>
                     item.Enabled
                     && item.ProjectId == projectId
                     && item.Trigger == RoutineTriggers.Event
                     && item.EventKind == eventKind))
        {
            if (TryStart(routine, RoutineTriggers.Event, eventKind)) ran++;
        }
        return ran;
    }

    private bool TryStart(RoutineDefinition routine, string triggerOrigin, string? triggerDetail = null)
    {
        try
        {
            var run = routines.Start(routine.ProjectId, routine.Id, triggerOrigin, triggerDetail);
            MarkTriggered(routine);
            // A execução segue em background no RunHandle; só registramos o disparo.
            _ = run.Completion;
            return true;
        }
        catch (EngineException ex) when (ex.Code is "RUN_IN_PROGRESS" or "ROUTINE_DISABLED" or "ROUTINE_NOT_BOUND")
        {
            return false;
        }
        catch (EngineException)
        {
            MarkTriggered(routine);
            return false;
        }
    }

    private void MarkTriggered(RoutineDefinition routine)
    {
        routine.LastTriggeredAt = clock.UtcNow;
        store.Save(routine);
    }

    private bool IsDueInterval(RoutineDefinition routine)
    {
        if (!routine.Enabled || routine.Trigger != RoutineTriggers.Interval) return false;
        if (routine.IntervalHours is not int hours || !Intervals.Contains(hours)) return false;
        var anchor = routine.LastTriggeredAt ?? routine.UpdatedAt;
        return anchor.AddHours(routine.LastTriggeredAt is null ? 0 : hours) <= clock.UtcNow;
    }
}
