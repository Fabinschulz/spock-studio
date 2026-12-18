using Mariliz.Application.Boot;
using Mariliz.Application.Integrations;
using Mariliz.Application.Pipeline;
using Mariliz.Application.PullRequestOps;
using Mariliz.Infrastructure.Pipeline;

namespace Mariliz.Application.Tests.Support;

/// <summary>O motor das operações de pull request ligado ao provedor falso, ao ciclo da tarefa e à auditoria em memória. Nada sai da máquina.</summary>
internal sealed class PrOpsHarness : IDisposable
{
    private static readonly string Hash = new('a', 64);

    public IntegrationHarness H { get; } = new();
    public FakeProviderRepo Repo { get; } = new();
    public PrConfirmationStore Confirmations { get; }
    public FilePipelineStore PipelineStore { get; }
    public PipelineService Pipeline { get; }
    public PullRequestOpsService Service { get; private set; } = null!;
    public ProjectIntegration Integration { get; private set; } = null!;
    public string ProjectId => H.ProjectId;

    private PrOpsHarness()
    {
        Confirmations = new PrConfirmationStore(H.Clock);
        PipelineStore = new FilePipelineStore(H.DataDir);
        Pipeline = new PipelineService(H.Workspace, PipelineStore, H.Clock);
        Repo.Add(7);
    }

    public static async Task<PrOpsHarness> CreateAsync(PrConfirmationPolicy? policy = null, Func<string, string, CancellationToken, Task<DraftChanges?>>? changesOf = null,
        Func<string, string, string?>? baseOf = null)
    {
        var harness = new PrOpsHarness();
        harness.Integration = await harness.H.LinkGitHubAsync();
        var client = new ConnectorClient(harness.Repo, harness.H.Clock, (_, _) => Task.CompletedTask);
        harness.Service = new PullRequestOpsService(
            harness.H.Hub.Projects, harness.H.Hub.Connections, new PullRequestProviders([new GitHubPullRequestProvider(client, harness.Repo)]),
            harness.Confirmations, policy ?? PrConfirmationPolicy.Default, harness.H.Audit, harness.H.Clock, harness.Pipeline,
            new PipelineAttachments(harness.PipelineStore, harness.H.Clock), changesOf: changesOf, baseOf: baseOf);
        return harness;
    }

    public Task<PrProposal> PrepareAsync(string action, int? number = null, string? title = null, string? body = null, string? head = null, string? taskId = null,
        string? mergeMethod = null, bool? draft = null, string? actor = "person", string? projectId = null, string? baseBranch = null) =>
        Service.PrepareAsync(new PrPrepareRequest(projectId ?? ProjectId, action, null, taskId, number, head, baseBranch, title, body, draft, mergeMethod, actor), CancellationToken.None);

    public Task<PrResult> ConfirmAsync(PrProposal proposal, string? action = null, int? number = null, string? contentHash = null, string? actor = "person", string? confirmationId = null) =>
        Service.ConfirmAsync(new PrConfirmRequest(ProjectId, confirmationId ?? proposal.ConfirmationId!, action ?? proposal.Action, number ?? proposal.Target.Number,
            contentHash ?? proposal.ContentHash, actor), CancellationToken.None);

    /// <summary>Revisa e confirma de uma vez: o caminho feliz de uma ação.</summary>
    public async Task<PrResult> RunAsync(string action, int? number = null, string? title = null, string? body = null, string? head = null, string? taskId = null,
        string? mergeMethod = null)
    {
        var proposal = await PrepareAsync(action, number, title, body, head, taskId, mergeMethod);
        Assert.True(proposal.CanConfirm, string.Join(" | ", proposal.Preconditions.Where(p => p.Status != "ok").Select(p => $"{p.Id}: {p.Detail}")));
        return await ConfirmAsync(proposal);
    }

    /// <summary>Uma tarefa do ciclo com os passos anteriores ao preparo do pull request feitos e a branch ligada.</summary>
    public async Task<string> ReadyTaskAsync(string key = "ABC-1", string branch = "feat/frete", int? deliveredPullRequest = null)
    {
        var id = Pipeline.Create(new PipelineCreateRequest(ProjectId, key, [], TaskKinds.Feature, TaskRisks.High, null, null, null, PipelineActors.Person)).View.Task.TaskId;
        foreach (var step in Pipeline.Get(ProjectId, id, null).Task.Steps.Where(step => step.Applicability == Applicability.Required).OrderBy(step => step.Order))
        {
            if (step.Id == StepIds.PullRequest && deliveredPullRequest is null) break;
            var actor = step.Owner == StepOwners.Person ? PipelineActors.Person : PipelineActors.Agent;
            Dictionary<string, string> facts = step.Id switch
            {
                StepIds.PlanValidation => new() { [FactKeys.Decision] = "approved" },
                StepIds.Tests or StepIds.Evals => new() { [FactKeys.Result] = "passed" },
                StepIds.Evidence => new() { [FactKeys.Gates] = "passed" },
                _ => []
            };
            await Pipeline.RegisterAsync(new PipelineRegisterRequest(ProjectId, id, step.Id, ArtifactSources.Declared, actor, Hash, $"ref-{step.Id}", facts,
                step.Id == StepIds.PullRequest ? deliveredPullRequest : null, null, step.Id == StepIds.Workspace ? branch : null, null, null, null, null), CancellationToken.None);
            Pipeline.Advance(ProjectId, id, step.Id, StepStates.Done, null, actor);
        }
        return id;
    }

    public PipelineTask TaskOf(string taskId) =>Pipeline.Get(ProjectId, taskId, null).Task;

    public int WritesToProvider => Repo.Writes.Count;

    public void Dispose() => H.Dispose();
}
