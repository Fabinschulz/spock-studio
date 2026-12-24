using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Analysis.Parity;

// O que volta é texto de fora: o vocabulário é conferido contra os nomes fechados do contrato e cada trecho é limitado antes de chegar a quem chama.
internal static partial class ParitySpaceWire
{
    public const string StartSchema = "ai.parity.start.v1";
    public const string AckSchema = "ai.parity.ack.v1";
    private const int MaxText = 600;
    private const int MaxItems = 40;
    internal static readonly string[] Roles = [ParityRoles.Legacy, ParityRoles.Modern];

    public static JsonObject Request(string parityId, ModernizationPair pair, string action, string knowledgeRoot) => new()
    {
        ["schema"] = StartSchema,
        ["parityId"] = parityId,
        ["pairId"] = pair.Id,
        ["action"] = action,
        ["knowledgeRoot"] = knowledgeRoot,
        ["sides"] = new JsonObject
        {
            [ParityRoles.Legacy] = new JsonObject { ["projectId"] = pair.LegacyProjectId },
            [ParityRoles.Modern] = new JsonObject { ["projectId"] = pair.ModernProjectId }
        }
    };

    public static ParitySpaceReport Read(JsonObject ack, string parityId, ModernizationPair pair, string action)
    {
        if (ack.Text("schema") != AckSchema || ack.Text("parityId") != parityId || ack.Text("pairId") != pair.Id) throw EngineErrors.AiRuntimeInvalidResponse();
        switch (ack.Text("status"))
        {
            case "rejected":
                throw new EngineException("PARITY_REJECTED", "O runtime de IA recusou o pedido do espaço de comparação.");
            case "failed":
                return Unknown(pair, action, answered: true, Code(ack.Text("failure")),
                    "O arquivo do espaço de comparação deste par não pôde ser lido. Abrir o espaço de novo o refaz.");
            case "completed" or "completed_with_limitations":
                break;
            default:
                throw EngineErrors.AiRuntimeInvalidResponse();
        }

        if (ack.Text("action") != action) throw EngineErrors.AiRuntimeInvalidResponse();
        var sides = Section(ack, "sides");
        var blindSpots = Items(ack, "blindSpots").Select(BlindSpot).ToList();
        // Uma resposta sem ponto cego pareceria dizer que nada falta comparar: o contrato não deixa, e o leitor também não.
        if (blindSpots.Count == 0) throw EngineErrors.AiRuntimeInvalidResponse();
        return new ParitySpaceReport(
            pair.Id, action, true, Clip(ack.Text("generatedAt"), 40),
            Side(Section(sides, ParityRoles.Legacy), pair.LegacyProjectId),
            Side(Section(sides, ParityRoles.Modern), pair.ModernProjectId),
            Space(Section(ack, "space")),
            blindSpots,
            Items(ack, "limitations").Select(Limitation).ToList());
    }

    /// <summary>O relatório de quando nada pôde ser lido: os estados ficam "unknown" e o motivo vai dito, nunca uma lista vazia.</summary>
    public static ParitySpaceReport Unknown(ModernizationPair pair, string action, bool answered, string code, string message) => new(
        pair.Id, action, answered, null,
        new ParitySide(pair.LegacyProjectId, ParityIndexStates.Unknown, null, null, 0),
        new ParitySide(pair.ModernProjectId, ParityIndexStates.Unknown, null, null, 0),
        new ParitySpace(ParitySpaceStates.Unknown, ParitySpaceChanges.None, null, null, null, false, []),
        [new ParityBlindSpot("nothing_read", "Nada foi lido dos dois índices nem do espaço de comparação: esta resposta não diz nada sobre o par.", null)],
        [new ParityLimitation(code, message, null)]);

    internal static ParitySide Side(JsonObject side, string projectId) =>
        side.Text("projectId") == projectId
            ? new ParitySide(projectId, Closed(side.Text("index"), ParityIndexStates.FromRuntime), Revision(side["graphRevision"]), Revision(side["schemaVersion"]), Count(side["files"]))
            : throw EngineErrors.AiRuntimeInvalidResponse();

    internal static ParitySpace Space(JsonObject space)
    {
        var state = Closed(space.Text("state"), ParitySpaceStates.FromRuntime);
        var recorded = space["recorded"] as JsonObject;
        var stale = Section(space, "stale");
        // Sem espaço não há revisão gravada, e com espaço as duas vêm: o contrário é resposta fora do contrato.
        if (recorded is null != (state == ParitySpaceStates.Absent)) throw EngineErrors.AiRuntimeInvalidResponse();
        return new ParitySpace(
            state, Closed(space.Text("change"), ParitySpaceChanges.All),
            recorded is null ? null : Clip(space.Text("createdAt"), 40),
            recorded is null ? null : Count(recorded[ParityRoles.Legacy]),
            recorded is null ? null : Count(recorded[ParityRoles.Modern]),
            stale["checked"] is JsonValue flag && flag.TryGetValue<bool>(out var known) ? known : throw EngineErrors.AiRuntimeInvalidResponse(),
            Strings(stale["sides"]).Select(role => Closed(role, Roles)).Distinct(StringComparer.Ordinal).ToList());
    }

    internal static ParityBlindSpot BlindSpot(JsonObject item) =>
        new(Clip(item.Text("kind"), 40), Clip(item.Text("detail"), MaxText), Role(item["where"]));

    internal static ParityLimitation Limitation(JsonObject item) => new(Code(item.Text("code")), Clip(item.Text("message"), MaxText), Role(item["side"]));

    internal static string? Role(JsonNode? node) => node is null ? null : Closed(node is JsonValue value && value.TryGetValue<string>(out var text) ? text : "", Roles);

    internal static JsonObject Section(JsonObject parent, string name) => parent[name] as JsonObject ?? throw EngineErrors.AiRuntimeInvalidResponse();

    private static IEnumerable<JsonObject> Items(JsonObject parent, string name) =>
        (parent[name] as JsonArray ?? throw EngineErrors.AiRuntimeInvalidResponse()).Select(node => node as JsonObject ?? throw EngineErrors.AiRuntimeInvalidResponse()).Take(MaxItems);

    internal static IEnumerable<string> Strings(JsonNode? node) =>
        (node as JsonArray ?? throw EngineErrors.AiRuntimeInvalidResponse()).Select(item => item is JsonValue value && value.TryGetValue<string>(out var text) ? text : "");

    internal static string Closed(string value, string[] allowed) => allowed.Contains(value) ? value : throw EngineErrors.AiRuntimeInvalidResponse();

    internal static int Count(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<int>(out var number) && number >= 0 ? number : throw EngineErrors.AiRuntimeInvalidResponse();

    internal static int? Revision(JsonNode? node) => node is null ? null : Count(node);

    internal static string Clip(string text, int max)
    {
        var trimmed = text.Trim();
        return trimmed.Length > max ? trimmed[..max] : trimmed;
    }

    internal static string Code(string code) => CodePattern().IsMatch(code) ? code : "DESCONHECIDO";

    [GeneratedRegex(@"^[A-Z][A-Z0-9_]{0,63}\z")]
    private static partial Regex CodePattern();
}
