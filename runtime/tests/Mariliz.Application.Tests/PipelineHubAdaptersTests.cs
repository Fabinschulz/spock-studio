using Mariliz.Application.Boot;
using Mariliz.Application.Integrations;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Integrations;
using Mariliz.Infrastructure.Pipeline;

namespace Mariliz.Application.Tests;

// EP-15: os adaptadores do ticket preparado (EP-1) e do pull request sincronizado (EP-5) leem o que o projeto já sincronizou e só valem para a tarefa certa.
// Os dados vêm do arquivo de sincronização de verdade (FileSyncedDataStore); o Jira e o GitHub são o que a sincronização já gravou, não chamadas reais.
public sealed class PipelineHubAdaptersTests : IDisposable
{
    private readonly IntegrationHarness _h = new();
    private readonly FilePipelineStore _store;
    private readonly PipelineService _service;
    private readonly PipelineCycle _cycle;

    public PipelineHubAdaptersTests()
    {
        _store = new FilePipelineStore(_h.DataDir);
        _service = new PipelineService(_h.Workspace, _store, _h.Clock, new PipelineEvidenceReader(hub: _h.Hub));
        _cycle = new PipelineCycle(_service, _store, new PipelineAttachments(_store, _h.Clock), new PipelineTrail(_h.Audit), _h.Clock);
    }

    public void Dispose() => _h.Dispose();

    private WorkItem Ticket(string key, bool prepared) => new(DataKinds.Issues, key, "Cobrar frete", "Task", "To Do", StatusCategories.Todo, [], [], _h.Clock.UtcNow, _h.Clock.UtcNow,
        null, null, null, $"https://tracker.example/browse/{key}", [], Description: "Corrige o total.",
        Detail: prepared ? new WorkItemDetail(Subtasks: [new WorkItemSubtask("ABC-20", "Testar", "To Do", StatusCategories.Todo)]) : null);

    private WorkItem Pull(string number, string head) => new(DataKinds.PullRequests, number, "Cobrar frete", "Pull request", "open", StatusCategories.InProgress, [], [],
        _h.Clock.UtcNow, _h.Clock.UtcNow, null, null, null, $"https://github.com/acme/app/pull/{number}", [],
        PullRequest: new PullRequestDetail(head, "main", "c0ffee0", "clean", false, 1, 1, 1, 0, [], [], [], [], 0, "success"));

    private async Task Seed(params WorkItem[] items)
    {
        var connection = await _h.ConnectGitHubAsync();
        var integration = await _h.Hub.Projects.LinkAsync(_h.ProjectId, connection.Id, FakeGitHub.Repository, [DataKinds.Issues, DataKinds.PullRequests], CancellationToken.None);
        var data = new SyncedData();
        var at = _h.Clock.UtcNow;
        foreach (var item in items) data.Upsert(item, at);
        data.Record(new SyncExecution("sync-0000000000aa", at, at, SyncStatus.Succeeded, false, 1, 1, 1, 0, 0, null));
        new FileSyncedDataStore(_h.DataDir).Write(_h.ProjectId, integration.Id, data);
    }

    private string Open(string key = "ABC-1") =>
        _service.Create(new PipelineCreateRequest(_h.ProjectId, key, [], TaskKinds.Feature, TaskRisks.Low, null, null, null, PipelineActors.Person)).View.Task.TaskId;

    [Fact]
    public async Task O_ticket_preparado_vira_o_primeiro_passo_observado_e_o_nao_preparado_fica_pendente()
    {
        await Seed(Ticket("ABC-1", prepared: true), Ticket("ABC-2", prepared: false));
        var prepared = Open("ABC-1");
        var raw = Open("ABC-2");

        var synced = await _cycle.SyncAsync(_h.ProjectId, prepared, null, [ArtifactSources.TicketSnapshot], null, CancellationToken.None);
        var pending = await _cycle.SyncAsync(_h.ProjectId, raw, null, [ArtifactSources.TicketSnapshot], null, CancellationToken.None);

        Assert.Equal(("registered", true), (Assert.Single(synced.Items).Result, Assert.Single(synced.Items).Advanced));
        var artifact = Assert.Single(synced.View.Task.Artifacts);
        Assert.Equal((ArtifactBasis.Observed, ArtifactSources.TicketSnapshot, PipelineActors.Engine), (artifact.Basis, artifact.Source, artifact.RegisteredBy));
        Assert.Matches("^[0-9a-f]{64}$", artifact.Hash);
        Assert.Equal(StepStates.Done, synced.View.Task.Steps.Single(step => step.Id == StepIds.Intake).State);
        // Sincronizado, mas sem a leitura por inteiro: o Spock não finge que o ticket foi lido.
        Assert.Equal(("pending", PipelineErrors.SourceNotFound), (Assert.Single(pending.Items).Result, Assert.Single(pending.Items).Code));
        Assert.Empty(pending.View.Task.Artifacts);
        // De novo, nada muda: idempotente.
        Assert.Equal("unchanged", Assert.Single((await _cycle.SyncAsync(_h.ProjectId, prepared, null, [ArtifactSources.TicketSnapshot], null, CancellationToken.None)).Items).Result);
    }

    [Fact]
    public async Task O_pull_request_so_vale_quando_a_branch_dele_e_a_da_tarefa()
    {
        await Seed(Pull("45", "feat/abc-1-frete"), Pull("46", "feat/outra-tarefa"));
        var id = Open("ABC-1");

        var noBranch = await _cycle.SyncAsync(_h.ProjectId, id, null, [ArtifactSources.PullRequest], null, CancellationToken.None);
        Assert.Equal("pending", Assert.Single(noBranch.Items).Result);
        Assert.Empty(noBranch.View.Task.Artifacts);

        // A tarefa ainda não tem branch ligada: o PR de outra branch não entra por engano.
        var foreign = await Assert.ThrowsAsync<Mariliz.Application.Execution.EngineException>(() =>
            _service.RegisterAsync(new PipelineRegisterRequest(_h.ProjectId, id, StepIds.PullRequest, ArtifactSources.PullRequest, PipelineActors.Engine, null, null, new Dictionary<string, string>(),
                null, null, null, "46", null, null, null), CancellationToken.None));
        Assert.Equal(PipelineErrors.SourceMismatch, foreign.Code);
    }

    [Fact]
    public async Task O_pull_request_da_branch_da_tarefa_registra_o_numero_como_observado_sem_texto_de_terceiros()
    {
        await Seed(Pull("45", "feat/abc-1-frete"));
        var id = Open("ABC-1");

        var outcome = await _service.RegisterAsync(new PipelineRegisterRequest(_h.ProjectId, id, StepIds.PullRequest, ArtifactSources.PullRequest, PipelineActors.Engine, null, null,
            new Dictionary<string, string>(), null, null, null, "45", null, null, null), CancellationToken.None);

        var artifact = Assert.Single(outcome.View.Task.Artifacts);
        Assert.Equal((ArtifactBasis.Observed, ArtifactSources.PullRequest, "#45"), (artifact.Basis, artifact.Source, artifact.Ref));
        Assert.Equal(45, outcome.View.Task.PullRequest?.Number);
        Assert.DoesNotContain(artifact.Facts.Values, value => value.Contains("Cobrar frete", StringComparison.Ordinal));
    }
}
