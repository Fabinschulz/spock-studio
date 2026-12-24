using Mariliz.Application.Ports;

namespace Mariliz.Application.Context;

/// <param name="EntryPoint">O id do ponto de entrada, como em <see cref="ImpactEntryPoints.Listed"/>.</param>
/// <param name="Distance">Quantos saltos separam a origem do fecho do arquivo; zero é o próprio arquivo da tela.</param>
/// <param name="Strength">Um de <see cref="ImpactStrength"/>: faixa nomeada, nunca probabilidade.</param>
public sealed record ImpactEntryHit(string EntryPoint, int Distance, string Strength);

/// <summary>Um arquivo da resposta do impacto (o alvo ou um afetado) e os pontos de entrada cujo fecho o contém.</summary>
/// <param name="Declares">Quantos pontos de entrada o arquivo declara: um arquivo de rotas declara as telas sem estar no fecho delas.</param>
/// <param name="ReachedBy">Em quantos fechos o arquivo está, contra <see cref="ImpactEntryPoints.Population"/>.</param>
/// <param name="Band">Um de <see cref="ClosureBands"/>; nulo quando nenhum ponto de entrada o alcança.</param>
/// <param name="Summarized">O arquivo é do núcleo comum e a lista passaria do teto: vem a contagem, sem a lista.</param>
/// <param name="Omitted">Quantos dos que o alcançam não estão em <paramref name="EntryPoints"/>: pelo resumo, pelo teto ou pelas regras de conhecimento.</param>
public sealed record ImpactEntryFile(string File, int Declares, int ReachedBy, string? Band, bool Summarized, IReadOnlyList<ImpactEntryHit> EntryPoints, int Omitted);

/// <summary>
/// Só com <see cref="ImpactQuery.IncludeEntryPoints"/>: para o alvo e cada arquivo mostrado, os pontos de entrada que o alcançam pelo fecho por arquivo. Não é
/// análise de chamadas, e um arquivo do núcleo comum é alcançado por quase todos: aí vem a contagem e não a lista. Só contagens e faixas de vocabulário fechado.
/// </summary>
/// <param name="Answered">O motor respondeu. Falso é "não calculado", não "nenhum ponto de entrada".</param>
/// <param name="Population">Quantos pontos de entrada têm fecho no projeto.</param>
/// <param name="CoreAt">Em quantos deles um arquivo precisa estar para ser do núcleo comum.</param>
/// <param name="WithCapabilities">O pedido incluiu a capacidade candidata de cada ponto de entrada listado.</param>
/// <param name="Listed">Os pontos de entrada citados em <paramref name="Files"/>, uma vez cada, com a capacidade candidata que cada um origina.</param>
/// <param name="Limit">O teto de pontos de entrada por arquivo que o motor usou.</param>
/// <param name="Withheld">Pontos de entrada que alcançam algum arquivo e ficaram de fora pelas regras de conhecimento de agora.</param>
/// <param name="BlindSpots">
/// O que o levantamento dos pontos de entrada não enxerga no projeto (quais frameworks são lidos, quais chamadas externas são lidas). Os que dizem como ler esta resposta
/// (<see cref="EntryReachBlindSpots.Leading"/>) e os de um arquivo dela vão com os da travessia, em <see cref="ImpactReach.BlindSpots"/>.
/// </param>
public sealed record ImpactEntryPoints(
    bool Answered, int Population, int CoreAt, bool WithCapabilities, IReadOnlyList<ImpactEntryFile> Files, IReadOnlyList<CapabilityCandidate> Listed, int Limit, int Withheld,
    IReadOnlyList<ReachBlindSpot> BlindSpots);

/// <summary>
/// Junta ao relatório do impacto os pontos de entrada que alcançam cada arquivo dele. A relação é do motor (<see cref="ProjectStructureMap.EntryReachAsync"/>,
/// o fecho guardado lido ao contrário): aqui só se pergunta uma vez, pelo alvo e pelos arquivos mostrados, e se tira o que as regras de conhecimento não deixam citar.
/// </summary>
internal static class ImpactEntryReach
{
    public const int PerFile = 5;

    /// <summary>O teto de pontos de entrada distintos na resposta inteira: sem ele, trinta arquivos com cinco cada dariam uma lista maior que a do impacto.</summary>
    public const int MaxListed = 40;

    public const string Unanswered = "Os pontos de entrada dos arquivos não foram calculados: o mapa estrutural não respondeu.";

    public const string CandidatesOnly = "Toda capacidade é candidata, derivada do índice: ninguém a aprovou, e esta resposta não aprova.";

    public static async Task<ImpactReport> AddAsync(
        ProjectStructureMap map, IProjectFiles disk, string projectId, string root, ImpactReport report, IReadOnlyList<string> paths, bool withCapabilities, CancellationToken ct)
    {
        if (paths.Count == 0 || await map.EntryReachAsync(projectId, paths, ct, PerFile, root) is not { } reach)
            return report with
            {
                EntryPoints = new ImpactEntryPoints(false, 0, 0, withCapabilities, [], [], PerFile, 0, []), Limitations = [.. report.Limitations, Unanswered]
            };

        var gate = new AttentionGate(disk);
        gate.Load(reach.Capabilities.SelectMany(item => new[] { item.EntryPoint.File, item.Origin.File }));
        var known = reach.Capabilities.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var listed = new Dictionary<string, CapabilityCandidate>(StringComparer.Ordinal);
        var withheld = new HashSet<string>(StringComparer.Ordinal);
        var files = new List<ImpactEntryFile>();
        foreach (var file in reach.Files)
        {
            var hits = new List<ImpactEntryHit>();
            foreach (var hit in file.EntryPoints)
            {
                var candidate = known[hit.Capability];
                if (!gate.Allows(candidate.EntryPoint.File) || !gate.Allows(candidate.Origin.File)) withheld.Add(hit.Capability);
                else if (listed.ContainsKey(hit.Capability) || listed.Count < MaxListed)
                {
                    listed.TryAdd(hit.Capability, candidate);
                    hits.Add(new ImpactEntryHit(candidate.EntryPoint.Id, hit.Distance, hit.Strength));
                }
            }
            files.Add(new ImpactEntryFile(file.File, file.Declares, file.ReachedBy, file.Band, file.Summarized, hits, file.ReachedBy - hits.Count));
        }

        // Os pontos cegos gerais do levantamento não sobem para os da resposta: no texto eles ocupariam o orçamento dos dependentes, e o que diz como ler
        // esta resposta (fecho por arquivo, núcleo comum, índice de pasta, arquivo fora de todo fecho) é que precisa estar à vista.
        var seen = report.Reach.BlindSpots.Select(spot => (spot.Kind, spot.Detail, spot.Where)).ToHashSet();
        var spots = AttentionView.BlindSpots(gate, reach.BlindSpots).Where(spot => seen.Add((spot.Kind, spot.Detail, spot.Where)))
            .ToLookup(spot => EntryReachBlindSpots.Leading.Contains(spot.Kind) || ImpactVisibility.IsAboutFile(spot));
        return report with
        {
            EntryPoints = new ImpactEntryPoints(true, reach.Population, reach.CoreAt, withCapabilities, files, [.. listed.Values], reach.Cut.Limit, withheld.Count, [.. spots[false]]),
            Reach = report.Reach with { BlindSpots = [.. report.Reach.BlindSpots, .. spots[true]] },
            Limitations = withCapabilities ? [.. report.Limitations, CandidatesOnly] : report.Limitations
        };
    }
}
