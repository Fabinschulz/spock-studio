using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Mcp;

namespace Mariliz.Application.Protocol;

internal sealed class IdeDiagnosticsRequestHandler(IdeDiagnosticsService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.IdeDiagnostic;

    public Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) =>
        Task.FromResult(new JsonObject { ["diagnostics"] = IntegrationJson.Node(service.Read(p.Str("projectId"))) });
}
