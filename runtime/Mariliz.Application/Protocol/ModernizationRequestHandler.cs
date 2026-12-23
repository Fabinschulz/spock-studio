using System.Text.Json.Nodes;
using Mariliz.Application.Analysis;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;

namespace Mariliz.Application.Protocol;

internal sealed class ModernizationRequestHandler(ModernizationService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Modernization;

    Task<JsonObject> IRequestHandler.HandleAsync(string method, RequestParams p, CancellationToken ct) => Task.FromResult(Handle(method, p));

    public JsonObject Handle(string method, RequestParams p) => method switch
    {
        ProtocolMethods.ModernizationPlan => new JsonObject { ["modernization"] = ModernizationService.Json(service.Read(p.Str("projectId"))) },
        ProtocolMethods.ModernizationDecide => new JsonObject
        {
            ["modernization"] = ModernizationService.Json(service.Decide(p.Str("projectId"), p.Str("stepId"), Approve(p.Str("decision")), p.OptionalStr("rationale")))
        },
        ProtocolMethods.ModernizationDestinationGet => new JsonObject { ["destination"] = IntegrationJson.Node(service.Destination.Read(p.Str("projectId"))) },
        ProtocolMethods.ModernizationDestinationRecord => RecordDestination(p),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private JsonObject RecordDestination(RequestParams p)
    {
        var constraints = p.ObjectOrEmpty("constraints");
        var (destination, decisionId, redacted) = service.Destination.Record(p.Str("projectId"), new DestinationRequest(
            [.. Items(p, "versions").Select(item => new DestinationVersionRequest(Text(item, "technology", "versions"), Text(item, "version", "versions")))],
            p.Str("rationale"),
            OptionalText(constraints, "database", "constraints"), OptionalText(constraints, "hosting", "constraints"), OptionalText(constraints, "pipeline", "constraints"),
            [.. Items(p, "discarded").Select(item => new DiscardedAlternative(Text(item, "option", "discarded"), Text(item, "reason", "discarded")))],
            p.OptionalStr("destinationProjectId")));
        return new JsonObject { ["destination"] = IntegrationJson.Node(destination), ["decisionId"] = decisionId, ["redacted"] = redacted };
    }

    private static IEnumerable<JsonObject> Items(RequestParams p, string name)
    {
        if (p.Values?[name] is null) return [];
        if (p.Values[name] is not JsonArray items || items.Any(item => item is not JsonObject))
            throw new ParamException($"'{name}' precisa ser uma lista de objetos.");
        return items.Cast<JsonObject>();
    }

    private static string Text(JsonObject item, string name, string list) =>
        OptionalText(item, name, list) ?? throw new ParamException($"'{list}.{name}' é obrigatório.");

    private static string? OptionalText(JsonObject item, string name, string list)
    {
        if (item[name] is null) return null;
        return item[name] is JsonValue value && value.TryGetValue<string>(out var text)
            ? string.IsNullOrWhiteSpace(text) ? null : text
            : throw new ParamException($"'{list}.{name}' precisa ser um texto.");
    }

    private static bool Approve(string decision) => decision switch
    {
        ModernizationDecisions.Approved => true,
        ModernizationDecisions.Rejected => false,
        _ => throw new ParamException("'decision' é approved ou rejected.")
    };
}
