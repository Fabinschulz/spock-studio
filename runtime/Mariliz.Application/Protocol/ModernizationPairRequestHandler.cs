using System.Text.Json.Nodes;
using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Protocol;

internal sealed class ModernizationPairRequestHandler(ModernizationPairService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.ModernizationPairs;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.ModernizationPairList => new JsonObject { ["pairs"] = IntegrationJson.Node(service.List()), ["projects"] = IntegrationJson.Node(service.Candidates()) },
        ProtocolMethods.ModernizationPairCreate => new JsonObject { ["pair"] = IntegrationJson.Node(service.Create(p.Str("legacyProjectId"), p.Str("modernProjectId"))) },
        ProtocolMethods.ModernizationPairRemove => new JsonObject { ["removal"] = IntegrationJson.Node(await service.RemoveAsync(p.Str("pairId"), ct)) },
        ProtocolMethods.ModernizationPairState => new JsonObject { ["space"] = IntegrationJson.Node(await service.SpaceAsync(p.Str("pairId"), ct)) },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };
}
