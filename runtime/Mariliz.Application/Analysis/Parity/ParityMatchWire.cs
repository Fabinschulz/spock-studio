using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Wire = Mariliz.Application.Analysis.Parity.ParitySpaceWire;

namespace Mariliz.Application.Analysis.Parity;

// Leitor estrito: campo fora do contrato recusa a resposta inteira. É o que impede uma probabilidade, uma nota ou um estado de paridade de chegar
// a quem chama por um campo a mais, e uma correspondência de sair confirmada por nome.
internal static partial class ParityMatchWire
{
    public const string StartSchema = "ai.parity.match.start.v1";
    public const string AckSchema = "ai.parity.match.ack.v1";
    public const int DefaultLimit = 200;
    public const int MaxLimit = 500;
    internal const int MaxSpots = 60;
    internal const int MaxLimitations = 30;
    internal const int MaxEvidence = 8;
    internal const int MaxListed = 10;

    // Estes quatro valem para qualquer casamento: sem eles a resposta pareceria dizer que tudo foi comparado.
    internal static readonly string[] FixedBlindSpots = ["data_not_read", "not_equivalence", "calls_outside_core", "shape_not_fingerprint"];

    internal static readonly string[] Classes = ["resolved", "approved", "extracted", "declared", "inferred", "ambiguous", "broken"];
    private static readonly string[] Findings =
    [
        "route_equal", "route_differs", "calls_same", "calls_contained", "calls_overlap", "calls_partial", "calls_disjoint", "calls_only_legacy", "calls_only_modern",
        "shape_equal", "name_similar"
    ];
    internal static readonly string[] NotComparedReasons = ["route_layout", "route_unresolved", "calls_legacy_side", "calls_modern_side", "calls_legacy_empty", "calls_modern_empty"];
    private static readonly string[] Completed =
    [
        "schema", "parityId", "pairId", "action", "status", "generatedAt", "sides", "space", "matching", "capabilities", "counts", "correspondences", "unmatched", "cut",
        "blindSpots", "limitations"
    ];

    private static readonly string[] Failed = ["schema", "parityId", "pairId", "action", "status", "failure", "generatedAt"];

    public static JsonObject Request(string parityId, ModernizationPair pair, string action, string knowledgeRoot, int limit)
    {
        var request = Wire.Request(parityId, pair, action, knowledgeRoot);
        request["schema"] = StartSchema;
        request["limit"] = limit;
        return request;
    }

    public static ParityMatchReport Read(JsonObject ack, string parityId, ModernizationPair pair, string action, int limit)
    {
        if (ack.Text("schema") != AckSchema || ack.Text("parityId") != parityId || ack.Text("pairId") != pair.Id) throw Invalid();
        switch (ack.Text("status"))
        {
            case "rejected":
                throw new EngineException("PARITY_MATCH_REJECTED", "O runtime de IA recusou o pedido do casamento do par.");
            case "failed":
                // Falha não traz correspondência nem contagem: o que vier além do motivo é resposta fora do contrato.
                Only(ack, Failed);
                if (ack.Text("action") != action || ack.Text("failure").Length == 0) throw Invalid();
                return Unknown(pair, action, limit, answered: true, Wire.Code(ack.Text("failure")),
                    "O arquivo do espaço de comparação deste par não pôde ser lido. Calcular o casamento de novo o refaz.");
            case "completed" or "completed_with_limitations":
                break;
            default:
                throw Invalid();
        }

        Only(ack, Completed);
        if (ack.Text("action") != action) throw Invalid();
        var sides = Wire.Section(ack, "sides");
        var matching = Matching(Wire.Section(ack, "matching"));
        var blindSpots = List(ack, "blindSpots", MaxSpots).Select(Wire.BlindSpot).ToList();
        if (FixedBlindSpots.Any(kind => blindSpots.All(spot => spot.Kind != kind))) throw Invalid();
        var limitations = List(ack, "limitations", MaxLimitations).Select(Wire.Limitation).ToList();
        var capabilities = Nullable(ack["capabilities"]);
        var counts = Nullable(ack["counts"]);
        var correspondences = List(ack, "correspondences", MaxLimit).Select(Correspondence).ToList();
        var unmatched = Exact(Wire.Section(ack, "unmatched"), Wire.Roles);
        var legacy = List(unmatched, ParityRoles.Legacy, MaxLimit).Select(Unmatched).ToList();
        var modern = List(unmatched, ParityRoles.Modern, MaxLimit).Select(Unmatched).ToList();
        var cut = Cut(Wire.Section(ack, "cut"));
        var space = Wire.Space(Wire.Section(ack, "space"));

        // "completed" quer dizer sem ressalva: com limitação o estado tem de dizer.
        if (ack.Text("status") == "completed" != (limitations.Count == 0)) throw Invalid();
        if (cut.Limit != limit || correspondences.Count > limit || legacy.Count > limit || modern.Count > limit) throw Invalid();
        // Casamento pronto traz as contagens e vale para um espaço pronto; fora disso nada é listado e a limitação diz o motivo.
        if (matching.Valid)
        {
            if (capabilities is null || counts is null || !space.Valid) throw Invalid();
        }
        else if (capabilities is not null || counts is not null || correspondences.Count + legacy.Count + modern.Count > 0 || limitations.Count == 0)
        {
            throw Invalid();
        }

        return new ParityMatchReport(
            pair.Id, action, true, Wire.Clip(ack.Text("generatedAt"), 40),
            Wire.Side(Wire.Section(sides, ParityRoles.Legacy), pair.LegacyProjectId),
            Wire.Side(Wire.Section(sides, ParityRoles.Modern), pair.ModernProjectId),
            space, matching,
            capabilities is null ? null : SideCapabilities(Wire.Section(Exact(capabilities, Wire.Roles), ParityRoles.Legacy)),
            capabilities is null ? null : SideCapabilities(Wire.Section(capabilities, ParityRoles.Modern)),
            counts is null ? null : Counts(counts),
            correspondences, legacy, modern, cut, blindSpots, limitations);
    }

    /// <summary>O relatório de quando nada pôde ser lido: os estados ficam "unknown" e o motivo vai dito, nunca uma lista vazia que pareça "nada casou".</summary>
    public static ParityMatchReport Unknown(ModernizationPair pair, string action, int limit, bool answered, string code, string message)
    {
        var space = Wire.Unknown(pair, action, answered, code, message);
        return new ParityMatchReport(
            pair.Id, action, answered, null, space.Legacy, space.Modern, space.Space,
            new ParityMatching(ParityMatchStates.Unknown, ParityMatchChanges.None, null, 0), null, null, null, [], [], [], new ParityMatchCut(limit, 0, 0, 0, 0, 0),
            [new ParityBlindSpot("nothing_read", "Nada foi lido dos dois índices nem do casamento guardado: esta resposta não diz nada sobre o par, nem que falta migrar, nem que já foi migrado.", null)],
            space.Limitations);
    }

    internal static ParityMatching Matching(JsonObject matching)
    {
        Only(matching, ["state", "change", "computedAt", "rules"]);
        var state = Wire.Closed(matching.Text("state"), ParityMatchStates.FromRuntime);
        var computedAt = Optional(matching["computedAt"], 40);
        var rules = Wire.Count(matching["rules"]);
        // Sem casamento guardado não há data de cálculo, e com casamento ela vem: o contrário é resposta fora do contrato.
        if (rules < 1 || computedAt is null != (state == ParityMatchStates.Absent)) throw Invalid();
        return new ParityMatching(state, Wire.Closed(matching.Text("change"), ParityMatchChanges.All), computedAt, rules);
    }

    private static ParityCorrespondence Correspondence(JsonObject item)
    {
        Only(item, ["id", "kind", "confidence", "basis", "legacy", "modern", "evidence", "rivals", "notCompared"]);
        var id = item.Text("id");
        var kind = Wire.Closed(item.Text("kind"), ParityCorrespondenceKinds.All);
        var confidence = Wire.Closed(item.Text("confidence"), Classes);
        var basis = Distinct(item["basis"], ParityEvidenceKinds.All);
        var evidence = Exact(Wire.Section(item, "evidence"), ["for", "against"]);
        var pro = List(evidence, "for", MaxEvidence).Select(Evidence).ToList();
        var against = List(evidence, "against", MaxEvidence).Select(Evidence).ToList();
        var rivals = Exact(Wire.Section(item, "rivals"), Wire.Roles);

        if (!IdPattern().IsMatch(id) || basis.Count == 0 || pro.Count == 0) throw Invalid();
        // Toda evidência que sustenta o tipo tem de estar entre as que vieram a favor.
        if (basis.Any(name => pro.All(found => found.Kind != name))) throw Invalid();
        // Nome e forma nunca confirmam: fora de candidato, o tipo só se sustenta em rota e chamadas.
        if (kind != ParityCorrespondenceKinds.Candidate && basis.Any(name => !ParityEvidenceKinds.Contract.Contains(name))) throw Invalid();
        if (kind is ParityCorrespondenceKinds.Candidate or ParityCorrespondenceKinds.Grouped && confidence != "ambiguous") throw Invalid();
        if (kind == ParityCorrespondenceKinds.Conflicting && against.Count == 0) throw Invalid();

        return new ParityCorrespondence(
            id, kind, confidence, basis, Capability(Wire.Section(item, ParityRoles.Legacy)), Capability(Wire.Section(item, ParityRoles.Modern)), pro, against,
            Wire.Count(rivals[ParityRoles.Legacy]), Wire.Count(rivals[ParityRoles.Modern]), Distinct(item["notCompared"], NotComparedReasons));
    }

    internal static ParityEvidence Evidence(JsonObject item)
    {
        Only(item, ["kind", "finding", "confidence", "count", "verbUnknown", "legacy", "modern", "tokens", "calls", "omitted"]);
        return new ParityEvidence(
            Wire.Closed(item.Text("kind"), ParityEvidenceKinds.All), Wire.Closed(item.Text("finding"), Findings), Wire.Closed(item.Text("confidence"), Classes),
            Wire.Count(item["count"]), Wire.Count(item["verbUnknown"]), Optional(item["legacy"], 500), Optional(item["modern"], 500),
            Wire.Strings(item["tokens"]).Take(MaxListed).Select(token => Wire.Clip(token, 80)).ToList(),
            List(item, "calls", MaxListed).Select(Call).ToList(), Wire.Count(item["omitted"]));
    }

    internal static ParityCall Call(JsonObject call) =>
        new(Optional(Exact(call, ["method", "host", "path"])["method"], 16), Optional(call["host"], 200), Wire.Clip(call.Text("path"), 500));

    internal static ParityCapabilityRef Capability(JsonObject capability)
    {
        Only(capability, ["id", "kind", "method", "path", "route"]);
        var id = Wire.Clip(capability.Text("id"), 700);
        var kind = capability.Text("kind");
        if (id.Length == 0 || !KindPattern().IsMatch(kind)) throw Invalid();
        return new ParityCapabilityRef(id, kind, Optional(capability["method"], 16), Optional(capability["path"], 500), Optional(capability["route"], 500));
    }

    private static ParityUnmatched Unmatched(JsonObject item)
    {
        Only(item, ["capability", "candidates", "conflicting", "calls"]);
        return new ParityUnmatched(Capability(Wire.Section(item, "capability")), Wire.Count(item["candidates"]), Wire.Count(item["conflicting"]), Wire.Count(item["calls"]));
    }

    private static ParitySideCapabilities SideCapabilities(JsonObject side)
    {
        Only(side, ["capabilities", "pages", "layouts", "endpoints", "others", "routed", "withCalls", "paired", "unmatched", "calls", "surveySpots", "populationCut"]);
        var calls = Exact(Wire.Section(side, "calls"), ["cut", "core", "unresolved", "withoutVerb"]);
        return new ParitySideCapabilities(
            Wire.Count(side["capabilities"]), Wire.Count(side["pages"]), Wire.Count(side["layouts"]), Wire.Count(side["endpoints"]), Wire.Count(side["others"]),
            Wire.Count(side["routed"]), Wire.Count(side["withCalls"]), Wire.Count(side["paired"]), Wire.Count(side["unmatched"]),
            Wire.Count(calls["cut"]), Wire.Count(calls["core"]), Wire.Count(calls["unresolved"]), Wire.Count(calls["withoutVerb"]), Wire.Count(side["surveySpots"]),
            side["populationCut"] is JsonValue flag && flag.TryGetValue<bool>(out var cut) ? cut : throw Invalid());
    }

    private static ParityMatchCounts Counts(JsonObject counts)
    {
        Only(counts, ["correspondences", "byKind", "byEvidence", "routeOnly"]);
        var kinds = Exact(Wire.Section(counts, "byKind"), ParityCorrespondenceKinds.All);
        var evidence = Exact(Wire.Section(counts, "byEvidence"), ParityEvidenceKinds.All);
        return new ParityMatchCounts(
            Wire.Count(counts["correspondences"]),
            Wire.Count(kinds[ParityCorrespondenceKinds.Matched]), Wire.Count(kinds[ParityCorrespondenceKinds.Conflicting]),
            Wire.Count(kinds[ParityCorrespondenceKinds.Grouped]), Wire.Count(kinds[ParityCorrespondenceKinds.Candidate]),
            Wire.Count(evidence[ParityEvidenceKinds.Route]), Wire.Count(evidence[ParityEvidenceKinds.Calls]),
            Wire.Count(evidence[ParityEvidenceKinds.Shape]), Wire.Count(evidence[ParityEvidenceKinds.Name]),
            Wire.Count(counts["routeOnly"]));
    }

    private static ParityMatchCut Cut(JsonObject cut)
    {
        Only(cut, ["limit", "correspondences", "unmatched", "ceiling", "beyondCeiling"]);
        var unmatched = Exact(Wire.Section(cut, "unmatched"), Wire.Roles);
        return new ParityMatchCut(
            Wire.Count(cut["limit"]), Wire.Count(cut["correspondences"]), Wire.Count(unmatched[ParityRoles.Legacy]), Wire.Count(unmatched[ParityRoles.Modern]),
            Wire.Count(cut["ceiling"]), Wire.Count(cut["beyondCeiling"]));
    }

    internal static List<string> Distinct(JsonNode? node, string[] allowed)
    {
        var items = Wire.Strings(node).Select(item => Wire.Closed(item, allowed)).ToList();
        return items.Distinct(StringComparer.Ordinal).Count() == items.Count ? items : throw Invalid();
    }

    // Lista acima do teto do contrato é resposta fora do contrato, não lista a cortar: cortar esconderia correspondência sem dizer.
    internal static List<JsonObject> List(JsonObject parent, string name, int max)
    {
        var items = parent[name] as JsonArray ?? throw Invalid();
        return items.Count <= max ? [.. items.Select(node => node as JsonObject ?? throw Invalid())] : throw Invalid();
    }

    internal static JsonObject? Nullable(JsonNode? node) => node is null ? null : node as JsonObject ?? throw Invalid();

    internal static string? Optional(JsonNode? node, int max) =>
        node is null ? null : node is JsonValue value && value.TryGetValue<string>(out var text) ? Wire.Clip(text, max) : throw Invalid();

    internal static void Only(JsonObject item, string[] allowed)
    {
        if (item.Any(field => !allowed.Contains(field.Key))) throw Invalid();
    }

    internal static JsonObject Exact(JsonObject item, string[] allowed)
    {
        Only(item, allowed);
        return item;
    }

    internal static EngineException Invalid() => EngineErrors.AiRuntimeInvalidResponse();

    [GeneratedRegex(@"^cor-[0-9a-f]{12}\z")]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"^[a-z][a-z_-]{0,39}\z")]
    private static partial Regex KindPattern();
}
