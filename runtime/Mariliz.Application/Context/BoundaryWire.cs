using System.Text.Json.Nodes;

namespace Mariliz.Application.Context;

/// <summary>Os modos da resposta de <c>boundaries</c>: as unidades são os módulos do índice ou as pastas de primeiro nível abaixo de <see cref="BoundaryQuery.Under"/>.</summary>
public static class BoundaryModes
{
    public const string Modules = "modules";
    public const string Folders = "folders";
}

/// <param name="Under">Vazio: as unidades são os módulos. Com uma pasta do projeto (sem barra no fim): as pastas de primeiro nível abaixo dela (as features).</param>
/// <param name="Also">Pastas que viram uma unidade cada (<c>shared</c>); só valem com <paramref name="Under"/>.</param>
public sealed record BoundaryQuery(string Under = "", IReadOnlyList<string>? Also = null, int MaxPerLink = BoundaryQuery.DefaultPerLink, int MaxLinks = BoundaryQuery.DefaultLinks)
{
    // Os mesmos limites do contrato do motor (contracts.messages.BOUNDARIES_*).
    public const int DefaultPerLink = 10;
    public const int PerLinkCeiling = 100;
    public const int DefaultLinks = 500;
    public const int LinksCeiling = 2000;
    public const int MaxFolders = 8;
    public const int MaxFolderLength = 500;
}

/// <param name="Manifest">O manifesto que dá o nome ao módulo (<c>src/Loja/Loja.csproj</c>); nulo no módulo de regra de pasta e em unidade de pasta.</param>
public sealed record BoundaryUnit(string Id, int Files, int TestFiles, string? Manifest);

public sealed record BoundaryEvidence(int StartLine, int EndLine);

/// <param name="Evidence">Onde, no arquivo de origem, o extrator viu a relação; nulo quando a aresta não tem trecho.</param>
/// <param name="Candidates">Só em <see cref="MapConfidence.Ambiguous"/>: os arquivos que a chave alcança; <paramref name="CandidatesTotal"/> é quantos são de verdade.</param>
public sealed record BoundaryEdge(
    string Source, string Target, string Kind, string Confidence, BoundaryEvidence? Evidence, IReadOnlyList<string> Candidates, int CandidatesTotal);

/// <param name="Total">Quantas relações entre arquivos ligam as duas unidades; <paramref name="ByConfidence"/> as conta por classe e <paramref name="Edges"/> traz as mais firmes (até o pedido), com <paramref name="Omitted"/> de fora.</param>
public sealed record BoundaryLink(
    string Source, string Target, int Total, IReadOnlyDictionary<string, int> ByConfidence, IReadOnlyList<BoundaryEdge> Edges, int Omitted);

public sealed record BoundaryCycle(int Size, IReadOnlyList<string> Nodes, int NodesOmitted, IReadOnlyList<string> Example);

public sealed record BoundaryCycles(int Total, int Omitted, IReadOnlyList<BoundaryCycle> Components);

public sealed record BoundaryCut(int Units, int Links, int FilesNotLoaded);

/// <summary>O grafo de unidades do índice. Nenhum campo é probabilidade: a confiança é a classe do índice e os números são contagens.</summary>
public sealed record BoundaryMap(
    int? GraphRevision, string Mode, IReadOnlyList<BoundaryUnit> Units, IReadOnlyList<BoundaryLink> Links, BoundaryCycles Cycles, BoundaryCut Cut,
    IReadOnlyList<ReachBlindSpot> BlindSpots, IReadOnlyList<string> Limitations);

/// <summary>O pedido do <c>boundaries</c>, conferido do lado C# com as regras do contrato do motor (<c>contracts.messages._boundaries</c>).</summary>
internal static class BoundaryRequest
{
    public static JsonObject Options(BoundaryQuery query)
    {
        var also = (query.Also ?? []).Distinct(StringComparer.Ordinal).ToList();
        if (query.Under.Length == 0 && also.Count > 0)
            throw new ArgumentException("'Also' só vale junto de 'Under'.", nameof(query));
        if (also.Count > BoundaryQuery.MaxFolders)
            throw new ArgumentException($"'Also' aceita até {BoundaryQuery.MaxFolders} pastas.", nameof(query));
        var options = new JsonObject
        {
            ["maxPerLink"] = Math.Clamp(query.MaxPerLink, 1, BoundaryQuery.PerLinkCeiling),
            ["maxLinks"] = Math.Clamp(query.MaxLinks, 1, BoundaryQuery.LinksCeiling)
        };
        if (query.Under.Length == 0) return options;
        options["under"] = Folder(query.Under);
        options["also"] = new JsonArray([.. also.Select(folder => (JsonNode)JsonValue.Create(Folder(folder))!)]);
        return options;
    }

    /// <summary>Pasta vazia, com barra nas pontas, com <c>\</c>, com <c>..</c> ou grande demais é erro de quem chama: tirá-la calado esconderia uma fronteira.</summary>
    private static string Folder(string folder) =>
        folder.Length is > 0 and <= BoundaryQuery.MaxFolderLength && !folder.StartsWith('/') && !folder.EndsWith('/') && !folder.Contains('\\') && !folder.Split('/').Contains("..")
            ? folder
            : throw new ArgumentException("A pasta é um caminho relativo do projeto, com '/', sem barra nas pontas, sem '..' e de até 500 caracteres.", nameof(folder));
}

/// <summary>
/// A resposta do <c>boundaries</c> em <see cref="BoundaryMap"/>. Tolerante ao que o motor acrescentar e estrita no que o contrato exige: um campo
/// obrigatório faltando ou fora do tipo, ou uma classe fora do vocabulário, recusa a resposta toda (nulo), porque uma ligação descartada calada esconderia
/// uma dependência. Resposta sem ponto cego ou sem limites também é recusada: o contrato diz que eles vêm em todas.
/// </summary>
internal static class BoundaryResponse
{
    private static readonly string[] Classes = [MapConfidence.Extracted, MapConfidence.Inferred, MapConfidence.Declared, MapConfidence.Ambiguous, MapConfidence.Broken, "resolved", "approved"];
    private sealed class Malformed : Exception;

    public static BoundaryMap? Read(JsonObject graph)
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

    private static BoundaryMap Parse(JsonObject graph)
    {
        var blindSpots = Items(graph, "blindSpots", spot => new ReachBlindSpot(Text(spot, "kind"), Text(spot, "detail"), JsonRead.NonBlank(spot["where"])));
        var limitations = Strings(graph, "limitations");
        if (blindSpots.Count == 0 || limitations.Count == 0) throw new Malformed();
        var mode = Text(graph, "mode");
        if (mode is not (BoundaryModes.Modules or BoundaryModes.Folders)) throw new Malformed();
        var cycles = Obj(graph, "cycles");
        var cut = Obj(graph, "cut");
        return new BoundaryMap(
            graph.ContainsKey("graphRevision") ? graph["graphRevision"] is null ? null : Int(graph, "graphRevision") : throw new Malformed(),
            mode,
            Items(graph, "units", unit => new BoundaryUnit(Text(unit, "id"), Int(unit, "files"), Int(unit, "testFiles"), JsonRead.NonBlank(unit["manifest"]))),
            Items(graph, "links", Link),
            new BoundaryCycles(Int(cycles, "total"), Int(cycles, "omitted"), Items(cycles, "components", component => new BoundaryCycle(
                Int(component, "size", 1), Strings(component, "nodes"), Int(component, "nodesOmitted"), Strings(component, "example")))),
            new BoundaryCut(Int(cut, "units"), Int(cut, "links"), Int(cut, "filesNotLoaded")),
            blindSpots,
            limitations);
    }

    private static BoundaryLink Link(JsonObject link)
    {
        var byConfidence = Obj(link, "byConfidence").ToDictionary(pair => pair.Key, pair => JsonRead.Int(pair.Value) is { } count and >= 0 ? count : throw new Malformed(), StringComparer.Ordinal);
        if (byConfidence.Keys.Any(name => !Classes.Contains(name))) throw new Malformed();
        return new BoundaryLink(Text(link, "source"), Text(link, "target"), Int(link, "total", 1), byConfidence, Items(link, "edges", Edge), Int(link, "omitted"));
    }

    private static BoundaryEdge Edge(JsonObject edge)
    {
        var confidence = Text(edge, "confidence");
        if (!Classes.Contains(confidence)) throw new Malformed();
        List<string> candidates = edge["candidates"] is null ? [] : [.. Strings(edge, "candidates").Take(MapConfidence.MaxCandidates)];
        var evidence = edge["evidence"] is JsonObject span ? new BoundaryEvidence(Int(span, "startLine", 1), Int(span, "endLine", 1)) : edge["evidence"] is null ? null : throw new Malformed();
        return new BoundaryEdge(Text(edge, "source"), Text(edge, "target"), Text(edge, "kind"), confidence, evidence, candidates, edge["candidatesTotal"] is null ? candidates.Count : Int(edge, "candidatesTotal"));
    }

    private static JsonObject Obj(JsonObject node, string name) => node[name] as JsonObject ?? throw new Malformed();

    private static string Text(JsonObject node, string name) => JsonRead.NonBlank(node[name]) ?? throw new Malformed();

    private static int Int(JsonObject node, string name, int min = 0) => JsonRead.Int(node, name) is { } number && number >= min ? number : throw new Malformed();

    private static List<T> Items<T>(JsonObject node, string name, Func<JsonObject, T> read) =>
        node[name] is JsonArray items ? [.. items.Select(item => read(item as JsonObject ?? throw new Malformed()))] : throw new Malformed();

    private static List<string> Strings(JsonObject node, string name) =>
        node[name] is JsonArray items ? [.. items.Select(item => JsonRead.NonBlank(item) ?? throw new Malformed())] : throw new Malformed();
}
