using System.Text.Json.Nodes;

namespace Mariliz.Application.Context;

/// <summary>Os limites do <c>entryReach</c>, os mesmos do contrato do motor (<c>contracts.messages.ENTRY_REACH_*</c>).</summary>
public static class EntryReachLimits
{
    public const int DefaultLimit = 10;
    public const int MaxLimit = 50;
}

/// <summary>O estado de leitura de um arquivo no índice (<c>knowledge.graph</c>), como o motor o escreve.</summary>
public static class MapFileStates
{
    public const string Read = "read";
    public const string Unmapped = "unmapped";
    public const string NoExtractor = "noExtractor";
    public const string NotIndexed = "notIndexed";

    public static readonly IReadOnlyList<string> All = [Read, Unmapped, NoExtractor, NotIndexed];
}

/// <summary>Os pontos cegos próprios do alcance por ponto de entrada (<c>knowledge/analysis/entry_reach.py</c> e <c>capabilities.py</c>), como o motor os escreve.</summary>
public static class EntryReachBlindSpots
{
    /// <summary>O fecho é por arquivo, sem relação de chamada.</summary>
    public const string FileClosure = "file_closure";

    /// <summary>Há arquivo pedido no núcleo comum: para ele o fecho não separa as capacidades.</summary>
    public const string CommonCore = "common_core";

    /// <summary>Um caminho por arquivo de índice de pasta traz todos os reexportados: a contagem pode estar inflada.</summary>
    public const string ReexportInflation = "reexport_inflation";

    /// <summary>Há arquivo pedido fora de todo fecho, o que não prova que nenhuma tela o usa.</summary>
    public const string Unreached = "unreached_files";

    /// <summary>Os que dizem como ler esta resposta: vêm antes dos gerais do levantamento, para o corte de texto não os tirar primeiro.</summary>
    public static readonly IReadOnlyList<string> Leading = [FileClosure, CommonCore, ReexportInflation, Unreached];
}

/// <param name="Capability">O id da capacidade candidata: <c>capability:</c> seguido do id do ponto de entrada.</param>
/// <param name="Distance">Quantos saltos separam a origem do fecho do arquivo; zero é o próprio arquivo da tela.</param>
/// <param name="Strength">Um de <see cref="ImpactStrength"/>: faixa nomeada, nunca probabilidade.</param>
public sealed record EntryReachHit(string Capability, int Distance, string Strength);

/// <summary>Um arquivo pedido e os pontos de entrada que o alcançam.</summary>
/// <param name="State">Um de <see cref="MapFileStates"/>.</param>
/// <param name="Declares">Quantos pontos de entrada com capacidade o arquivo declara (um arquivo de rotas declara as telas sem estar no fecho delas).</param>
/// <param name="ReachedBy">Em quantos fechos o arquivo está.</param>
/// <param name="Band">Um de <see cref="ClosureBands"/>; nulo quando nenhum ponto de entrada o alcança.</param>
/// <param name="Summarized">O arquivo é do núcleo comum e a lista passaria do teto: vem a contagem, sem a lista.</param>
/// <param name="Cut">Quantos pontos de entrada o alcançam e não estão em <paramref name="EntryPoints"/>, pelo resumo ou pelo teto.</param>
public sealed record EntryReachFile(
    string File, string State, int Declares, int ReachedBy, string? Band, bool Summarized, IReadOnlyList<EntryReachHit> EntryPoints, CapabilityCut Cut);

/// <param name="ListsCut">Arquivos cuja lista o teto cortou (os resumidos não contam aqui).</param>
public sealed record EntryReachCounts(int Asked, int Reached, int Unreached, int Summarized, int ListsCut);

/// <summary>
/// Os pontos de entrada que alcançam cada arquivo pedido, como o motor responde ao <c>entryReach</c> (schema <c>ai.knowledge.entryreach.v1</c>). É o fecho
/// por arquivo lido ao contrário: um arquivo do núcleo comum é alcançado por quase todos e isso não separa capacidade nenhuma. <see cref="BlindSpots"/>
/// nunca vem vazio. Só contagens e classes de vocabulário fechado.
/// </summary>
/// <param name="Population">Quantos pontos de entrada têm fecho: o total contra o qual <see cref="EntryReachFile.ReachedBy"/> se lê.</param>
/// <param name="CoreAt">Em quantos deles um arquivo precisa estar para ser do núcleo comum.</param>
/// <param name="Capabilities">As capacidades citadas nas listas, uma vez cada.</param>
public sealed record EntryReachMap(
    int? GraphRevision, int Population, int CoreAt, IReadOnlyList<EntryReachFile> Files, IReadOnlyList<CapabilityCandidate> Capabilities, EntryReachCounts Counts,
    CapabilityCut Cut, IReadOnlyList<ReachBlindSpot> BlindSpots, ReachStale Stale, IReadOnlyList<string> Limitations);

/// <summary>
/// A resposta de <c>entryReach</c>. Como <see cref="CapabilityResponse"/>: campo do contrato faltando, fora do tipo ou fora do vocabulário recusa a resposta
/// toda (nulo), e também a que se contradiz (lista num arquivo resumido, capacidade citada que não veio), porque metade dela pareceria a resposta inteira.
/// </summary>
internal static class EntryReachResponse
{
    public const string Schema = "ai.knowledge.entryreach.v1";

    private sealed class Malformed : Exception;

    public static EntryReachMap? Read(JsonObject answer)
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

    private static EntryReachMap Map(JsonObject answer)
    {
        if (Text(answer, "schema") != Schema) throw new Malformed();
        var counts = Obj(answer, "counts");
        var stale = Obj(answer, "stale");
        var spots = Items(answer, "blindSpots", spot => new ReachBlindSpot(Text(spot, "kind"), Text(spot, "detail"), Nullable(spot, "where")));
        // O contrato nunca manda a lista de pontos cegos vazia: sem ela a resposta pareceria uma garantia.
        if (spots.Count == 0) throw new Malformed();
        var capabilities = Items(answer, "capabilities", item => CapabilityResponse.ReadItem(item) ?? throw new Malformed());
        // O detalhe do fecho é de outra pergunta (capabilities com um ponto de entrada): aqui o contrato só manda o resumo.
        if (capabilities.Any(item => item.Detail is not null)) throw new Malformed();
        var known = capabilities.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        var files = Items(answer, "files", File);
        if (files.Any(file => file.EntryPoints.Any(hit => !known.Contains(hit.Capability)))) throw new Malformed();
        return new EntryReachMap(
            NullableInt(answer, "graphRevision"), Int(answer, "population"), Int(answer, "coreAt"), files, capabilities,
            new EntryReachCounts(Int(counts, "asked"), Int(counts, "reached"), Int(counts, "unreached"), Int(counts, "summarized"), Int(counts, "listsCut")),
            Cut(answer),
            spots,
            new ReachStale(Bool(stale, "checked"), Strings(stale, "files")),
            Strings(answer, "limitations"));
    }

    private static EntryReachFile File(JsonObject file)
    {
        var reachedBy = Int(file, "reachedBy");
        var band = Nullable(file, "band");
        var summarized = Bool(file, "summarized");
        var hits = Items(file, "entryPoints", hit => new EntryReachHit(Text(hit, "capability"), Int(hit, "distance"), OneOf(Text(hit, "strength"), ImpactStrength.All)));
        var cut = Cut(file);
        if (band is not null && !ClosureBands.All.Contains(band)) throw new Malformed();
        // Alcançado sem faixa, faixa sem alcance, lista num resumido ou conta que não fecha: a resposta se contradiz.
        if ((reachedBy == 0) != (band is null) || (summarized && (hits.Count > 0 || band != ClosureBands.Core)) || hits.Count + cut.Omitted != reachedBy) throw new Malformed();
        return new EntryReachFile(Text(file, "file"), OneOf(Text(file, "state"), MapFileStates.All), Int(file, "declares"), reachedBy, band, summarized, hits, cut);
    }

    private static CapabilityCut Cut(JsonObject node)
    {
        var cut = Obj(node, "cut");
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

    private static List<T> Items<T>(JsonObject node, string name, Func<JsonObject, T> read) =>
        node[name] is JsonArray items ? [.. items.Select(item => read(item as JsonObject ?? throw new Malformed()))] : throw new Malformed();

    private static List<string> Strings(JsonObject node, string name) =>
        node[name] is JsonArray items ? [.. items.Select(item => JsonRead.NonBlank(item) ?? throw new Malformed())] : throw new Malformed();
}
