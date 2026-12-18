using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Cloud;

public sealed class CloudHub
{
    /// <param name="runner">Só o motor do aplicativo recebe um: ele é quem roda o login do CLI da nuvem, a pedido da pessoa. O MCP das IDEs não.</param>
    /// <param name="emit">Por onde o motor avisa a tela do código do login e do término.</param>
    public CloudHub(ICloudStore store, CloudProviderRegistry providers, WorkspaceAuthorizer workspace, IClock clock, IAuditLog audit,
        IProcessRunner? runner = null, Action<string, int, string, JsonObject, DateTimeOffset>? emit = null, TimeSpan? loginTimeout = null)
    {
        Providers = providers;
        Connections = new CloudConnectionService(store, providers, clock, audit);
        Projects = new CloudProjectService(store, Connections, providers, workspace, clock, audit);
        Reads = new CloudReadService(Connections, Projects, providers, clock, audit);
        if (runner is not null) Login = new CloudLoginService(Connections, providers, runner, clock, audit, emit, loginTimeout);
    }

    public CloudProviderRegistry Providers { get; }
    public CloudConnectionService Connections { get; }
    public CloudProjectService Projects { get; }
    public CloudReadService Reads { get; }

    /// <summary>Nulo fora do motor do aplicativo.</summary>
    public CloudLoginService? Login { get; }
}
