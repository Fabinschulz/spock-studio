using System.Net;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// Ao iniciar a análise de uma tarefa, o Spock comenta e move o card do Jira, só em vínculo que a pessoa ligou. O Jira é de mentira: o de verdade
// nunca é chamado, e o que cada fluxo de status aceita não é provado aqui.
public sealed class TaskProgressTrackerTests : IDisposable
{
    private const string Key = "APP-12";

    private readonly TempProject _project = TempProject.Dotnet();
    private readonly FakeClock _clock = new();
    private readonly MemoryVault _vault = new();
    private readonly MemoryAudit _audit = new();
    private readonly FakeJira _jira = new();
    private readonly FakeConnectorTransport _reads = new();
    private readonly FakeWriteTransport _writes = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly IntegrationHub _hub;
    private readonly TaskProgressTracker _tracker;
    private readonly string _projectId;
    private string _integrationId = "";
    private string _statusCategory = "new";

    public TaskProgressTrackerTests()
    {
        _audit.Now = () => _clock.UtcNow;
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = _workspace.Authorize(_project.Root).Project!.ProjectId;
        _reads.Handler = Read;
        var client = new ConnectorClient(_reads, _clock, (_, _) => Task.CompletedTask);
        var connectors = new ConnectorRegistry([new GitHubConnector(client), new JiraConnector(client, _clock, null, null, _writes)]);
        _hub = new IntegrationHub(new FileIntegrationStore(_project.DataDir), new FileSyncedDataStore(_project.DataDir), _vault, connectors, _workspace, _clock, _audit);
        _tracker = new TaskProgressTracker(_hub.Projects, _hub.Connections, _hub.Connectors);
    }

    public void Dispose() => _project.Dispose();

    private ConnectorResponse Read(ConnectorRequest request)
    {
        var path = request.Url.AbsolutePath;
        if (path == $"/rest/api/3/issue/{Key}")
            return new ConnectorResponse(200, FakeConnectorTransport.Headers(), new JsonObject
            {
                ["fields"] = new JsonObject { ["status"] = new JsonObject { ["statusCategory"] = new JsonObject { ["key"] = _statusCategory } } }
            }.ToJsonString());
        if (path == $"/rest/api/3/issue/{Key}/transitions")
            return new ConnectorResponse(200, FakeConnectorTransport.Headers(), """
                {"transitions":[
                  {"id":"41","to":{"name":"Concluído","statusCategory":{"key":"done"}}},
                  {"id":"21","to":{"name":"Em andamento","statusCategory":{"key":"indeterminate"}}}]}
                """);
        return _jira.Respond(request);
    }

    private async Task LinkJiraAsync(bool trackProgress)
    {
        var settings = new Dictionary<string, string> { ["site"] = FakeJira.Site, ["email"] = FakeJira.Email };
        var connection = await _hub.Connections.CreateAsync(IntegrationProviders.Jira, "Jira da equipe", settings, FakeJira.Token, CancellationToken.None);
        _integrationId = (await _hub.Projects.LinkAsync(_projectId, connection.Id, "app", [DataKinds.Issues], CancellationToken.None)).Id;
        if (trackProgress) _hub.Projects.Configure(_projectId, _integrationId, null, null, null, true);
    }

    private IEnumerable<ConnectorWriteRequest> Moves => _writes.Requests.Where(request => request.Url.AbsolutePath.EndsWith("/transitions", StringComparison.Ordinal));

    [Fact]
    public async Task ByDefault_NothingIsWritten()
    {
        await LinkJiraAsync(trackProgress: false);

        var update = await _tracker.AnnounceStartAsync(_projectId, Key, CancellationToken.None);

        Assert.Null(update);
        Assert.Empty(_writes.Requests);
    }

    [Fact]
    public async Task WhenTurnedOn_CommentsAndMovesTheCardToInProgress()
    {
        await LinkJiraAsync(trackProgress: true);

        var update = await _tracker.AnnounceStartAsync(_projectId, Key, CancellationToken.None);

        Assert.NotNull(update);
        Assert.True(update.State == TrackerUpdate.Done, update.Reason);
        Assert.True(update.Commented);
        Assert.Equal("Em andamento", update.Status);
        var comment = Assert.Single(_writes.Comments);
        // O corpo vai em JSON, com os acentos escapados: procura o trecho sem acento.
        Assert.Contains("O Spock iniciou a an", comment.JsonBody);
        var move = Assert.Single(Moves);
        Assert.Equal("21", JsonNode.Parse(move.JsonBody!)!["transition"]!["id"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("indeterminate")]
    [InlineData("done")]
    public async Task ACardThatAlreadyMoved_IsNeverMovedBack(string category)
    {
        _statusCategory = category;
        await LinkJiraAsync(trackProgress: true);

        var update = await _tracker.AnnounceStartAsync(_projectId, Key, CancellationToken.None);

        Assert.NotNull(update);
        Assert.Equal(TrackerUpdate.Done, update.State);
        Assert.Null(update.Status);
        Assert.Empty(Moves);
    }

    [Fact]
    public async Task ATaskOfAnotherProject_IsLeftAlone()
    {
        await LinkJiraAsync(trackProgress: true);

        var update = await _tracker.AnnounceStartAsync(_projectId, "OTHER-7", CancellationToken.None);

        Assert.Null(update);
        Assert.Empty(_writes.Requests);
    }

    [Fact]
    public async Task WhenTheProviderRefusesTheComment_StillTriesTheMoveAndNeverEchoesTheProviderText()
    {
        await LinkJiraAsync(trackProgress: true);
        _writes.Handler = request => request.Url.AbsolutePath.EndsWith("/comment", StringComparison.Ordinal)
            ? FakeWriteTransport.Status(403, """{"errorMessages":["texto do provedor com dados"]}""")
            : FakeWriteTransport.Status(204, "");

        var update = await _tracker.AnnounceStartAsync(_projectId, Key, CancellationToken.None);

        Assert.NotNull(update);
        Assert.Equal(TrackerUpdate.Partial, update.State);
        Assert.False(update.Commented);
        Assert.Equal("Em andamento", update.Status);
        Assert.DoesNotContain("texto do provedor", update.Reason);
        Assert.Single(Moves);
    }

    [Fact]
    public async Task WhenNothingCanBeWritten_ReportsFailedWithoutThrowing()
    {
        await LinkJiraAsync(trackProgress: true);
        _writes.Handler = _ => FakeWriteTransport.Status(403, """{"errorMessages":["segredo"]}""");

        var update = await _tracker.AnnounceStartAsync(_projectId, Key, CancellationToken.None);

        Assert.NotNull(update);
        Assert.Equal(TrackerUpdate.Failed, update.State);
        Assert.DoesNotContain("segredo", update.Reason);
    }

    [Fact]
    public async Task TheSwitch_IsOffInAnIntegrationLinkedBefore()
    {
        await LinkJiraAsync(trackProgress: false);

        var link = Assert.Single(_hub.Projects.List(_projectId));

        Assert.False(link.Policy.TrackProgress);
        Assert.False(ContextualizationPolicy.Closed.TrackProgress);
    }
}
