using System.Text.Json.Nodes;
using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Protocol;

internal sealed class ModernizationParityRequestHandler(ModernizationParityService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.ModernizationParity;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.ModernizationParityGet => Body(await service.ReadAsync(p.Str("pairId"), ct, Limit(p))),
        ProtocolMethods.ModernizationParityCompute => Body(await service.ComputeAsync(p.Str("pairId"), ct, Limit(p))),
        ProtocolMethods.ModernizationParityDeclare => Declared(await service.DeclareAsync(
            p.Str("pairId"), new ParityDeclarationRequest(p.Str("verdict"), p.Str("legacyCapabilityId"), p.OptionalStr("modernCapabilityId"), p.OptionalStr("reason")), ct)),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private static int Limit(RequestParams p) => p.OptionalInt("limit") ?? ParityMatchWire.DefaultLimit;

    private static JsonObject Body(ParityView view) => new()
    {
        ["parity"] = IntegrationJson.Node(view.Parity),
        ["declarations"] = IntegrationJson.Node(view.Declarations)
    };

    private static JsonObject Declared(ParityDeclared declared)
    {
        var body = Body(declared.View);
        body["declarationId"] = declared.DeclarationId;
        body["redacted"] = declared.Redacted;
        return body;
    }
}
