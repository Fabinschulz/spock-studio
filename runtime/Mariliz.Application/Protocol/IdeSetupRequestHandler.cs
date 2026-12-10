using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Mcp;

namespace Mariliz.Application.Protocol;

internal sealed class IdeSetupRequestHandler(IdeSetupService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.IdeSetup;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) =>
        new JsonObject { ["setup"] = IntegrationJson.Node(await service.ConfigureAsync(p.Str("ide"), p.Str("projectId"), p.Str("serverName"), ct)) };
}
