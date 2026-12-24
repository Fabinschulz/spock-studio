using System.Text.Json.Nodes;

namespace Mariliz.Application.Context;

/// <summary>O estado de uma capacidade. O índice só deriva candidatas: aprovar é de uma pessoa e não acontece nesta resposta.</summary>
public static class CapabilityStates
{
    public const string Candidate = "candidate";
}

/// <summary>De onde o fecho de uma capacidade parte.</summary>
public static class CapabilityOriginBasis
{
    /// <summary>O arquivo da tela ou do handler que o ponto de entrada monta.</summary>
    public const string Module = "module";

    /// <summary>O arquivo que declara o ponto de entrada, quando o leitor não ligou a tela a um arquivo do projeto.</summary>
    public const string DeclaringFile = "declaring-file";

    public static readonly IReadOnlyList<string> All = [Module, DeclaringFile];
}

/// <summary>
/// A faixa de um arquivo do fecho, pelo número de pontos de entrada cujo fecho o contém: só este, quase todos (o núcleo comum) ou o resto.
/// É contagem, nunca nota nem percentual.
/// </summary>
public static class ClosureBands
{
    public const string Exclusive = "exclusive";
    public const string Shared = "shared";
    public const string Core = "core";

    /// <summary>Da mais própria da capacidade para a menos.</summary>
    public static readonly IReadOnlyList<string> All = [Exclusive, Shared, Core];

    public static int Order(string band) => band == Exclusive ? 0 : band == Shared ? 1 : 2;
}

/// <summary>Os limites do <c>capabilities</c>, os mesmos do contrato do motor (<c>contracts.messages.CAPABILITIES_*</c>).</summary>
public static class CapabilityLimits
{
    public const int DefaultLimit = 100;
    public const int MaxLimit = 500;
    public const int DefaultFiles = 500;
    public const int MaxFiles = 2000;
    public const int MaxIdLength = 1000;
}

/// <param name="Basis">Um de <see cref="CapabilityOriginBasis"/>.</param>
public sealed record CapabilityOrigin(string File, string Basis);

/// <param name="Omitted">Quantos o teto deixou de fora. Zero é "nada cortado".</param>
public sealed record CapabilityCut(int Omitted, int Limit);

/// <summary>Quantos arquivos do fecho chegam por cada classe de caminho (<see cref="ImpactStrength"/>).</summary>
public sealed record ClosureStrengths(int Strong, int Probable, int Possible);

/// <param name="Files">Quantos arquivos o fecho tem, a origem incluída.</param>
/// <param name="Depth">O salto do arquivo mais distante da origem.</param>
/// <param name="Exclusive">Arquivos que só este ponto de entrada alcança.</param>
/// <param name="Core">Arquivos do núcleo comum: o que quase todo ponto de entrada alcança.</param>
/// <param name="Cut">O que a travessia viu e o teto do fecho não deixou entrar; o que só se alcançaria por eles não foi visitado.</param>
public sealed record CapabilityClosure(int Files, int Depth, int Exclusive, int Shared, int Core, ClosureStrengths ByStrength, CapabilityCut Cut);

/// <summary>
/// As bordas da capacidade (chamadas externas). Nesta versão do contrato o motor não as extrai: <paramref name="Read"/> é sempre falso, não há item e o
/// ponto cego <c>boundaries_not_read</c> vem na resposta. Falso não quer dizer capacidade sem borda.
/// </summary>
public sealed record CapabilityBoundaries(bool Read);

/// <summary>Os testes que dependem diretamente de um arquivo do fecho, pela faixa mais própria que cada um toca.</summary>
public sealed record CapabilityTestCounts(int Total, int Exclusive, int Shared, int Core);

/// <param name="Strength">Um de <see cref="ImpactStrength"/>.</param>
/// <param name="Band">Um de <see cref="ClosureBands"/>.</param>
/// <param name="Owners">Em quantos pontos de entrada o arquivo aparece.</param>
/// <param name="Via">O arquivo anterior no menor caminho desde a origem; nulo na origem.</param>
/// <param name="Evidence">Onde <paramref name="Via"/> nomeia este arquivo: linhas, nunca o trecho.</param>
public sealed record ClosureMember(string File, int Distance, string Strength, string Band, int Owners, string? Via, IReadOnlyList<ReachEvidence> Evidence);

/// <param name="Touches">Quantos arquivos do fecho o teste toca.</param>
/// <param name="Band">A faixa mais própria entre os arquivos que ele toca (<see cref="ClosureBands"/>).</param>
public sealed record CapabilityTest(string File, int Touches, string Band);

/// <summary>Os arquivos do fecho, em ordem de salto, e os testes que o tocam. Só vem quando a pergunta é por uma capacidade.</summary>
public sealed record CapabilityDetail(
    IReadOnlyList<ClosureMember> Members, CapabilityCut MembersCut, IReadOnlyList<CapabilityTest> Tests, CapabilityCut TestsCut);

/// <param name="Id">O id da capacidade: <c>capability:</c> seguido do id do ponto de entrada.</param>
/// <param name="State">Sempre <see cref="CapabilityStates.Candidate"/>.</param>
/// <param name="SharedOrigin">Quantos outros pontos de entrada partem do mesmo arquivo: o fecho deles é igual a este.</param>
/// <param name="Detail">Nulo na lista.</param>
public sealed record CapabilityCandidate(
    string Id, string State, EntryPoint EntryPoint, CapabilityOrigin Origin, int SharedOrigin, CapabilityClosure Closure,
    CapabilityBoundaries Boundaries, CapabilityTestCounts Tests, CapabilityDetail? Detail);

/// <param name="EntryPoints">Os pontos de entrada que o índice declara.</param>
/// <param name="Candidates">Os que viraram capacidade.</param>
/// <param name="Selected">Os que o recorte da pergunta escolheu, antes do corte da lista.</param>
/// <param name="Skipped">Os que não viram capacidade por regra (redirecionamento).</param>
/// <param name="BeyondCeiling">Os que ficaram além do teto do levantamento.</param>
/// <param name="Origins">Quantos fechos diferentes existem (pontos de entrada com a mesma origem dividem um).</param>
/// <param name="ClosuresCut">Quantos fechos o teto de arquivos cortou.</param>
public sealed record CapabilityCounts(
    int EntryPoints, int Candidates, int Selected, int Skipped, int BeyondCeiling, int Origins, IReadOnlyDictionary<string, int> ByBasis, int ClosuresCut);

/// <summary>Quanto os fechos se sobrepõem, em arquivos da união deles por faixa. Só contagens.</summary>
/// <param name="CoreAt">Em quantos pontos de entrada um arquivo precisa estar para ser do núcleo comum.</param>
/// <param name="CoreSample">Os primeiros arquivos do núcleo comum, pelo nome.</param>
public sealed record CapabilityOverlap(int Population, int CoreAt, int Files, int Exclusive, int Shared, int Core, IReadOnlyList<string> CoreSample);

/// <summary>
/// As capacidades candidatas do projeto, como o motor responde ao <c>capabilities</c> (schema <c>ai.knowledge.capabilities.v1</c>). Toda capacidade é derivada
/// do índice e ninguém a aprovou. Lista vazia não é "projeto sem capacidade", e bordas não lidas não são "sem borda": <see cref="BlindSpots"/> diz o que a
/// análise não enxerga e nunca vem vazio.
/// </summary>
public sealed record CapabilityMap(
    int? GraphRevision, IReadOnlyList<CapabilityCandidate> Items, CapabilityCounts Counts, CapabilityOverlap Overlap, CapabilityCut Cut,
    IReadOnlyList<ReachBlindSpot> BlindSpots, ReachStale Stale, IReadOnlyList<string> Limitations);

/// <summary>O pedido de <c>capabilities</c>: o que é erro de quem chama é recusado aqui, antes de ir ao motor.</summary>
internal static class CapabilityRequest
{
    private const string Prefix = "entry_point:";
    private const string Marker = "#ep:";

    /// <summary>O id de um ponto de entrada como o grafo o escreve. Outro texto é erro de quem chama: pedir a capacidade errada calado esconderia a certa.</summary>
    public static string EntryPointId(string id)
    {
        var marker = id.IndexOf(Marker, StringComparison.Ordinal);
        if (id.Length > CapabilityLimits.MaxIdLength || !id.StartsWith(Prefix, StringComparison.Ordinal) || marker <= Prefix.Length || marker + Marker.Length >= id.Length
            || id.Contains('\n') || id.Contains('\r'))
            throw new ArgumentException("O id é o de um ponto de entrada do grafo (entry_point:<arquivo>#ep:<declaração>), de até 1000 caracteres.", nameof(id));
        return id;
    }
}

/// <summary>
/// A resposta de <c>capabilities</c>. Como <see cref="EntryPointResponse"/>: campo do contrato faltando, fora do tipo ou fora do vocabulário recusa a
/// resposta toda (nulo), porque uma capacidade descartada calada faria a lista parecer inteira.
/// </summary>
internal static class CapabilityResponse
{
    public const string Schema = "ai.knowledge.capabilities.v1";

    private sealed class Malformed : Exception;

    public static CapabilityMap? Read(JsonObject answer)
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

    /// <summary>Uma capacidade repetida dentro de outra resposta do motor (o alcance por ponto de entrada cita as dele inteiras). Nulo quando sai do contrato.</summary>
    public static CapabilityCandidate? ReadItem(JsonObject item)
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

    private static CapabilityMap Map(JsonObject answer)
    {
        if (Text(answer, "schema") != Schema) throw new Malformed();
        var counts = Obj(answer, "counts");
        var overlap = Obj(answer, "overlap");
        var stale = Obj(answer, "stale");
        var spots = Items(answer, "blindSpots", spot => new ReachBlindSpot(Text(spot, "kind"), Text(spot, "detail"), Nullable(spot, "where")));
        // O contrato nunca manda a lista de pontos cegos vazia: sem ela a resposta pareceria uma garantia.
        if (spots.Count == 0) throw new Malformed();
        return new CapabilityMap(
            NullableInt(answer, "graphRevision"),
            Items(answer, "capabilities", Item),
            new CapabilityCounts(
                Int(counts, "entryPoints"), Int(counts, "candidates"), Int(counts, "selected"), Int(counts, "skipped"), Int(counts, "beyondCeiling"),
                Int(counts, "origins"), Counts(counts, "byBasis"), Int(counts, "closuresCut")),
            new CapabilityOverlap(
                Int(overlap, "population"), Int(overlap, "coreAt"), Int(overlap, "files"), Int(overlap, ClosureBands.Exclusive), Int(overlap, ClosureBands.Shared),
                Int(overlap, ClosureBands.Core), Strings(overlap, "coreSample")),
            Cut(answer, "cut"),
            spots,
            new ReachStale(Bool(stale, "checked"), Strings(stale, "files")),
            Strings(answer, "limitations"));
    }

    private static CapabilityCandidate Item(JsonObject item)
    {
        var origin = Obj(item, "origin");
        var closure = Obj(item, "closure");
        var strengths = Obj(closure, "byStrength");
        var boundaries = Obj(item, "boundaries");
        var tests = Obj(item, "tests");
        // Borda lida ou item de borda é de uma versão do contrato que este cliente não conhece: ler pela metade faria a capacidade parecer sem borda.
        if (Bool(boundaries, "read") || boundaries["items"] is not JsonArray { Count: 0 }) throw new Malformed();
        return new CapabilityCandidate(
            Text(item, "id"),
            OneOf(Text(item, "state"), [CapabilityStates.Candidate]),
            EntryPointResponse.ReadItem(Obj(item, "entryPoint")) ?? throw new Malformed(),
            new CapabilityOrigin(Text(origin, "file"), OneOf(Text(origin, "basis"), CapabilityOriginBasis.All)),
            Int(item, "sharedOrigin"),
            new CapabilityClosure(
                Int(closure, "files"), Int(closure, "depth"), Int(closure, ClosureBands.Exclusive), Int(closure, ClosureBands.Shared), Int(closure, ClosureBands.Core),
                new ClosureStrengths(Int(strengths, ImpactStrength.Strong), Int(strengths, ImpactStrength.Probable), Int(strengths, ImpactStrength.Possible)),
                Cut(closure, "cut")),
            new CapabilityBoundaries(false),
            new CapabilityTestCounts(Int(tests, "total"), Int(tests, ClosureBands.Exclusive), Int(tests, ClosureBands.Shared), Int(tests, ClosureBands.Core)),
            item.ContainsKey("detail") ? item["detail"] is null ? null : Detail(Obj(item, "detail")) : throw new Malformed());
    }

    private static CapabilityDetail Detail(JsonObject detail) => new(
        Items(detail, "members", Member), Cut(detail, "membersCut"),
        Items(detail, "tests", test => new CapabilityTest(Text(test, "file"), Int(test, "touches"), OneOf(Text(test, "band"), ClosureBands.All))),
        Cut(detail, "testsCut"));

    private static ClosureMember Member(JsonObject member) => new(
        Text(member, "file"), Int(member, "distance"), OneOf(Text(member, "strength"), ImpactStrength.All), OneOf(Text(member, "band"), ClosureBands.All),
        Int(member, "owners"), Nullable(member, "via"),
        Items(member, "evidence", found => new ReachEvidence(Text(found, "file"), Int(found, "startLine"), Int(found, "endLine"))));

    private static CapabilityCut Cut(JsonObject node, string name)
    {
        var cut = Obj(node, name);
        return new CapabilityCut(Int(cut, "omitted"), Int(cut, "limit"));
    }

    private static string OneOf(string value, IReadOnlyList<string> vocabulary) => vocabulary.Contains(value) ? value : throw new Malformed();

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
