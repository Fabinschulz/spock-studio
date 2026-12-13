using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Integrations;

public sealed class IntegrationHub
{
    public IntegrationHub(
        IIntegrationStore store,
        ISyncedDataStore data,
        ISecretVault vault,
        ConnectorRegistry connectors,
        WorkspaceAuthorizer workspace,
        IClock clock,
        IAuditLog audit,
        Action<string, int, string, System.Text.Json.Nodes.JsonObject, DateTimeOffset>? emit = null,
        ICliCredentialReader? cliCredentials = null,
        OAuthLogin? oauthLogin = null,
        OAuthTokenProvider? oauthTokens = null,
        TimeSpan? oauthTimeout = null,
        IAttachmentStorage? attachments = null,
        AttachmentLimits? attachmentLimits = null,
        IAttachmentInsightStore? insights = null)
    {
        var activity = new SyncActivity();
        Audit = audit;
        Connectors = connectors;
        Activity = activity;
        VaultAvailable = vault.Available;
        VaultName = vault.Name;
        VaultHint = vault.Available ? null : vault.UnavailableHint;
        Connections = new ConnectionService(store, vault, connectors, clock, audit, cliCredentials, oauthTokens);
        if (oauthLogin is not null && oauthTokens is not null)
            OAuth = new OAuthConnectionService(Connections, connectors, oauthLogin, oauthTokens, vault, clock, emit, oauthTimeout);
        Projects = new ProjectIntegrationService(store, data, Connections, connectors, workspace, activity, clock, audit);
        Reach = new ConnectionReachService(store, connectors, workspace);
        ExternalKnowledge = new ExternalKnowledge(store, data, connectors, workspace);
        Sync = new SyncService(Projects, Connections, connectors, data, activity, clock, audit, emit);
        Insights = insights;
        Tickets = new WorkItemTicketService(Projects, Connections, connectors, data, activity, clock, audit, attachments, attachmentLimits);
        PullRequests = new PullRequestInspector(Projects, Connections, connectors, clock, audit);
    }

    /// <summary>O ticket inteiro de um item e o download dos anexos permitidos.</summary>
    public WorkItemTicketService Tickets { get; }

    /// <summary>As leituras dos anexos do ticket (texto extraído, imagem interpretada); nulo quando o motor foi montado sem o armazenamento.</summary>
    public IAttachmentInsightStore? Insights { get; }

    public ConnectorRegistry Connectors { get; }
    public ConnectionService Connections { get; }

    /// <summary>Nulo quando o motor foi montado sem login pela conta (os MCPs só leem conexões que já existem).</summary>
    public OAuthConnectionService? OAuth { get; }
    public ProjectIntegrationService Projects { get; }
    public ConnectionReachService Reach { get; }

    public ExternalKnowledge ExternalKnowledge { get; }
    public SyncService Sync { get; }

    /// <summary>Lê um pull request ao vivo, só para a pessoa ver (commits, diff, checks, comentários). Não grava nada do pull request.</summary>
    public PullRequestInspector PullRequests { get; }
    public SyncActivity Activity { get; }
    public bool VaultAvailable { get; }

    public string VaultName { get; }

    public string? VaultHint { get; }

    public IAuditLog Audit { get; }

    public IAuditReader? AuditReader => Audit as IAuditReader;
}
