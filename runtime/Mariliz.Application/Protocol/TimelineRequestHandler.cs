using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Timeline;

namespace Mariliz.Application.Protocol;

internal sealed class TimelineRequestHandler(ProjectTimelineService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Timeline;

    Task<JsonObject> IRequestHandler.HandleAsync(string method, RequestParams p, CancellationToken ct) => Task.FromResult(Handle(method, p));

    public JsonObject Handle(string method, RequestParams p) => method switch
    {
        ProtocolMethods.TimelineRead => IntegrationJson.Node(service.Read(p.Str("projectId"), p.StringList("kinds"), p.OptionalInt("limit"), p.OptionalMoment("before")))!.AsObject(),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };
}
