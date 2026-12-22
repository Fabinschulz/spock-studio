using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Management.Impact;

// O que volta é texto de fora: o vocabulário é conferido contra os nomes fechados do contrato e cada trecho é limitado antes de chegar a quem chama.
internal static partial class ChangeImpactWire
{
    public const int MaxMilliseconds = 60_000;
    public const int MaxMillisecondsWithModel = 180_000;
    private const int MaxText = 600;
    private const int MaxItems = 400;
    private static readonly string[] Bands = ["baixa", "média", "alta atenção"];
    private static readonly string[] Strengths = ["strong", "probable", "possible"];
    private static readonly string[] Roles = ["changed", "dependent"];
    private static readonly string[] Sources = ["none", "model"];

    public static JsonObject Request(string impactId, string executionId, string projectId, string knowledgeRoot, ChangeToAnalyze change, ModelGrant? grant)
    {
        var request = new JsonObject
        {
            ["schema"] = "ai.impact.start.v1",
            ["impactId"] = impactId,
            ["executionId"] = executionId,
            ["projectId"] = projectId,
            ["knowledgeRoot"] = knowledgeRoot,
            ["change"] = Change(change),
            ["policy"] = new JsonObject { ["modelAllowed"] = grant is not null },
            ["limits"] = new JsonObject
            {
                ["maxMilliseconds"] = grant is null ? MaxMilliseconds : MaxMillisecondsWithModel,
                ["maxTokens"] = grant?.TokenBudget ?? 0
            }
        };
        if (grant is not null) request["broker"] = new JsonObject { ["url"] = grant.Url, ["token"] = grant.Token };
        return request;
    }

    public static ChangeImpact Read(JsonObject ack, string impactId)
    {
        if (ack.Text("schema") != "ai.impact.ack.v1" || ack.Text("impactId") != impactId) throw EngineErrors.AiRuntimeInvalidResponse();
        switch (ack.Text("status"))
        {
            case "rejected":
                throw new EngineException("IMPACT_REJECTED", "O runtime de IA recusou o pedido de impacto da mudança.");
            case "failed":
                throw new EngineException("IMPACT_FAILED", $"A análise de impacto falhou ({Code(ack.Text("failure"))}).");
            case "completed" or "completed_with_limitations":
                break;
            default:
                throw EngineErrors.AiRuntimeInvalidResponse();
        }

        var graph = Section(ack, "graph");
        var attention = Section(ack, "attention");
        var dependents = Section(graph, "dependents");
        return new ChangeImpact(
            impactId,
            ack.Text("status"),
            Scope(Section(ack, "change")),
            Count(graph["depth"]),
            Items(dependents).Select(Dependent).ToList(),
            Count(dependents["total"]),
            Items(attention, "order").Select(Attention).ToList(),
            Rules(Section(attention, "rules")),
            Items(Section(ack, "tests")).Select(Test).ToList(),
            Items(Section(Section(ack, "boundaries"), "crossings")).Select(Crossing).ToList(),
            Items(ack, "blindSpots").Select(BlindSpot).ToList(),
            Narrative(Section(ack, "narrative")),
            Items(ack, "limitations").Select(Limitation).ToList());
    }

    private static JsonObject Change(ChangeToAnalyze change)
    {
        var body = new JsonObject
        {
            ["files"] = new JsonArray(change.Files.Select(file => (JsonNode)file).ToArray()),
            ["modules"] = new JsonArray(change.Modules.Select(module => (JsonNode)module).ToArray())
        };
        if (change.Text.Length > 0) body["text"] = change.Text;
        return body;
    }

    private static ImpactScope Scope(JsonObject change) => new(
        Count(change["files"]), Count(change["modules"]), Count(change["seeds"]), Count(change["fromModules"]),
        Strings(change["unknownModules"]).Select(name => Clip(name, 200)).ToList());

    private static ImpactDependent Dependent(JsonObject item) => new(
        Path(item), Clip(item.Text("kind"), 40), Distance(item["distance"]), Closed(item.Text("strength"), Strengths),
        Clip(item.Text("pathConfidence"), 40), Clip(item.Text("via"), 500));

    private static ImpactAttention Attention(JsonObject item) => new(
        Path(item), Closed(item.Text("role"), Roles), Clip(item.Text("module"), 200), Closed(item.Text("band"), Bands),
        Items(item, "signals").Select(signal => new ImpactSignal(Clip(signal.Text("name"), 40), Clip(signal.Text("value"), MaxText))).ToList());

    private static IReadOnlyList<ImpactRule> Rules(JsonObject rules) =>
        [.. Items(rules, "bands").Select(item => new ImpactRule(Closed(item.Text("band"), Bands), Clip(item.Text("rule"), MaxText)))];

    private static ImpactTest Test(JsonObject item) => new(Path(item), Clip(item.Text("reason"), 40), Closed(item.Text("strength"), Strengths));

    private static ImpactCrossing Crossing(JsonObject item) => new(
        Clip(item.Text("dependentModule"), 200), Clip(item.Text("changedModule"), 200), Count(item["relations"]));

    private static ImpactBlindSpot BlindSpot(JsonObject item) =>
        new(Clip(item.Text("kind"), 60), Clip(item.Text("detail"), MaxText), item["where"] is JsonValue ? Clip(item.Text("where"), 200) : null);

    private static ImpactNarrative Narrative(JsonObject narrative)
    {
        var source = Closed(narrative.Text("source"), Sources);
        var summary = narrative["summary"] is JsonObject body ? Clip(body.Text("text"), MaxText) : null;
        if (source == "none" && summary is not null) throw EngineErrors.AiRuntimeInvalidResponse();
        return new ImpactNarrative(
            source, summary,
            Items(narrative, "lookFirst").Select(Look).ToList(),
            Items(narrative, "testsFirst").Select(Look).ToList());
    }

    private static ImpactLookFirst Look(JsonObject item) => new(Path(item, "file"), Clip(item.Text("reason"), MaxText));

    private static ImpactLimitation Limitation(JsonObject item) => new(Code(item.Text("code")), Clip(item.Text("message"), MaxText));

    private static JsonObject Section(JsonObject parent, string name) => parent[name] as JsonObject ?? throw EngineErrors.AiRuntimeInvalidResponse();

    private static IEnumerable<JsonObject> Items(JsonObject parent, string name = "items") =>
        (parent[name] as JsonArray ?? throw EngineErrors.AiRuntimeInvalidResponse()).Select(node => node as JsonObject ?? throw EngineErrors.AiRuntimeInvalidResponse()).Take(MaxItems);

    private static IEnumerable<string> Strings(JsonNode? node) =>
        node is JsonArray array ? array.OfType<JsonValue>().Select(value => value.TryGetValue<string>(out var text) ? text : null).OfType<string>() : [];

    private static string Path(JsonObject item, string name = "file")
    {
        var path = item.Text(name);
        return path.Length is > 0 and <= 500 && !path.StartsWith('/') && !path.StartsWith('@') && !path.Contains('\\') && !path.Split('/').Contains("..")
            ? path
            : throw EngineErrors.AiRuntimeInvalidResponse();
    }

    private static string Closed(string value, string[] allowed) => allowed.Contains(value) ? value : throw EngineErrors.AiRuntimeInvalidResponse();

    private static int Count(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<int>(out var number) && number >= 0 ? number : throw EngineErrors.AiRuntimeInvalidResponse();

    private static int Distance(JsonNode? node) => Count(node) is var number and >= 1 ? number : throw EngineErrors.AiRuntimeInvalidResponse();

    private static string Clip(string text, int max)
    {
        var trimmed = text.Trim();
        return trimmed.Length > max ? trimmed[..max] : trimmed;
    }

    private static string Code(string code) => CodePattern().IsMatch(code) ? code : "DESCONHECIDO";

    [GeneratedRegex(@"^[A-Z][A-Z0-9_]{0,63}\z")]
    private static partial Regex CodePattern();
}
