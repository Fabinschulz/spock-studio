using System.Text.Json.Nodes;
using Mariliz.Application.GitIgnore;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Protocol;

internal sealed class GitIgnoreRequestHandler(GitIgnoreService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.GitIgnore;

    async Task<JsonObject> IRequestHandler.HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.GitIgnorePlan => IntegrationJson.Node(await service.PlanAsync(p.Str("projectId"), ct))!.AsObject(),
        ProtocolMethods.GitIgnoreApply => new JsonObject { ["runId"] = service.StartApply(p.Str("projectId"), p.Str("planId")).RunId },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };
}
