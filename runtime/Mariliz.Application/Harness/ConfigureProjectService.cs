using Mariliz.Application.Databases;
using System.Text.Json.Nodes;
using Mariliz.Application.Analysis;
using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Application.Ports;
using Mariliz.Application.Validation;
using Mariliz.Application.Workspace;
using Mariliz.Core.Discovery;
using Mariliz.Core.Plan;

namespace Mariliz.Application.Harness;

// UI e CLI chamam esta mesma classe; nenhuma regra mora na interface.
public sealed class ConfigureProjectService(
    WorkspaceAuthorizer workspace,
    IProjectFilesFactory filesFactory,
    IProcessRunner runner,
    IRunStore store,
    IClock clock,
    RunTracker tracker,
    IModelSettings? models = null,
    Func<string, IReadOnlyList<DatabaseDeclaration>>? pendingDatabases = null,
    IContextProbe? contextProbe = null,
    IApplyReviewer? reviewer = null)
{
    private readonly PlanSessionStore _plans = new();
    private readonly ProjectPlanner _planner = new(runner);
    private readonly ApplyService _apply = new(runner, store, clock, models, contextProbe, reviewer);
    private readonly RevertService _revert = new(store, clock);

    public async Task<DiscoveryReport> DiscoverAsync(string projectId, CancellationToken ct)
    {
        var (root, files) = Open(projectId);
        return await _planner.DiscoverAsync(projectId, root, files, ct);
    }

    public ArchitectureReport AnalyzeArchitecture(string projectId)
    {
        var (_, files) = Open(projectId);
        return ArchitectureAnalyzer.Analyze(projectId, files, clock.UtcNow);
    }

    // A avaliação é conferida contra a mesma análise: um achado que sumiu do código aparece como citação que não existe mais.
    public ProjectArchitecture Architecture(string projectId)
    {
        var (_, files) = Open(projectId);
        var report = ArchitectureAnalyzer.Analyze(projectId, files, clock.UtcNow);
        return new ProjectArchitecture(report, ArchitectureAssessments.Read(files, report), ArchitectureAssessments.PathIn(files));
    }

    public async Task<ConfigurationPlan> PlanAsync(string projectId, PlanOptions options, CancellationToken ct)
    {
        var (root, files) = Open(projectId);
        // Os replanejamentos do apply usam as opções guardadas na sessão: o id tem de estar nelas.
        options = options with { StableId = workspace.ProposedStableId(projectId) };
        options = WithPendingDatabases(projectId, files, options);
        var replanned = await _planner.ReplanAsync(projectId, root, files, options, ct);
        _plans.Save(new PlanSession(projectId, root, options, replanned.Plan, replanned.Composed));
        return replanned.Plan;
    }

    // O banco que a pessoa configurou na tela e o spock.yaml ainda não declara entra no plano, para ela revisar o diff e aprovar: a
    // declaração (sem credencial) é do projeto, e só muda por plano. Um pedido que traz a lista inteira de bancos vale como veio.
    private PlanOptions WithPendingDatabases(string projectId, IProjectFiles files, PlanOptions options)
    {
        if (options.Databases is not null || pendingDatabases?.Invoke(projectId) is not { Count: > 0 } pending) return options;
        var declared = DeclaredConfig.TryRead(files).Config?.Databases ?? [];
        var extra = pending.Where(database => declared.All(item => item.Id != database.Id)).ToList();
        return extra.Count == 0 ? options : options with { Databases = [.. declared, .. extra] };
    }

    public IReadOnlyList<RunSummary> ListRuns(string projectId)
    {
        Open(projectId);
        return store.ListJournals(projectId)
            .OrderByDescending(j => j.StartedAt)
            .Select(j => new RunSummary(j.RunId, j.Kind, j.State, j.StartedAt, j.ChangesApplied && !j.RolledBack, j.RevertedByRunId is not null))
            .ToList();
    }

    public RunHandle StartApply(string projectId, string planId, ApplyApprovals approvals)
    {
        var (root, files) = Open(projectId);

        var session = _plans.Find(planId);
        if (session is null || session.ProjectId != projectId)
            throw new EngineException("PLAN_UNKNOWN", "O plano não está mais disponível. Gere o plano de novo.");
        if (HasNothingToApply(session.Plan))
            throw new EngineException("NOTHING_TO_APPLY", "O plano não tem o que aplicar.");

        var run = Start(projectId, RunKinds.Apply);
        Func<CancellationToken, Task<Replanned>> ReplanWith(PlanOptions options) =>
            ct => _planner.ReplanAsync(projectId, root, files, options, ct);

        run.Start(async () =>
        {
            // O pedido de atualizar a estrutura de especificação vale uma vez: depois de aplicado, a idempotência é medida sem ele.
            var result = await _apply.ExecuteAsync(run, root, files, session, approvals,
                ReplanWith(session.Options), run.Cancellation.Token, ReplanWith(session.Options with { UpdateSpecification = false }));
            run.Complete(OutcomeOf(result), result);
        });
        return run;
    }

    public RunHandle StartValidate(string projectId)
    {
        var (root, files) = Open(projectId);
        var run = Start(projectId, RunKinds.Validate);

        var startedAt = clock.UtcNow;

        run.Start(async () =>
        {
            try
            {
                run.SetState(RunStates.Validating);
                var report = await ValidationService.RunAsync(runner, store, files, root, projectId,
                    ct => _planner.ReplanAsync(projectId, root, files, new PlanOptions(null), ct), run.Cancellation.Token, models, new RunEvalProgress(run), contextProbe);

                var result = ResultJson.BuildValidation(run.RunId, projectId, report);
                SaveValidationJournal(run, startedAt, report, result);
                run.Complete(OutcomeOf(result), result);
            }
            catch (OperationCanceledException)
            {
                run.Complete(RunStates.Cancelled, new JsonObject { ["runId"] = run.RunId, ["outcome"] = RunStates.Cancelled });
            }
        });
        return run;
    }

    public RunHandle StartRevert(string projectId, string targetRunId)
    {
        var (_, files) = Open(projectId);
        var run = Start(projectId, RunKinds.Revert);

        run.Start(() =>
        {
            try
            {
                var result = _revert.Execute(run, files, targetRunId, run.Cancellation.Token);
                run.Complete(OutcomeOf(result), result);
            }
            catch (EngineException ex)
            {
                run.Complete(RunStates.Failed, new JsonObject
                {
                    ["runId"] = run.RunId,
                    ["outcome"] = RunStates.Failed,
                    ["kind"] = RunKinds.Revert,
                    ["error"] = new JsonObject { ["code"] = ex.Code, ["message"] = ex.Message }
                });
            }
        });
        return run;
    }

    // Com ambiente escolhido, aplica para revalidar.
    private static bool HasNothingToApply(ConfigurationPlan plan) => plan.IsEmpty && plan.AiEnvironment.Length == 0;

    private static string OutcomeOf(JsonObject result) => result["outcome"]?.GetValue<string>() ?? RunStates.Failed;

    private void SaveValidationJournal(RunHandle run, DateTimeOffset startedAt, Core.Evals.ValidationReport report, JsonObject result)
    {
        store.SaveJournal(new RunJournal
        {
            RunId = run.RunId,
            ProjectId = run.ProjectId,
            Kind = RunKinds.Validate,
            StartedAt = startedAt,
            FinishedAt = clock.UtcNow,
            State = OutcomeOf(result),
            Evals = EvalSummary.From(report)
        });
    }

    private RunHandle Start(string projectId, string kind)
    {
        if (!tracker.TryStart(projectId, kind, out var run) || run is null)
            throw EngineErrors.RunInProgress();
        return run;
    }

    private (string Root, IProjectFiles Files) Open(string projectId)
    {
        if (!workspace.TryGetRoot(projectId, out var root))
            throw EngineErrors.ProjectNotAuthorized();
        return (root, filesFactory.Open(root));
    }
}
