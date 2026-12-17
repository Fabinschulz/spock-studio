using System.Text.Json.Nodes;
using Mariliz.Application.Boot;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;

namespace Mariliz.Application.Routines;

/// <summary>
/// Rotinas reutilizáveis do projeto: grava definições e executa sequências de capacidades Direct já existentes.
/// Nesta entrega só há gatilho manual e passos de leitura ou preparação; alteração no projeto continua nas telas próprias.
/// </summary>
public sealed class RoutineService(
    WorkspaceAuthorizer workspace,
    CapabilityRegistry registry,
    IRoutineStore store,
    RunTracker tracker,
    IRunStore runs,
    IClock clock)
{
    public const int MaxName = 120;
    public const int MaxDescription = 500;
    public const int MaxSteps = 12;
    public const int MaxRoutinesPerProject = 50;

    /// <summary>Mesmo caminho que o Boot: só métodos Direct do catálogo.</summary>
    public delegate Task<JsonObject> Dispatch(string method, JsonObject parameters, CancellationToken ct);

    private Dispatch? _dispatch;

    public void BindEngine(Dispatch dispatch)
    {
        if (_dispatch is not null) throw new InvalidOperationException("As rotinas já estão ligadas ao motor.");
        _dispatch = dispatch;
    }

    public IReadOnlyList<RoutineDefinition> List(string projectId)
    {
        RequireProject(projectId);
        return store.List(projectId);
    }

    public RoutineDefinition Get(string projectId, string routineId)
    {
        RequireProject(projectId);
        return store.Find(projectId, routineId) ?? throw RoutineErrors.NotFound();
    }

    public IReadOnlyList<RoutineTemplate> Templates() => RoutineTemplates.All;

    public IReadOnlyList<RoutineStepOption> StepCatalog()
    {
        return registry.All
            .Where(IsAllowedStep)
            .OrderBy(item => item.Domain, StringComparer.Ordinal)
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .Select(item => new RoutineStepOption(
                item.Id,
                item.Name,
                item.Description,
                item.Domain,
                item.Method!,
                BootPlanner.OperationLabel(item.Operation)))
            .ToList();
    }

    public RoutineDefinition Save(string projectId, RoutineDraft draft)
    {
        RequireProject(projectId);
        var name = RequireName(draft.Name);
        var description = CleanDescription(draft.Description);
        var steps = NormalizeSteps(draft.Steps);
        if (steps.Count == 0) throw RoutineErrors.Invalid("A rotina precisa de ao menos um passo.");
        if (steps.Count > MaxSteps) throw RoutineErrors.Invalid($"A rotina aceita no máximo {MaxSteps} passos.");

        var trigger = NormalizeTrigger(draft.Trigger, draft.IntervalHours, draft.EventKind);
        RoutineDefinition routine;
        if (string.IsNullOrWhiteSpace(draft.Id))
        {
            if (store.List(projectId).Count >= MaxRoutinesPerProject)
                throw RoutineErrors.Invalid($"Este projeto já tem {MaxRoutinesPerProject} rotinas.");
            var now = clock.UtcNow;
            routine = new RoutineDefinition
            {
                Id = NewId(),
                ProjectId = projectId,
                Name = name,
                Description = description,
                Trigger = trigger.Trigger,
                IntervalHours = trigger.IntervalHours,
                EventKind = trigger.EventKind,
                Enabled = draft.Enabled ?? true,
                Version = 1,
                Steps = steps,
                CreatedAt = now,
                UpdatedAt = now
            };
        }
        else
        {
            var existing = store.Find(projectId, draft.Id) ?? throw RoutineErrors.NotFound();
            routine = existing;
            routine.Name = name;
            routine.Description = description;
            routine.Enabled = draft.Enabled ?? existing.Enabled;
            routine.Steps = steps;
            routine.Version = existing.Version + 1;
            routine.UpdatedAt = clock.UtcNow;
            routine.Trigger = trigger.Trigger;
            routine.IntervalHours = trigger.IntervalHours;
            routine.EventKind = trigger.EventKind;
        }

        store.Save(routine);
        return Get(projectId, routine.Id);
    }

    public RoutineDefinition Duplicate(string projectId, string routineId)
    {
        var source = Get(projectId, routineId);
        return Save(projectId, new RoutineDraft(
            null,
            Truncate($"{source.Name} (cópia)", MaxName),
            source.Description,
            true,
            source.Steps.Select(step => new RoutineStepDraft(null, step.CapabilityId, step.Input, step.OnFailure, step.RetryLimit)).ToList(),
            source.Trigger,
            source.IntervalHours,
            source.EventKind));
    }

    public RoutineDefinition SetEnabled(string projectId, string routineId, bool enabled)
    {
        var routine = Get(projectId, routineId);
        if (routine.Enabled == enabled) return routine;
        routine.Enabled = enabled;
        routine.Version += 1;
        routine.UpdatedAt = clock.UtcNow;
        store.Save(routine);
        return Get(projectId, routineId);
    }

    public void Delete(string projectId, string routineId)
    {
        RequireProject(projectId);
        if (store.Find(projectId, routineId) is null) throw RoutineErrors.NotFound();
        store.Remove(projectId, routineId);
    }

    public RoutineDefinition CreateFromTemplate(string projectId, string templateId)
    {
        var template = RoutineTemplates.Find(templateId) ?? throw RoutineErrors.Invalid("Modelo de rotina desconhecido.");
        return Save(projectId, new RoutineDraft(
            null,
            template.Name,
            template.Description,
            true,
            template.Steps.Select(step => new RoutineStepDraft(null, step.CapabilityId, step.Input, step.OnFailure, step.RetryLimit)).ToList()));
    }

    public RunHandle Start(string projectId, string routineId, string? triggerOrigin = null, string? triggerDetail = null)
    {
        var routine = Get(projectId, routineId);
        if (!routine.Enabled) throw RoutineErrors.Disabled();
        if (_dispatch is null) throw new EngineException("ROUTINE_NOT_BOUND", "As rotinas não estão ligadas ao motor.");
        if (!tracker.TryStart(projectId, RunKinds.Routine, out var run) || run is null) throw EngineErrors.RunInProgress();

        var origin = string.IsNullOrWhiteSpace(triggerOrigin) ? RoutineTriggers.Manual : triggerOrigin.Trim();
        var detail = string.IsNullOrWhiteSpace(triggerDetail) ? null : triggerDetail.Trim();
        var journal = new RunJournal
        {
            RunId = run.RunId,
            ProjectId = projectId,
            Kind = RunKinds.Routine,
            State = RunStates.Running,
            StartedAt = clock.UtcNow,
            Trigger = origin,
            TriggerDetail = detail,
            RoutineId = routine.Id,
            RoutineName = routine.Name
        };
        runs.SaveJournal(journal);
        run.Recorder = evt => runs.AppendEvent(projectId, run.RunId, evt);
        var recorder = new RunJournalRecorder(run, journal, runs);
        var dispatch = _dispatch;

        run.Start(async () =>
        {
            run.SetState(RunStates.Running, $"Rotina “{routine.Name}”.");
            var stepResults = new JsonArray();
            var outputs = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
            try
            {
                foreach (var step in routine.Steps)
                {
                    run.Cancellation.Token.ThrowIfCancellationRequested();
                    var capability = registry.Find(step.CapabilityId) ?? throw RoutineErrors.Invalid($"Capacidade desconhecida: {step.CapabilityId}.");
                    if (!IsAllowedStep(capability))
                        throw RoutineErrors.Invalid($"A capacidade “{capability.Name}” não pode rodar em rotina nesta entrega.");

                    var attempts = 1 + (step.OnFailure == RoutineFailurePolicies.Retry
                        ? Math.Clamp(step.RetryLimit, 0, RoutineFailurePolicies.MaxRetryLimit)
                        : 0);
                    var journalStep = recorder.BeginStep(step.Id, capability.Name);
                    Exception? lastError = null;
                    JsonObject? payload = null;

                    for (var attempt = 1; attempt <= attempts; attempt++)
                    {
                        try
                        {
                            var parameters = RoutineInputBinder.Bind(step.Input, outputs);
                            parameters["projectId"] = projectId;
                            payload = await dispatch(capability.Method!, parameters, run.Cancellation.Token);
                            lastError = null;
                            break;
                        }
                        catch (OperationCanceledException)
                        {
                            recorder.CompleteStep(journalStep, StepStatus.Failed, "Cancelado");
                            throw;
                        }
                        catch (Exception ex)
                        {
                            lastError = ex;
                            if (attempt < attempts) continue;
                        }
                    }

                    if (lastError is null && payload is not null)
                    {
                        recorder.CompleteStep(journalStep, StepStatus.Completed, "Concluído");
                        outputs[step.Id] = payload.DeepClone();
                        stepResults.Add(new JsonObject
                        {
                            ["id"] = step.Id,
                            ["capabilityId"] = capability.Id,
                            ["name"] = capability.Name,
                            ["status"] = StepStatus.Completed,
                            ["result"] = payload.DeepClone()
                        });
                        continue;
                    }

                    var failureDetail = lastError is EngineException engine ? engine.Message : "O passo falhou.";
                    recorder.CompleteStep(journalStep, StepStatus.Failed, failureDetail);
                    stepResults.Add(new JsonObject
                    {
                        ["id"] = step.Id,
                        ["capabilityId"] = capability.Id,
                        ["name"] = capability.Name,
                        ["status"] = StepStatus.Failed,
                        ["error"] = failureDetail,
                        ["onFailure"] = step.OnFailure
                    });

                    if (step.OnFailure == RoutineFailurePolicies.Continue)
                        continue;

                    Finish(journal, RunStates.Failed, failureDetail);
                    run.Complete(RunStates.Failed, Result(routine, journal, stepResults, failureDetail, origin, detail));
                    return;
                }

                Finish(journal, RunStates.Completed, null);
                run.Complete(RunStates.Completed, Result(routine, journal, stepResults, null, origin, detail));
            }
            catch (OperationCanceledException)
            {
                Finish(journal, RunStates.Cancelled, null);
                run.Complete(RunStates.Cancelled, Result(routine, journal, stepResults, null, origin, detail));
            }
        });

        return run;
    }

    private void Finish(RunJournal journal, string state, string? error)
    {
        journal.State = state;
        journal.Error = error;
        journal.FinishedAt = clock.UtcNow;
        runs.SaveJournal(journal);
    }

    private static JsonObject Result(RoutineDefinition routine, RunJournal journal, JsonArray steps, string? error, string triggerOrigin,
        string? triggerDetail) => new()
    {
        ["runId"] = journal.RunId,
        ["kind"] = RunKinds.Routine,
        ["routineId"] = routine.Id,
        ["routineName"] = routine.Name,
        ["routineVersion"] = routine.Version,
        ["trigger"] = triggerOrigin,
        ["triggerDetail"] = triggerDetail,
        ["outcome"] = journal.State,
        ["error"] = error,
        ["steps"] = steps.DeepClone()
    };

    private static (string Trigger, int? IntervalHours, string? EventKind) NormalizeTrigger(string? trigger, int? intervalHours, string? eventKind)
    {
        var kind = string.IsNullOrWhiteSpace(trigger) ? RoutineTriggers.Manual : trigger.Trim();
        if (!RoutineTriggers.All.Contains(kind))
            throw RoutineErrors.Invalid("Gatilho desconhecido. Use manual, interval ou event.");

        return kind switch
        {
            RoutineTriggers.Manual => (kind, null, null),
            RoutineTriggers.Interval =>
                intervalHours is int hours && RoutineScheduler.Intervals.Contains(hours)
                    ? (kind, hours, null)
                    : throw RoutineErrors.Invalid($"Intervalo inválido. Use {string.Join(", ", RoutineScheduler.Intervals)} horas."),
            RoutineTriggers.Event =>
                !string.IsNullOrWhiteSpace(eventKind) && RoutineEventKinds.All.Contains(eventKind.Trim())
                    ? (kind, null, eventKind.Trim())
                    : throw RoutineErrors.Invalid("Evento interno desconhecido."),
            _ => throw RoutineErrors.Invalid("Gatilho desconhecido.")
        };
    }

    private void RequireProject(string projectId) => workspace.RequireRoot(projectId);

    private static bool IsAllowedStep(Capability capability) =>
        capability.Mode == ExecutionMode.Direct
        && capability.Method is not null
        && capability.Operation <= OperationClass.Preparation
        // Um passo de rotina não tem pedido de onde tirar o texto de uma busca.
        && CapabilityParameters.TextOf(capability.Id) is null;

    private List<RoutineStep> NormalizeSteps(IReadOnlyList<RoutineStepDraft>? drafts)
    {
        if (drafts is null || drafts.Count == 0) return [];
        var steps = new List<RoutineStep>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var draft in drafts)
        {
            var capabilityId = (draft.CapabilityId ?? "").Trim();
            if (capabilityId.Length == 0) throw RoutineErrors.Invalid("Cada passo precisa de uma capacidade.");
            var capability = registry.Find(capabilityId) ?? throw RoutineErrors.Invalid($"Capacidade desconhecida: {capabilityId}.");
            if (!IsAllowedStep(capability))
                throw RoutineErrors.Invalid($"A capacidade “{capability.Name}” não pode ser passo de rotina nesta entrega.");

            var id = string.IsNullOrWhiteSpace(draft.Id) ? "step-" + Guid.NewGuid().ToString("N")[..10] : draft.Id.Trim();
            if (!seen.Add(id)) throw RoutineErrors.Invalid("Há passos com o mesmo identificador.");
            var onFailure = string.IsNullOrWhiteSpace(draft.OnFailure) ? RoutineFailurePolicies.Stop : draft.OnFailure.Trim();
            if (!RoutineFailurePolicies.All.Contains(onFailure))
                throw RoutineErrors.Invalid("Política de falha desconhecida. Use stop, continue ou retry.");
            var retryLimit = draft.RetryLimit ?? 0;
            if (retryLimit is < 0 or > RoutineFailurePolicies.MaxRetryLimit)
                throw RoutineErrors.Invalid($"retryLimit aceita de 0 a {RoutineFailurePolicies.MaxRetryLimit}.");
            if (onFailure != RoutineFailurePolicies.Retry) retryLimit = 0;
            steps.Add(new RoutineStep
            {
                Id = id,
                CapabilityId = capability.Id,
                Input = draft.Input?.DeepClone()?.AsObject() ?? new JsonObject(),
                OnFailure = onFailure,
                RetryLimit = retryLimit
            });
        }
        return steps;
    }

    private static string RequireName(string? name)
    {
        var cleaned = (name ?? "").Trim();
        if (cleaned.Length is 0 or > MaxName)
            throw RoutineErrors.Invalid($"O nome precisa ter entre 1 e {MaxName} caracteres.");
        return cleaned;
    }

    private static string CleanDescription(string? description)
    {
        var cleaned = (description ?? "").Trim();
        if (cleaned.Length > MaxDescription)
            throw RoutineErrors.Invalid($"A descrição aceita no máximo {MaxDescription} caracteres.");
        return cleaned;
    }

    private static string NewId() => Ids.New("rtn-");

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max].TrimEnd();
}

public sealed record RoutineDraft(
    string? Id,
    string? Name,
    string? Description,
    bool? Enabled,
    IReadOnlyList<RoutineStepDraft>? Steps,
    string? Trigger = null,
    int? IntervalHours = null,
    string? EventKind = null);

public sealed record RoutineStepDraft(
    string? Id,
    string? CapabilityId,
    JsonObject? Input,
    string? OnFailure = null,
    int? RetryLimit = null);

public static class RoutineErrors
{
    public static EngineException NotFound() => new("ROUTINE_NOT_FOUND", "Esta rotina não existe neste projeto.");

    public static EngineException Disabled() => new("ROUTINE_DISABLED", "Esta rotina está desativada. Ative-a antes de executar.");

    public static EngineException Invalid(string message) => new("ROUTINE_INVALID", message);
}
