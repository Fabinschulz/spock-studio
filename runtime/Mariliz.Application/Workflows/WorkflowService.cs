using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Boot;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Core.Policy;
using Mariliz.Application.Models;
using Mariliz.Application.Permissions;
using Mariliz.Application.Ports;
using Mariliz.Application.Settings;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;

namespace Mariliz.Application.Workflows;

// O runtime de IA não grava no projeto.
public sealed class WorkflowService(
    WorkspaceAuthorizer workspace,
    IAiRuntime runtime,
    RunTracker tracker,
    IClock clock,
    IRunStore store,
    IWorkflowContext context,
    IModelAccess? models = null,
    IEvalRecords? evalRecords = null,
    IActionExecutor? actions = null,
    IPermissionRuleStore? rules = null,
    IAuditLog? audit = null,
    ILocalePreferenceStore? locales = null,
    IBootStore? boots = null)
{
    public const string Kind = RunKinds.Workflow;
    public const string WorkflowId = WorkflowRequests.GraphId + ".v" + WorkflowRequests.GraphVersion;

    internal TimeSpan Deadline { get; init; } = WorkflowRequests.StandardDeadline;

    private readonly ApprovalGate _approvals = new();
    private readonly WorkflowJournal _journal = new(store, clock);
    private readonly WorkflowEvents _events = new(clock);
    private readonly RuleApproval _ruleApproval = new(rules, audit);

    public async Task<RunHandle> StartAsync(string projectId, JsonObject input, CancellationToken ct)
    {
        EnsureAuthorized(projectId);
        await runtime.EnsureReadyAsync(ct);
        var request = WorkflowInput.Parse(input);
        var useModel = WorkflowInput.WantsModel(input);
        var bootId = WorkflowInput.BootOf(input);
        if (useModel && models is not { Configured: true })
            throw new EngineException("MODEL_NOT_CONFIGURED", "Configure um modelo antes de pedir uma execução com modelo.");

        if (!tracker.TryStart(projectId, Kind, out var run) || run is null)
            throw EngineErrors.RunInProgress();

        Record(run);
        var executionId = Ids.New("ex-");
        if (bootId is not null) LinkToBoot(projectId, bootId, run.RunId);
        run.Start(() => ExecuteAsync(run, executionId, request, useModel, ActionGovernance.AllowedKinds(request), bootId));
        return run;
    }

    // O Boot guarda de volta a execução que nasceu dele. Um Boot que não existe mais não impede o pedido, e um registro que não grava também não:
    // o vínculo já está no diário da execução, que é a fonte.
    private void LinkToBoot(string projectId, string bootId, string runId)
    {
        if (boots is null) return;
        try
        {
            if (boots.Find(projectId, bootId) is not { } record) return;
            var runs = record.RunIds ??= [];
            if (runs.Contains(runId, StringComparer.Ordinal) || runs.Count >= BootRecord.MaxRunIds) return;
            runs.Add(runId);
            record.Version++;
            record.UpdatedAt = clock.UtcNow;
            boots.Save(record);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            // Perder o vínculo de volta não derruba a execução.
        }
    }

    // A decisão é conferida contra a aprovação aberta antes de qualquer coisa mudar; sem decisão, nenhuma ação é aprovada.
    public Task<RunHandle> ResumeAsync(string projectId, string runId, ResumeDecision? decision = null)
    {
        EnsureAuthorized(projectId);
        decision ??= ResumeDecision.None;

        var run = tracker.Find(runId);
        if (run is null) return ResumeFromJournal(projectId, runId, decision);
        if (run.ProjectId != projectId)
            throw EngineErrors.RunNotFound();
        var released = _approvals.TryRelease(runId, pending => ApprovalBinding.EnsureDecision(pending, decision.ApprovalId, decision.ActionIds), decision.ActionIds);
        if (!released)
            throw new EngineException("WORKFLOW_NOT_INTERRUPTED", "Não há uma execução aguardando aprovação.");
        return Task.FromResult(run);
    }

    public Task ShutdownAsync() => runtime.ShutdownAsync();

    public string AiRuntimeStatus() => runtime.Probe();

    private void EnsureAuthorized(string projectId)
    {
        if (!workspace.IsAuthorized(projectId))
            throw EngineErrors.ProjectNotAuthorized();
    }

    // O motor caiu com a execução pausada: ela volta do diário, com a numeração de eventos que já tinha.
    private Task<RunHandle> ResumeFromJournal(string projectId, string runId, ResumeDecision decision)
    {
        var journal = store.LoadJournal(projectId, runId);
        if (journal is null || journal.Kind != Kind) throw EngineErrors.RunNotFound();
        if (journal.State != RunStates.AwaitingApproval
            || string.IsNullOrEmpty(journal.ExecutionId) || string.IsNullOrEmpty(journal.InterruptId) || string.IsNullOrEmpty(journal.ApprovalId))
            throw EngineErrors.RunNotResumable();

        // Antes de religar qualquer coisa: o diário em disco precisa ainda bater com a aprovação que foi aberta.
        ApprovalBinding.EnsureDecision(journal, decision.ApprovalId, decision.ActionIds);

        var run = tracker.TryRehydrate(runId, projectId, Kind)
            ?? throw EngineErrors.RunInProgress();

        var published = store.LoadEvents(projectId, runId);
        if (published.Count > 0 && published[^1]["seq"] is JsonValue last)
            run.ContinueFrom(last.GetValue<int>() + 1);
        Record(run);
        ActionGovernance.ApplyDecision(journal, decision.ActionIds);
        _journal.Approve(journal);
        run.SetState(RunStates.AwaitingApproval, "Aguardando aprovação");
        run.Start(() => ContinueFromCheckpointAsync(run, journal));
        return Task.FromResult(run);
    }

    private Task ExecuteAsync(RunHandle run, string executionId, JsonObject input, bool useModel, IReadOnlyList<string> allowedActions, string? bootId)
    {
        var journal = _journal.Begin(run.RunId, run.ProjectId, executionId, bootId);
        var filter = new AiEventFilter(executionId);
        return GuardedAsync(run, journal, async () =>
        {
            run.SetState(RunStates.Running, "Iniciando a execução");
            var ack = await WithDeadlineAsync(run, async ct =>
            {
                var projectContext = await context.BuildAsync(run.ProjectId, input["goal"]?.GetValue<string>(), ct);
                // O acesso ao modelo vale só para esta conversa: o que foi gasto é contado pelo motor e fica no diário.
                var grant = useModel ? models!.Open(executionId, ModelPurposes.Workflow) : null;
                try
                {
                    return await runtime.StartAsync(
                        WorkflowRequests.Start(run, executionId, input, projectContext, grant, allowedActions, locales?.Get().AgentsLocale),
                        _events.Relay(run, filter, () => models?.Calls(executionId) ?? []), ct);
                }
                finally
                {
                    if (grant is not null)
                    {
                        models!.Close(executionId);
                        _journal.RecordModelUsage(journal, models.Calls(executionId));
                    }
                }
            });
            EnsureAck(run, executionId, ack);
            RecordJudgment(run, journal, ack);
            RecordDependencyGraph(journal, ack);

            if (ack.Status == AckStatus.Interrupted)
            {
                ReviewActions(journal, ack, allowedActions, ActionGovernance.ImpactFromModel(ack, models?.Calls(executionId) ?? []), workspace.NamingOf(run.ProjectId));
                await WaitForApprovalAsync(run, journal, ack);
                ack = await WithDeadlineAsync(run, ct => runtime.ResumeAsync(Resume(run, journal), _events.Relay(run, filter), ct));
                EnsureAck(run, executionId, ack);
            }

            Finish(run, journal, ack);
        });
    }

    private Task ContinueFromCheckpointAsync(RunHandle run, RunJournal journal) => GuardedAsync(run, journal, async () =>
    {
        run.SetState(RunStates.Running, "Retomando a execução");
        var filter = new AiEventFilter(journal.ExecutionId!);
        var ack = await WithDeadlineAsync(run, ct => runtime.ResumeAsync(Resume(run, journal), _events.Relay(run, filter), ct));
        EnsureAck(run, journal.ExecutionId!, ack);
        Finish(run, journal, ack);
    });

    // Gravada no diário antes da pausa: a retomada, mesmo depois de um reinício, não depende do proxy.
    private void RecordJudgment(RunHandle run, RunJournal journal, WorkflowAck ack)
    {
        var judgment = JudgmentVerifier.Verify(ack, models?.Calls(ack.ExecutionId) ?? []);
        if (judgment is null) return;
        _journal.RecordJudgment(journal, judgment);
        evalRecords?.Save(run.ProjectId, ack.ExecutionId, JudgmentRecord.ForDisk(judgment, run.RunId, run.ProjectId, ack.ExecutionId, clock.UtcNow));
    }

    // Gravado no diário antes da pausa, como o juízo: o que o mapa registrava na execução sobrevive a um reinício. Vale o mesmo conjunto de
    // evidências do resultado, então um grafo que o resultado não aceitaria também não vai para o disco.
    private void RecordDependencyGraph(RunJournal journal, WorkflowAck ack)
    {
        var result = WorkflowResult.From(ack);
        if (result["dependencyGraph"] is not JsonObject graph) return;
        _journal.RecordDependencyGraph(journal, (JsonObject)graph.DeepClone());
    }

    private static void ReviewActions(RunJournal journal, WorkflowAck ack, IReadOnlyList<string> allowedActions, bool impactFromModel, HarnessNaming naming)
    {
        journal.Actions = ActionGovernance.Review(ack, allowedActions, impactFromModel, naming);
        journal.ActionsHash = ApprovalBinding.HashOf(journal.Actions);
    }

    private JsonObject Resume(RunHandle run, RunJournal journal) => WorkflowRequests.Resume(run, journal, context.DataRoot);

    private async Task WaitForApprovalAsync(RunHandle run, RunJournal journal, WorkflowAck ack)
    {
        RuleMatch? byRule = null;
        var approvedActions = await _approvals.WaitAsync(run.RunId, journal, run.Cancellation.Token, () => byRule = OpenApproval(run, journal, ack));
        ActionGovernance.ApplyDecision(journal, approvedActions, byRule);
        _journal.Approve(journal);
    }

    // A pausa só vale se o runtime disse qual interrupção espera; o motor grava antes de publicar. Devolve a regra que
    // dispensou a pessoa, ou nulo quando a pausa ficou aberta para ela.
    private RuleMatch? OpenApproval(RunHandle run, RunJournal journal, WorkflowAck ack)
    {
        if (ack.InterruptId is null)
            throw EngineErrors.AiRuntimeInvalidResponse();
        journal.InterruptId = ack.InterruptId;
        journal.ApprovalId = ApprovalBinding.ApprovalIdFor(run.RunId, ack.ExecutionId, ack.InterruptId, journal.ActionsHash ?? ApprovalBinding.HashOf(journal.Actions));
        // Gravado mesmo quando uma regra aprova na hora: se o motor cair antes da retomada, o diário ainda diz que havia uma pausa.
        _journal.Mark(journal, RunStates.AwaitingApproval);
        if (TryGrantByRule(run, journal, ack) is { } match) return match;

        run.SetState(RunStates.AwaitingApproval, "Aguardando aprovação");
        _events.ApprovalRequired(run, journal.ApprovalId, ack.ExecutionId, WorkflowResult.StepIds(ack.Output), ActionGovernance.ForEvent(journal.Actions));
        return null;
    }

    // Pelo mesmo caminho do clique da pessoa: a decisão é conferida contra o hash e o identificador da pausa aberta.
    // Se qualquer conferência falhar, a pausa fica manual.
    private RuleMatch? TryGrantByRule(RunHandle run, RunJournal journal, WorkflowAck ack)
    {
        if (_ruleApproval.Find(journal) is not { } match) return null;
        try
        {
            var released = _approvals.TryRelease(run.RunId, pending => ApprovalBinding.EnsureDecision(pending, journal.ApprovalId, match.ActionIds), match.ActionIds);
            if (!released) return null;
        }
        catch (EngineException)
        {
            return null;
        }
        _ruleApproval.RecordUse(journal, match);
        _events.ApprovalAutoGranted(run, journal.ApprovalId!, ack.ExecutionId, match);
        return match;
    }

    // Só uma pausa que existe: a que espera a pessoa neste motor ou a que o diário guardou sem ninguém ter decidido.
    // A regra "sempre permitir" só nasce de uma aprovação que a pessoa está vendo.
    internal IReadOnlyList<JournalAction>? PendingActions(string projectId, string runId, string approvalId)
    {
        var journal = _approvals.PendingJournal(runId) ?? StoredPause(projectId, runId);
        if (journal is null || journal.ProjectId != projectId || journal.RunId != runId || journal.ApprovedAt is not null) return null;
        try
        {
            ApprovalBinding.EnsureDecision(journal, approvalId, []);
        }
        catch (EngineException)
        {
            return null;
        }
        return journal.Actions;
    }

    private RunJournal? StoredPause(string projectId, string runId)
    {
        var journal = store.LoadJournal(projectId, runId);
        return journal is { Kind: Kind, State: RunStates.AwaitingApproval } ? journal : null;
    }

    // O prazo não conta o tempo em que a execução esperou alguém.
    private async Task<T> WithDeadlineAsync<T>(RunHandle run, Func<CancellationToken, Task<T>> step)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(run.Cancellation.Token);
        budget.CancelAfter(Deadline);
        return await step(budget.Token);
    }

    // Nenhum erro deixa a execução presa.
    private async Task GuardedAsync(RunHandle run, RunJournal journal, Func<Task> body)
    {
        try
        {
            await body();
        }
        catch (OperationCanceledException) when (!run.Cancellation.IsCancellationRequested)
        {
            await runtime.CancelAsync(run.RunId, run.ProjectId, context.DataRoot);
            Fail(run, journal, "AI_RUNTIME_TIMEOUT", "O runtime de IA passou do tempo limite.");
        }
        catch (OperationCanceledException)
        {
            await Abandon(run, journal);
        }
        catch (EngineException ex)
        {
            Fail(run, journal, ex.Code, ex.Message);
        }
        catch (JsonException)
        {
            Fail(run, journal, "AI_RUNTIME_INVALID_RESPONSE", "O runtime de IA respondeu fora do contrato.");
        }
        catch (Exception ex)
        {
            // O texto da exceção pode ter caminhos do projeto: só o tipo vai para o diário e para a interface.
            Fail(run, journal, "WORKFLOW_FAILED", $"Falha interna ({ex.GetType().Name}).");
        }
    }

    private static void EnsureAck(RunHandle run, string executionId, WorkflowAck ack)
    {
        if (ack.RunId != run.RunId || ack.ProjectId != run.ProjectId || ack.ExecutionId != executionId || ack.WorkflowId != WorkflowId)
            throw EngineErrors.AiRuntimeInvalidResponse();
    }

    private void Record(RunHandle run) => run.Recorder = evt => store.AppendEvent(run.ProjectId, run.RunId, evt);

    private void Finish(RunHandle run, RunJournal journal, WorkflowAck ack)
    {
        if (ack.Status == AckStatus.Interrupted)
            throw EngineErrors.AiRuntimeInvalidResponse();

        var outcome = _journal.Conclude(journal, ack, actions, action => _ruleApproval.StillAllowed(journal, action));
        run.Complete(outcome, WorkflowResult.From(ack, journal.ModelUsage, journal.Judgment, journal.Actions));
        run.Publish(ack.Status == AckStatus.Failed ? "workflow.failed" : "workflow.completed", _events.Status(ack.ExecutionId, ack.Status.ToWire()));
    }

    private void Fail(RunHandle run, RunJournal journal, string code, string message)
    {
        _journal.Fail(journal, code);
        run.Complete(RunStates.Failed, WorkflowResult.Failure(code, message));
    }

    private async Task Abandon(RunHandle run, RunJournal journal)
    {
        _approvals.Discard(run.RunId);
        var stored = store.LoadJournal(run.ProjectId, run.RunId);
        if (stored is not null && RunStates.IsTerminal(stored.State))
        {
            run.Complete(stored.State, new JsonObject { ["kind"] = Kind });
            return;
        }

        // Sem cancelar no runtime nem marcar o diário: é o que ResumeFromJournal precisa encontrar depois do reinício.
        if (run.Suspending && stored?.State == RunStates.AwaitingApproval) return;

        await runtime.CancelAsync(run.RunId, run.ProjectId, context.DataRoot);
        _journal.Cancel(journal);
        run.Complete(RunStates.Cancelled, new JsonObject { ["kind"] = Kind });
    }
}
