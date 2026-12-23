using System.Text.Json.Nodes;

namespace Mariliz.Application.Context;

/// <summary>Os tipos de ponto de entrada que o motor lê hoje. Um tipo novo chega em texto, sem quebrar o cliente.</summary>
public static class EntryPointKinds
{
    public const string Page = "page";
    public const string Redirect = "redirect";
    public const string Layout = "layout";
    public const string Endpoint = "endpoint";
}

/// <param name="Id">O id do nó <c>entry_point</c> no grafo.</param>
/// <param name="Kind">Um de <see cref="EntryPointKinds"/> (ou um tipo novo do motor, em texto).</param>
/// <param name="Method">O verbo HTTP de um endpoint; nulo numa tela.</param>
/// <param name="Path">O caminho inteiro; nulo quando <paramref name="Resolved"/> é falso.</param>
/// <param name="Resolved">Falso quando só executando se sabe o caminho: aí vale <paramref name="Expression"/>, o texto como foi escrito.</param>
/// <param name="Component">O componente da tela ou o handler do endpoint, quando o código o nomeia.</param>
/// <param name="Module">O arquivo do projeto de onde o componente vem, ou o especificador escrito quando nenhum arquivo o resolve.</param>
/// <param name="Target">O destino de um redirecionamento.</param>
/// <param name="Partial">O leitor não achou um prefixo: o caminho mostrado pode estar incompleto.</param>
/// <param name="Confidence">A classe da relação <c>exposes</c> no índice (<see cref="MapConfidence"/>).</param>
/// <param name="Evidence">Onde a declaração está: arquivo e linhas, nunca o trecho.</param>
public sealed record EntryPoint(
    string Id, string Kind, string Framework, string? Method, string? Path, bool Resolved, string? Expression, string File, int Line,
    string? Component, string? Module, string? Target, bool Partial, string Confidence, IReadOnlyList<ReachEvidence> Evidence);

/// <summary>As contagens da lista inteira, antes do corte.</summary>
public sealed record EntryPointCounts(
    int Total, int Unresolved, int Partial, int Files, IReadOnlyDictionary<string, int> ByKind, IReadOnlyDictionary<string, int> ByFramework);

/// <param name="Omitted">Quantos pontos de entrada o teto deixou de mostrar. Zero é "nada cortado".</param>
public sealed record EntryPointCut(int Omitted, int Limit);

/// <summary>
/// Os pontos de entrada do projeto, como o motor responde ao <c>entryPoints</c> (schema <c>ai.knowledge.entrypoints.v1</c>). Lista vazia não é "projeto sem
/// ponto de entrada": <see cref="BlindSpots"/> diz o que nenhum leitor de hoje lê e nunca vem vazio.
/// </summary>
/// <param name="Readers">Os frameworks que algum leitor lê hoje.</param>
public sealed record EntryPointMap(
    int? GraphRevision, IReadOnlyList<EntryPoint> Items, EntryPointCounts Counts, IReadOnlyList<string> Readers, EntryPointCut Cut,
    IReadOnlyList<ReachBlindSpot> BlindSpots, ReachStale Stale, IReadOnlyList<string> Limitations);

/// <summary>Os limites do <c>entryPoints</c>, os mesmos do contrato do motor (<c>contracts.messages.ENTRY_POINTS_*</c>).</summary>
public static class EntryPointLimits
{
    public const int DefaultLimit = 500;
    public const int MaxLimit = 2000;
}

/// <summary>
/// A resposta de <c>entryPoints</c>. Como <see cref="BrainStateResponse"/>: campo do contrato faltando ou fora do tipo recusa a resposta toda (nulo),
/// porque um ponto de entrada descartado calado faria a lista parecer inteira.
/// </summary>
internal static class EntryPointResponse
{
    public const string Schema = "ai.knowledge.entrypoints.v1";

    private sealed class Malformed : Exception;

    public static EntryPointMap? Read(JsonObject answer)
    {
        try
        {
            return Map(answer);
        }
        catch (Malformed)
        {
            return null;
        }
    }

    /// <summary>Um ponto de entrada repetido dentro de outra resposta do motor (a capacidade leva o dela inteiro). Nulo quando sai do contrato.</summary>
    public static EntryPoint? ReadItem(JsonObject item)
    {
        try
        {
            return Item(item);
        }
        catch (Malformed)
        {
            return null;
        }
    }

    private static EntryPointMap Map(JsonObject answer)
    {
        if (Text(answer, "schema") != Schema) throw new Malformed();
        var counts = Obj(answer, "counts");
        var cut = Obj(answer, "cut");
        var stale = Obj(answer, "stale");
        var spots = Items(answer, "blindSpots", spot => new ReachBlindSpot(Text(spot, "kind"), Text(spot, "detail"), Nullable(spot, "where")));
        // O contrato nunca manda a lista de pontos cegos vazia: sem ela a resposta pareceria uma garantia.
        if (spots.Count == 0) throw new Malformed();
        return new EntryPointMap(
            NullableInt(answer, "graphRevision"),
            Items(answer, "entryPoints", Item),
            new EntryPointCounts(Int(counts, "total"), Int(counts, "unresolved"), Int(counts, "partial"), Int(counts, "files"), Counts(counts, "byKind"), Counts(counts, "byFramework")),
            Strings(answer, "readers"),
            new EntryPointCut(Int(cut, "omitted"), Int(cut, "limit")),
            spots,
            new ReachStale(Bool(stale, "checked"), Strings(stale, "files")),
            Strings(answer, "limitations"));
    }

    private static EntryPoint Item(JsonObject item)
    {
        var resolved = Bool(item, "resolved");
        var path = Nullable(item, "path");
        // Resolvido sem caminho, ou caminho num item não resolvido, é uma resposta que se contradiz.
        if (resolved != (path is not null)) throw new Malformed();
        var line = Int(item, "line");
        if (line < 1) throw new Malformed();
        return new EntryPoint(
            Text(item, "id"), Text(item, "kind"), Text(item, "framework"), Nullable(item, "method"), path, resolved, Nullable(item, "expression"),
            Text(item, "file"), line, Nullable(item, "component"), Nullable(item, "module"), Nullable(item, "target"), Bool(item, "partial"),
            Text(item, "confidence"),
            Items(item, "evidence", found => new ReachEvidence(Text(found, "file"), Int(found, "startLine"), Int(found, "endLine"))));
    }

    private static JsonObject Obj(JsonObject node, string name) => node[name] as JsonObject ?? throw new Malformed();

    private static string Text(JsonObject node, string name) => JsonRead.NonBlank(node[name]) ?? throw new Malformed();

    /// <summary>O texto que o contrato permite nulo: ausente ou de outro tipo continua sendo erro.</summary>
    private static string? Nullable(JsonObject node, string name) =>
        node.ContainsKey(name) ? node[name] is null ? null : Text(node, name) : throw new Malformed();

    private static int? NullableInt(JsonObject node, string name) =>
        node.ContainsKey(name) ? node[name] is null ? null : Int(node, name) : throw new Malformed();

    private static int Int(JsonObject node, string name) => JsonRead.Int(node, name) is { } number && number >= 0 ? number : throw new Malformed();

    private static bool Bool(JsonObject node, string name) => node[name] is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : throw new Malformed();

    private static Dictionary<string, int> Counts(JsonObject node, string name) =>
        Obj(node, name).ToDictionary(pair => pair.Key, pair => JsonRead.Int(pair.Value) is { } count and >= 0 ? count : throw new Malformed(), StringComparer.Ordinal);

    private static List<T> Items<T>(JsonObject node, string name, Func<JsonObject, T> read) =>
        node[name] is JsonArray items ? [.. items.Select(item => read(item as JsonObject ?? throw new Malformed()))] : throw new Malformed();

    private static List<string> Strings(JsonObject node, string name) =>
        node[name] is JsonArray items ? [.. items.Select(item => JsonRead.NonBlank(item) ?? throw new Malformed())] : throw new Malformed();
}
