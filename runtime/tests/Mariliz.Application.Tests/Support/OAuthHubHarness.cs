using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using System.Web;
using Mariliz.Application.Integrations;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests.Support;

// O servidor de autorização e o servidor MCP respondem pelo mesmo transporte, como o motor os vê: pelo host.
internal sealed class RoutedOAuthTransport(FakeOAuthServer auth, FakeAtlassianMcp mcp) : IOAuthTransport
{
    public Task<ConnectorResponse> SendAsync(OAuthRequest request, CancellationToken ct) =>
        request.Method == "POST" && request.Url.Host == "mcp.atlassian.com" && request.Url.AbsolutePath == "/v2/mcp"
            ? mcp.SendAsync(request, ct)
            : auth.SendAsync(request, ct);
}

// A porta de retorno que o teste controla: o navegador "volta" quando o teste manda, e a espera respeita o prazo e o cancelamento.
internal sealed class ControlledCallbackHost : IOAuthCallbackHost
{
    public List<ControlledCallbackListener> Listeners { get; } = [];

    public IOAuthCallbackListener Open()
    {
        var listener = new ControlledCallbackListener();
        lock (Listeners) Listeners.Add(listener);
        return listener;
    }
}

internal sealed class ControlledCallbackListener : IOAuthCallbackListener
{
    private readonly TaskCompletionSource<IReadOnlyDictionary<string, string>> _reply = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Uri RedirectUri { get; } = new("http://127.0.0.1:53682/callback");
    public bool Disposed { get; private set; }

    public void Return(IReadOnlyDictionary<string, string> query) => _reply.TrySetResult(query);

    public async Task<IReadOnlyDictionary<string, string>> WaitAsync(string expectedState, TimeSpan timeout, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        try
        {
            return await _reply.Task.WaitAsync(limit.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw IntegrationErrors.OAuthTimeout();
        }
    }

    public void Dispose() => Disposed = true;
}

internal sealed class OAuthHubHarness : IDisposable
{
    public const string Site = "https://acme.atlassian.net";

    private readonly ConcurrentDictionary<string, TaskCompletionSource<JsonObject>> _completed = new();

    public TempProject Project { get; } = TempProject.Dotnet();
    public FakeClock Clock { get; } = new();
    public MemoryVault Vault { get; } = new();
    public MemoryAudit Audit { get; } = new();
    public FakeOAuthServer Auth { get; }
    public FakeAtlassianMcp Mcp { get; } = new();
    public ControlledCallbackHost Callback { get; } = new();
    public IntegrationHub Hub { get; }
    public EngineSession Session { get; }
    public string ProjectId { get; }
    public string DataDir => Project.DataDir;

    public OAuthHubHarness(TimeSpan? loginTimeout = null)
    {
        Audit.Now = () => Clock.UtcNow;
        Auth = new FakeOAuthServer(() => Clock.UtcNow);
        Mcp.AcceptsToken = token => token.StartsWith("access-", StringComparison.Ordinal);
        var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem());
        ProjectId = workspace.Authorize(Project.Root).Project!.ProjectId;

        var transport = new RoutedOAuthTransport(Auth, Mcp);
        var client = new ConnectorClient(new FakeConnectorTransport(), Clock);
        var connectors = new ConnectorRegistry(
            [new GitHubConnector(client), new JiraConnector(client, Clock, new McpClient(transport, AtlassianOAuth.Profile, Clock))]);
        var oauthClient = new OAuthClient(transport, Clock);
        IntegrationHub? hub = null;
        var tokens = new OAuthTokenProvider(oauthClient, Vault, Clock, id => hub!.Connections.RecordRenewal(id));
        Hub = hub = new IntegrationHub(
            new FileIntegrationStore(DataDir), new FileSyncedDataStore(DataDir), Vault, connectors, workspace, Clock, Audit,
            (runId, _, type, data, _) =>
            {
                if (type == OAuthConnectionService.CompletedEvent) _completed.GetOrAdd(runId, NewSource).TrySetResult(data);
            },
            oauthLogin: new OAuthLogin(oauthClient, Callback), oauthTokens: tokens, oauthTimeout: loginTimeout);
        Session = new EngineSession("test", integrations: Hub);
    }

    private static TaskCompletionSource<JsonObject> NewSource(string _) => new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<OAuthLoginStart> BeginAsync(string name = "Jira pela conta", string? connectionId = null) =>
        Hub.OAuth!.BeginAsync(
            IntegrationProviders.Jira, name, new Dictionary<string, string> { ["site"] = Site + "/" }, connectionId, CancellationToken.None);

    /// <summary>A pessoa aprova no navegador: o servidor emite o código e o navegador volta com ele e com o state da URL.</summary>
    public void Approve(OAuthLoginStart start, int listener = -1)
    {
        var url = new Uri(start.AuthorizationUrl);
        var state = HttpUtility.ParseQueryString(url.Query)["state"]!;
        var code = Auth.IssueCode(url);
        var target = Callback.Listeners[listener < 0 ? Callback.Listeners.Count - 1 : listener];
        target.Return(new Dictionary<string, string> { ["code"] = code, ["state"] = state });
    }

    public async Task<JsonObject> CompletedAsync(string loginId) =>
        await _completed.GetOrAdd(loginId, NewSource).Task.WaitAsync(TimeSpan.FromSeconds(10));

    /// <summary>Entra de ponta a ponta e devolve a conexão criada.</summary>
    public async Task<IntegrationConnection> SignInAsync(string name = "Jira pela conta")
    {
        var start = await BeginAsync(name);
        Approve(start);
        var done = await CompletedAsync(start.LoginId);
        Assert.Equal(OAuthConnectionService.Connected, done["status"]!.GetValue<string>());
        return Hub.Connections.Require(done["connectionId"]!.GetValue<string>());
    }

    public JsonObject Request(string method, JsonObject parameters) =>
        Session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;

    public string EverythingOnDisk() =>
        string.Join("\n", Directory.EnumerateFiles(DataDir, "*", SearchOption.AllDirectories).Select(File.ReadAllText));

    public void Dispose() => Project.Dispose();
}
