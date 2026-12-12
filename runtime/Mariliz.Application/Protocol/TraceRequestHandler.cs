using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Trace;

namespace Mariliz.Application.Protocol;

internal sealed class TraceRequestHandler(ExecutionTraceService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Trace;

    Task<JsonObject> IRequestHandler.HandleAsync(string method, RequestParams p, CancellationToken ct) => Task.FromResult(Handle(method, p));

    public JsonObject Handle(string method, RequestParams p) => method switch
    {
        ProtocolMethods.TimelineTraces => IntegrationJson.Node(service.Read(p.Str("projectId"), p.OptionalStr("connectionId"), p.OptionalInt("limit")))!.AsObject(),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };
}
