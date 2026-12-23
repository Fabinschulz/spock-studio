using System.Text.Json.Nodes;

namespace Mariliz.Application.Context;

/// <summary>
/// O pedido do <c>reach</c>: confere as sementes e as opções do lado C# antes de o pedido sair, com as mesmas regras do contrato do motor
/// (<c>contracts.messages._reach</c>), para um erro de quem chama aparecer aqui e não como uma recusa do motor que o cliente lê como "sem resposta".
/// </summary>
internal static class ReachRequest
{
    private const int MaxSeedLength = 500;
    private static readonly string[] Floors = [MapConfidence.Extracted, MapConfidence.Inferred];

    /// <summary>As sementes sem repetição. Caminho vazio, grande demais, com <c>\</c> ou com <c>..</c> é erro de quem chama: tirá-lo calado esconderia um alcance.</summary>
    public static IReadOnlyList<string> Seeds(IEnumerable<string> seeds)
    {
        var wanted = seeds.Distinct(StringComparer.Ordinal).ToList();
        foreach (var seed in wanted)
            if (!IsSeed(seed))
                throw new ArgumentException("A semente do impacto é um caminho relativo do projeto, com '/', sem '..' e de até 500 caracteres.", nameof(seeds));
        return wanted;
    }

    /// <summary>A regra de <see cref="Seeds"/> para quem tem caminhos que não escolheu (os de um diff) e prefere pular o que não serve a recusar o pedido.</summary>
    public static bool IsSeed(string seed) =>
        !string.IsNullOrEmpty(seed) && seed.Length <= MaxSeedLength && !seed.Contains('\\') && !seed.Split('/').Contains("..");

    /// <summary>O objeto <c>graph.reach</c>, sempre com todos os campos: o padrão fica à vista no pedido e não no motor.</summary>
    public static JsonObject Options(ReachQuery query)
    {
        var kinds = query.Kinds is { Count: > 0 } asked ? asked.Distinct(StringComparer.Ordinal).ToList() : [.. MapKinds.All];
        if (kinds.Any(kind => !MapKinds.All.Contains(kind)))
            throw new ArgumentException($"'Kinds' aceita só {string.Join(", ", MapKinds.All)}.", nameof(query));
        if (query.MinConfidence.Length > 0 && !Floors.Contains(query.MinConfidence))
            throw new ArgumentException($"'MinConfidence' aceita só vazio, {string.Join(" ou ", Floors)}.", nameof(query));
        if (!RelationDirections.All.Contains(query.Direction))
            throw new ArgumentException($"'Direction' aceita só {string.Join(", ", RelationDirections.All)}.", nameof(query));
        var options = new JsonObject
        {
            ["depth"] = Math.Clamp(query.Depth, 1, ReachQuery.MaxDepth),
            ["kinds"] = new JsonArray([.. kinds.Select(kind => (JsonNode)JsonValue.Create(kind)!)]),
            ["minConfidence"] = query.MinConfidence,
            ["maxPerDepth"] = Math.Clamp(query.MaxPerDepth, 1, ReachQuery.PerDepthCeiling),
            ["maxTotal"] = Math.Clamp(query.MaxTotal, 1, ReachQuery.TotalCeiling)
        };
        // O padrão fica fora do pedido: o motor sem esta opção responde igual a antes.
        if (query.Direction != RelationDirections.In) options["direction"] = query.Direction;
        return options;
    }
}

/// <summary>
/// A resposta do <c>reach</c> em <see cref="ReachResult"/>. Tolerante ao que o motor acrescentar (campo desconhecido é ignorado) e estrita no que o
/// contrato exige: faltando ou fora do tipo um campo obrigatório, ou uma força fora de <see cref="ImpactStrength"/>, a resposta toda é recusada
/// (nulo), porque um item descartado calado esconderia um arquivo afetado. Resposta sem ponto cego também é recusada: o contrato diz que ele vem
/// em todas.
/// </summary>
internal static class ReachResponse
{
    private sealed class Malformed : Exception;

    public static ReachResult? Read(JsonObject graph)
    {
        try
        {
            return Parse(graph);
        }
        catch (Malformed)
        {
            return null;
        }
    }

    private static ReachResult Parse(JsonObject graph)
    {
        var blindSpots = Items(graph, "blindSpots", spot => new ReachBlindSpot(Text(spot, "kind"), Text(spot, "detail"), JsonRead.NonBlank(spot["where"])));
        var limitations = Strings(graph, "limitations");
        if (blindSpots.Count == 0 || limitations.Count == 0) throw new Malformed();
        var cut = Obj(graph, "cut");
        var stale = Obj(graph, "stale");
        var outward = graph.ContainsKey("dependencies");
        return new ReachResult(
            graph.ContainsKey("graphRevision") ? graph["graphRevision"] is null ? null : Int(graph, "graphRevision") : throw new Malformed(),
            DateTimeOffset.TryParse(Text(graph, "generatedAt"), out var at) ? at : throw new Malformed(),
            Int(graph, "depth", 1),
            Items(graph, "seeds", seed => new ReachSeed(Text(seed, "file"), Text(seed, "state"))),
            Items(graph, "affected", Affected),
            Cut(cut),
            blindSpots,
            new ReachStale(Flag(stale, "checked"), Strings(stale, "files")),
            limitations,
            outward ? Items(graph, "dependencies", Affected) : null,
            outward ? Cut(Obj(graph, "dependenciesCut")) : null);
    }

    private static ReachCut Cut(JsonObject cut) =>
        new(Items(cut, "byDepth", step => new ReachDepthCut(Int(step, "depth", 1), Int(step, "omitted"))), Int(cut, "byTotal"), Int(cut, "omitted"));

    private static ReachAffected Affected(JsonObject item)
    {
        var strength = Text(item, "strength");
        var kind = Text(item, "kind");
        if (!ImpactStrength.All.Contains(strength) || !MapKinds.All.Contains(kind)) throw new Malformed();
        List<string> candidates = item["candidates"] is null ? [] : [.. Strings(item, "candidates").Take(MapConfidence.MaxCandidates)];
        return new ReachAffected(
            Text(item, "file"), Int(item, "distance", 1), strength, Text(item, "pathConfidence"), kind, Strings(item, "path"),
            Items(item, "evidence", line => new ReachEvidence(Text(line, "file"), Int(line, "startLine", 1), Int(line, "endLine", 1))),
            candidates, item["candidatesTotal"] is null ? candidates.Count : Int(item, "candidatesTotal"));
    }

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
