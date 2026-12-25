using System.Text.Json.Nodes;
using Mariliz.Application.Analysis;
using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Protocol;

internal sealed class ModernizationGateRequestHandler(ModernizationGateService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.ModernizationGate;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.ModernizationGates => new JsonObject { ["gates"] = IntegrationJson.Node(await service.ReadAsync(p.Str("projectId"), ct)) },
        ProtocolMethods.ModernizationComplete => Completed(await service.CompleteAsync(p.Str("projectId"), p.Str("stepId"), ct)),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private static JsonObject Completed(ModernizationCompleted completed) => new()
    {
        ["modernization"] = ModernizationService.Json(completed.Modernization),
        ["gates"] = IntegrationJson.Node(completed.Gates)
    };
}
