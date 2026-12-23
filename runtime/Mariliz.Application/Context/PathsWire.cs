using System.Text.Json.Nodes;

namespace Mariliz.Application.Context;

/// <summary>O pedido do <c>between</c>, conferido do lado C# com as regras do contrato do motor (<c>contracts.messages._between</c>).</summary>
internal static class PathsRequest
{
    private static readonly string[] Floors = [MapConfidence.Extracted, MapConfidence.Inferred];

    public static JsonObject Options(PathsQuery query)
    {
        var kinds = query.Kinds is { Count: > 0 } asked ? asked.Distinct(StringComparer.Ordinal).ToList() : [.. MapKinds.All];
        if (kinds.Any(kind => !MapKinds.All.Contains(kind)))
            throw new ArgumentException($"'Kinds' aceita só {string.Join(", ", MapKinds.All)}.", nameof(query));
        if (query.MinConfidence.Length > 0 && !Floors.Contains(query.MinConfidence))
            throw new ArgumentException($"'MinConfidence' aceita só vazio, {string.Join(" ou ", Floors)}.", nameof(query));
        if (!RelationDirections.All.Contains(query.Direction))
            throw new ArgumentException($"'Direction' aceita só {string.Join(", ", RelationDirections.All)}.", nameof(query));
        return new JsonObject
        {
            ["direction"] = query.Direction,
            ["maxDepth"] = Math.Clamp(query.MaxDepth, 1, PathsQuery.DepthCeiling),
            ["slack"] = Math.Clamp(query.Slack, 0, PathsQuery.SlackCeiling),
            ["maxPaths"] = Math.Clamp(query.MaxPaths, 1, PathsQuery.PathsCeiling),
            ["kinds"] = new JsonArray([.. kinds.Select(kind => (JsonNode)JsonValue.Create(kind)!)]),
            ["minConfidence"] = query.MinConfidence
        };
    }
}

/// <summary>
/// As respostas do <c>between</c> e do <c>cycles</c>. Como as outras do mapa: tolerante ao que o motor acrescentar e estrita no que o contrato exige, para um
/// caminho ou um grupo descartado calado não virar "não há ligação".
/// </summary>
internal static class PathsResponse
{
    private sealed class Malformed : Exception;

    public static PathsResult? Read(JsonObject graph) => Guard(() => Paths(graph));

    public static CyclesResult? ReadCycles(JsonObject graph) => Guard(() => Cycles(graph));

    private static T? Guard<T>(Func<T> parse) where T : class
    {
        try
        {
            return parse();
        }
        catch (Malformed)
        {
            return null;
        }
    }

    private static PathsResult Paths(JsonObject graph)
    {
        var (spots, limitations) = Declared(graph);
        var cut = Obj(graph, "cut");
        var stale = Obj(graph, "stale");
        var direction = Text(graph, "direction");
        return new PathsResult(
            Revision(graph), At(graph), Seed(Obj(graph, "source")), Seed(Obj(graph, "target")),
            RelationDirections.All.Contains(direction) ? direction : throw new Malformed(), Int(graph, "maxDepth", 1),
            graph.ContainsKey("shortest") ? graph["shortest"] is null ? null : Int(graph, "shortest", 1) : throw new Malformed(),
            Items(graph, "paths", Path),
            new PathsCut(Int(cut, "paths"), Flag(cut, "stopped"), Int(cut, "walk")),
            spots, new ReachStale(Flag(stale, "checked"), Strings(stale, "files")), limitations);
    }

    private static CyclesResult Cycles(JsonObject graph)
    {
        var (spots, limitations) = Declared(graph);
        var cycles = Obj(graph, "cycles");
        return new CyclesResult(
            Revision(graph), At(graph), Int(cycles, "total"), Int(cycles, "omitted"),
            Items(cycles, "components", item => new CycleGroup(Int(item, "size", 1), Strings(item, "nodes"), Int(item, "nodesOmitted"), Strings(item, "example"))),
            spots, limitations);
    }

    private static (List<ReachBlindSpot> Spots, List<string> Limitations) Declared(JsonObject graph)
    {
        var spots = Items(graph, "blindSpots", spot => new ReachBlindSpot(Text(spot, "kind"), Text(spot, "detail"), JsonRead.NonBlank(spot["where"])));
        var limitations = Strings(graph, "limitations");
        return spots.Count > 0 && limitations.Count > 0 ? (spots, limitations) : throw new Malformed();
    }

    private static int? Revision(JsonObject graph) =>
        graph.ContainsKey("graphRevision") ? graph["graphRevision"] is null ? null : Int(graph, "graphRevision") : throw new Malformed();

    private static DateTimeOffset At(JsonObject graph) =>
        DateTimeOffset.TryParse(Text(graph, "generatedAt"), out var at) ? at : throw new Malformed();

    private static ReachSeed Seed(JsonObject item) => new(Text(item, "file"), Text(item, "state"));

    private static PathFound Path(JsonObject item)
    {
        var strength = Text(item, "strength");
        var direction = Text(item, "direction");
        if (!ImpactStrength.All.Contains(strength) || direction is not (RelationDirections.In or RelationDirections.Out)) throw new Malformed();
        var files = Strings(item, "files");
        var links = Items(item, "links", Link);
        var length = Int(item, "length", 1);
        return files.Count == length + 1 && links.Count == length
            ? new PathFound(direction, length, strength, Text(item, "pathConfidence"), files, links)
            : throw new Malformed();
    }

    private static PathLink Link(JsonObject item)
    {
        var kind = Text(item, "kind");
        if (!MapKinds.All.Contains(kind)) throw new Malformed();
        List<string> candidates = item["candidates"] is null ? [] : [.. Strings(item, "candidates").Take(MapConfidence.MaxCandidates)];
        var evidence = item.ContainsKey("evidence") ? item["evidence"] : throw new Malformed();
        return new PathLink(
            Text(item, "source"), Text(item, "target"), kind, Text(item, "confidence"),
            evidence is null ? null : Line(evidence as JsonObject ?? throw new Malformed()),
            candidates, item["candidatesTotal"] is null ? candidates.Count : Int(item, "candidatesTotal"));
    }

    private static ReachEvidence Line(JsonObject item) => new(Text(item, "file"), Int(item, "startLine", 1), Int(item, "endLine", 1));

    private static JsonObject Obj(JsonObject node, string name) => node[name] as JsonObject ?? throw new Malformed();

    private static string Text(JsonObject node, string name) => JsonRead.NonBlank(node[name]) ?? throw new Malformed();

    private static int Int(JsonObject node, string name, int min = 0) => JsonRead.Int(node, name) is { } number && number >= min ? number : throw new Malformed();

    private static bool Flag(JsonObject node, string name) =>
        node[name] is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : throw new Malformed();

    private static List<T> Items<T>(JsonObject node, string name, Func<JsonObject, T> read) =>
        node[name] is JsonArray items ? [.. items.Select(item => read(item as JsonObject ?? throw new Malformed()))] : throw new Malformed();

    private static List<string> Strings(JsonObject node, string name) =>
        node[name] is JsonArray items ? [.. items.Select(item => JsonRead.NonBlank(item) ?? throw new Malformed())] : throw new Malformed();
}
