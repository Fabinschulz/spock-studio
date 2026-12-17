using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.WorkContext;

namespace Mariliz.Application.Protocol;

internal sealed class WorkContextRequestHandler(WorkContextService context, BlockerInvestigator blockers) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.WorkContext;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.EngineeringWorkContext => IntegrationJson.Node(await context.ReadAsync(p.Str("projectId"), ct))!.AsObject(),
        ProtocolMethods.EngineeringBlockers => IntegrationJson.Node(await blockers.InvestigateAsync(p.Str("projectId"), ct))!.AsObject(),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };
}
