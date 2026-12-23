using System.Text.Json.Nodes;

namespace Mariliz.Application.Context;

public sealed record LanguageFiles(string Language, int Files, bool Mapped);

/// <param name="Relations">As relações estruturais entre arquivos do próprio módulo, por classe de confiança. As que saem dele estão nas ligações de <c>boundaries</c>.</param>
public sealed record ModuleComposition(
    string Id, string? Manifest, int Files, int TestFiles, IReadOnlyList<LanguageFiles> Languages, IReadOnlyDictionary<string, int> Relations, int EdgesCut);

public sealed record CompositionCut(int Modules, int FilesNotLoaded);

/// <summary>Do que cada módulo é feito, como o motor responde ao <c>composition</c>. <see cref="Relations"/> soma todas as relações estruturais fora de teste.</summary>
public sealed record CompositionMap(
    int? GraphRevision, IReadOnlyList<ModuleComposition> Modules, IReadOnlyDictionary<string, int> Relations, CompositionCut Cut,
    IReadOnlyList<ReachBlindSpot> BlindSpots, IReadOnlyList<string> Limitations);

public sealed record GraphRevisionInfo(int Revision, string Head, string ExtractorsHash, string CreatedAt, int Nodes, int Edges);

public sealed record ExtractionLayer(string Name, int Version, IReadOnlyList<string> Languages, int Documents, int Outdated);

/// <param name="Revision">A revisão do último evento da relação dentro do intervalo.</param>
/// <param name="TargetKey">A chave que o extrator procura; não é necessariamente um arquivo.</param>
public sealed record EdgeChange(int Revision, string Kind, string Source, string TargetKey);

public sealed record KindChanges(string Kind, int Added, int Removed);

/// <param name="Complete">Falso quando o intervalo começa antes da janela de detalhe: as listas não têm como estar inteiras.</param>
public sealed record EdgeChanges(
    int From, int To, bool Complete, IReadOnlyList<EdgeChange> Added, IReadOnlyList<EdgeChange> Removed, int AddedCount, int RemovedCount, bool Truncated,
    IReadOnlyList<KindChanges> ByKind);

public sealed record MonthChanges(string Month, string Kind, int Added, int Removed);

/// <summary>Em que estado está o índice, como o motor responde ao <c>revision</c>.</summary>
/// <param name="Current">Nula quando o índice ainda não registrou nenhuma revisão do grafo.</param>
/// <param name="Changes">Nula sem <c>since</c>, ou quando a revisão pedida não existe (há o ponto cego).</param>
public sealed record RevisionState(
    DateTimeOffset GeneratedAt, GraphRevisionInfo? Current, string? IndexedAt, int Documents, int Outdated, IReadOnlyList<ExtractionLayer> Layers,
    EdgeChanges? Changes, IReadOnlyList<MonthChanges> Monthly, IReadOnlyList<ReachBlindSpot> BlindSpots, IReadOnlyList<string> Limitations);

/// <summary>Os limites do <c>revision</c>, os mesmos do contrato do motor (<c>contracts.messages.REVISION_*</c>).</summary>
public static class RevisionLimits
{
    public const int DefaultLimit = 200;
    public const int MaxLimit = 1000;
    public const int MaxSince = 1_000_000_000;
}

/// <summary>
/// As respostas de <c>composition</c> e <c>revision</c>. Como <see cref="BoundaryResponse"/>: campo do contrato faltando ou fora do tipo recusa a resposta
/// toda (nulo), porque uma linha descartada calada esconderia parte do projeto.
/// </summary>
internal static class BrainStateResponse
{
    private sealed class Malformed : Exception;

    public static CompositionMap? ReadComposition(JsonObject graph) => Read(graph, Composition);

    public static RevisionState? ReadRevision(JsonObject graph) => Read(graph, Revision);

    private static T? Read<T>(JsonObject graph, Func<JsonObject, T> parse) where T : class
    {
        try
        {
            return parse(graph);
        }
        catch (Malformed)
        {
            return null;
        }
    }

    private static CompositionMap Composition(JsonObject graph)
    {
        var cut = Obj(graph, "cut");
        return new CompositionMap(
            NullableInt(graph, "graphRevision"),
            Items(graph, "modules", module => new ModuleComposition(
                Text(module, "id"), JsonRead.NonBlank(module["manifest"]), Int(module, "files"), Int(module, "testFiles"),
                Items(module, "languages", item => new LanguageFiles(Text(item, "language"), Int(item, "files"), Bool(item, "mapped"))),
                Counts(module, "relations"), Int(module, "edgesCut"))),
            Counts(graph, "relations"),
            new CompositionCut(Int(cut, "modules"), Int(cut, "filesNotLoaded")),
            Spots(graph),
            Limitations(graph));
    }

    private static RevisionState Revision(JsonObject graph)
    {
        if (!DateTimeOffset.TryParse(Text(graph, "generatedAt"), out var generatedAt)) throw new Malformed();
        var current = Optional(graph, "current") is { } revision
            ? new GraphRevisionInfo(Int(revision, "revision"), String(revision, "head"), Text(revision, "extractorsHash"), Text(revision, "createdAt"), Int(revision, "nodes"), Int(revision, "edges"))
            : null;
        return new RevisionState(
            generatedAt,
            current,
            JsonRead.NonBlank(graph["indexedAt"]),
            Int(graph, "documents"),
            Int(graph, "outdated"),
            Items(graph, "layers", layer => new ExtractionLayer(Text(layer, "name"), Int(layer, "version"), Strings(layer, "languages"), Int(layer, "documents"), Int(layer, "outdated"))),
            Optional(graph, "changes") is { } changes ? Changes(changes) : null,
            Items(graph, "monthly", month => new MonthChanges(Text(month, "month"), Text(month, "kind"), Int(month, "added"), Int(month, "removed"))),
            Spots(graph),
            Limitations(graph));
    }

    private static EdgeChanges Changes(JsonObject changes)
    {
        static EdgeChange Change(JsonObject item) => new(Int(item, "revision"), Text(item, "kind"), Text(item, "source"), Text(item, "targetKey"));
        return new EdgeChanges(
            Int(changes, "from"), Int(changes, "to"), Bool(changes, "complete"), Items(changes, "added", Change), Items(changes, "removed", Change),
            Int(changes, "addedCount"), Int(changes, "removedCount"), Bool(changes, "truncated"),
            [.. Obj(changes, "byKind").Select(pair => pair.Value is JsonObject count ? new KindChanges(pair.Key, Int(count, "added"), Int(count, "removed")) : throw new Malformed())]);
    }

    private static List<ReachBlindSpot> Spots(JsonObject graph) =>
        Items(graph, "blindSpots", spot => new ReachBlindSpot(Text(spot, "kind"), Text(spot, "detail"), JsonRead.NonBlank(spot["where"])));

    private static List<string> Limitations(JsonObject graph) =>
        Strings(graph, "limitations") is { Count: > 0 } found ? found : throw new Malformed();

    private static JsonObject Obj(JsonObject node, string name) => node[name] as JsonObject ?? throw new Malformed();

    /// <summary>O campo que o contrato permite nulo: ausente ou de outro tipo continua sendo erro.</summary>
    private static JsonObject? Optional(JsonObject node, string name) =>
        node.ContainsKey(name) ? node[name] is null ? null : Obj(node, name) : throw new Malformed();

    private static int? NullableInt(JsonObject node, string name) =>
        node.ContainsKey(name) ? node[name] is null ? null : Int(node, name) : throw new Malformed();

    private static string Text(JsonObject node, string name) => JsonRead.NonBlank(node[name]) ?? throw new Malformed();

    private static string String(JsonObject node, string name) => node[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : throw new Malformed();

    private static int Int(JsonObject node, string name) => JsonRead.Int(node, name) is { } number && number >= 0 ? number : throw new Malformed();

    private static bool Bool(JsonObject node, string name) => node[name] is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : throw new Malformed();

    private static Dictionary<string, int> Counts(JsonObject node, string name) =>
        Obj(node, name).ToDictionary(pair => pair.Key, pair => JsonRead.Int(pair.Value) is { } count and >= 0 ? count : throw new Malformed(), StringComparer.Ordinal);

    private static List<T> Items<T>(JsonObject node, string name, Func<JsonObject, T> read) =>
        node[name] is JsonArray items ? [.. items.Select(item => read(item as JsonObject ?? throw new Malformed()))] : throw new Malformed();

    private static List<string> Strings(JsonObject node, string name) =>
        node[name] is JsonArray items ? [.. items.Select(item => JsonRead.NonBlank(item) ?? throw new Malformed())] : throw new Malformed();
}
