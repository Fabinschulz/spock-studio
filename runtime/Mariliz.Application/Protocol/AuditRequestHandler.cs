using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Protocol;

internal sealed class AuditRequestHandler(ProjectAuditService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Audit;

    Task<JsonObject> IRequestHandler.HandleAsync(string method, RequestParams p, CancellationToken ct) => Task.FromResult(Handle(method, p));

    public JsonObject Handle(string method, RequestParams p) => method switch
    {
        ProtocolMethods.AuditRead => IntegrationJson.Node(service.Read(p.Str("projectId"), p.StringList("categories"), p.OptionalInt("limit"), p.OptionalMoment("before")))!.AsObject(),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };
}
