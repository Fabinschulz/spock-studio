using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;

namespace Mariliz.Infrastructure.Integrations;

// Os conectores desta versão são registrados aqui.
public static class LocalIntegrationHub
{
    // Um só transporte por processo: o motor de uma IDE monta um hub por chamada e não pode abrir um cliente HTTP novo a cada uma.
    private static readonly Lazy<HttpsOAuthTransport> OAuthTransport = new(() => new HttpsOAuthTransport());

    private static readonly Lazy<HttpsAttachmentTransport> AttachmentTransport = new(() => new HttpsAttachmentTransport());

    // writeTransport só vem do motor do aplicativo: os MCPs que as IDEs usam montam o hub sem ele e nunca escrevem num provedor.
    public static IntegrationHub Create(
        string dataRoot, WorkspaceAuthorizer workspace, IClock clock, IConnectorTransport transport,
        Action<string, int, string, System.Text.Json.Nodes.JsonObject, DateTimeOffset>? emit = null,
        IConnectorWriteTransport? writeTransport = null)
    {
        var client = new ConnectorClient(transport, clock);
        var oauthTransport = OAuthTransport.Value;
        var mcp = new McpClient(oauthTransport, AtlassianOAuth.Profile, clock);
        var connectors = new ConnectorRegistry([new GitHubConnector(client), new JiraConnector(client, clock, mcp, AttachmentTransport.Value, writeTransport)]);

        var vault = SecretVault(dataRoot);
        var oauthClient = new OAuthClient(oauthTransport, clock);
        IntegrationHub? hub = null;
        var tokens = new OAuthTokenProvider(oauthClient, vault, clock, connectionId => hub?.Connections.RecordRenewal(connectionId));
        hub = new IntegrationHub(
            new FileIntegrationStore(dataRoot), new FileSyncedDataStore(dataRoot), vault, connectors, workspace, clock,
            new FileAuditLog(dataRoot, clock), emit, new CliCredentialReader(new SystemProcessRunner()),
            new OAuthLogin(oauthClient, new LoopbackOAuthCallbackHost()), tokens, attachments: new FileAttachmentStorage(dataRoot), insights: new FileAttachmentInsightStore(dataRoot));
        return hub;
    }

    public static ISecretVault SecretVault(string dataRoot) => SecretVaults.For(SecretVaults.CurrentPlatform(), dataRoot, new SystemProcessRunner());
}
