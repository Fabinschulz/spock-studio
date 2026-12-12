using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Protocol;

// Só leitura: nenhum método daqui escreve no provedor nem grava o pull request. A credencial nunca aparece na resposta.
internal sealed class PullRequestRequestHandler(PullRequestInspector inspector) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.PullRequest;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.ManagementPullRequestDetail => new JsonObject
        {
            ["view"] = IntegrationJson.Node(await inspector.InspectAsync(
                p.Str("projectId"), p.OptionalStr("integrationId"), p.Str("number"), p.OptionalStr("key"), p.OptionalStr("branch"), ct))
        },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };
}
