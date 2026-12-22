using System.Text.Json.Nodes;

namespace Mariliz.Application.Context;

/// <summary>O pedido do <c>attention</c>, conferido do lado C# com as regras do contrato do motor (<c>contracts.messages._attention</c>).</summary>
internal static class AttentionRequest
{
    /// <summary>Sinal fora do vocabulário, módulo grande demais ou módulo junto de arquivos é erro de quem chama: o motor recusaria e o cliente leria "sem resposta".</summary>
    public static JsonObject Options(AttentionQuery query, bool hasPaths)
    {
        if (query.Signal.Length > 0 && !AttentionSignals.All.Contains(query.Signal))
            throw new ArgumentException($"'Signal' aceita só vazio ou {string.Join(", ", AttentionSignals.All)}.", nameof(query));
        if (query.Module.Length > AttentionQuery.MaxModule)
            throw new ArgumentException($"'Module' tem até {AttentionQuery.MaxModule} caracteres.", nameof(query));
        if (query.Module.Length > 0 && hasPaths)
            throw new ArgumentException("'Module' e uma lista de arquivos não se combinam: escolha um escopo.", nameof(query));
        var options = new JsonObject { ["top"] = Math.Clamp(query.Top, 1, AttentionQuery.TopCeiling) };
        if (query.Module.Length > 0) options["module"] = query.Module;
        if (query.Signal.Length > 0) options["signal"] = query.Signal;
        return options;
    }
}

/// <summary>
/// A resposta do <c>attention</c> em <see cref="AttentionMap"/>. Tolerante ao que o motor acrescentar e estrita no que o contrato exige: campo
/// obrigatório faltando ou fora do tipo, faixa ou sinal fora do vocabulário, ou resposta sem ponto cego ou sem limites, recusa a resposta toda (nulo),
/// porque um arquivo descartado calado esconderia o que pede atenção e uma resposta sem ponto cego pareceria uma garantia que o mapa não dá.
/// </summary>
internal static class AttentionResponse
{
    private sealed class Malformed : Exception;

    public static AttentionMap? Read(JsonObject graph)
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

    private static AttentionMap Parse(JsonObject graph)
    {
        var blindSpots = Items(graph, "blindSpots", spot => new ReachBlindSpot(Text(spot, "kind"), Text(spot, "detail"), JsonRead.NonBlank(spot["where"])));
        var limitations = Strings(graph, "limitations");
        if (blindSpots.Count == 0 || limitations.Count == 0) throw new Malformed();
        var cut = Obj(graph, "cut");
        var hubs = Obj(graph, "hubs");
        var cycles = Obj(graph, "cycles");
        var rules = Obj(graph, "rules");
        var informative = Obj(rules, "informative");
        return new AttentionMap(
            graph.ContainsKey("graphRevision") ? graph["graphRevision"] is null ? null : Int(graph, "graphRevision") : throw new Malformed(),
            DateTimeOffset.TryParse(Text(graph, "generatedAt"), out var at) ? at : throw new Malformed(),
            Scope(Obj(graph, "scope")),
            graph["signal"] is null ? null : Known(Text(graph, "signal"), AttentionSignals.All),
            Items(graph, "attention", Entry),
            new AttentionCut(Int(cut, "total"), Int(cut, "omitted"), Int(cut, "filesNotLoaded")),
            new AttentionHubs(Int(hubs, "threshold"), Int(hubs, "total"), Int(hubs, "omitted"), Items(hubs, "listed", hub => new AttentionHub(Text(hub, "file"), Int(hub, "dependents")))),
            new AttentionCycles(Components(Obj(cycles, "files")), Components(Obj(cycles, "modules"))),
            graph["measured"] is null ? null : Measured(Obj(graph, "measured")),
            new AttentionRules(
                Items(rules, "bands", band => new AttentionBandRule(Known(Text(band, "band"), AttentionBands.All), Text(band, "rule"))),
                Items(rules, "signals", signal => new AttentionSignalRule(Known(Text(signal, "name"), AttentionSignals.All), Text(signal, "rule"))),
                Strings(informative, "signals"), Text(informative, "rule")),
            blindSpots, limitations);
    }

    private static AttentionScope Scope(JsonObject scope)
    {
        var kind = Text(scope, "kind");
        return kind is "project" or "module" or "files" ? new AttentionScope(kind, JsonRead.NonBlank(scope["module"]), Strings(scope, "files")) : throw new Malformed();
    }

    private static AttentionEntry Entry(JsonObject item) =>
        new(Text(item, "file"), Text(item, "module"), Known(Text(item, "band"), AttentionBands.All),
            Items(item, "signals", signal => new AttentionSignal(Known(Text(signal, "name"), AttentionSignals.All), Text(signal, "value"), Text(signal, "rule"))),
            Text(item, "ruleText"));

    private static BoundaryCycles Components(JsonObject node) =>
        new(Int(node, "total"), Int(node, "omitted"), Items(node, "components", component => new BoundaryCycle(
            Int(component, "size", 1), Strings(component, "nodes"), Int(component, "nodesOmitted"), Strings(component, "example"))));

    private static AttentionMeasured Measured(JsonObject node)
    {
        var rank = Obj(node, "pagerank");
        var history = node["history"] is null ? null : Obj(node, "history");
        return new AttentionMeasured(
            Int(node, "files"), Int(node, "relations"), Int(rank, "iterations"), JsonRead.Flag(rank, "converged"), Int(Obj(node, "betweenness"), "pivots"),
            history is null ? null : new AttentionHistory(Text(history, "since"), Text(history, "until"), Int(history, "commits"), Int(history, "windowDays")));
    }

    private static string Known(string value, IReadOnlyList<string> vocabulary) => vocabulary.Contains(value) ? value : throw new Malformed();

    private static JsonObject Obj(JsonObject node, string name) => node[name] as JsonObject ?? throw new Malformed();

    private static string Text(JsonObject node, string name) => JsonRead.NonBlank(node[name]) ?? throw new Malformed();

    private static int Int(JsonObject node, string name, int min = 0) => JsonRead.Int(node, name) is { } number && number >= min ? number : throw new Malformed();

    private static List<T> Items<T>(JsonObject node, string name, Func<JsonObject, T> read) =>
        node[name] is JsonArray items ? [.. items.Select(item => read(item as JsonObject ?? throw new Malformed()))] : throw new Malformed();

    private static List<string> Strings(JsonObject node, string name) =>
        node[name] is JsonArray items ? [.. items.Select(item => JsonRead.NonBlank(item) ?? throw new Malformed())] : throw new Malformed();
}



