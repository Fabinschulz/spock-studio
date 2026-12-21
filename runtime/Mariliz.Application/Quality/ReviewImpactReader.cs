using System.Text.RegularExpressions;
using Mariliz.Application.Context;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Quality;

/// <summary>
/// O impacto de um diff como o motor o responde: os arquivos alterados são as sementes e o que o mapa alcança até <see cref="Depth"/> saltos volta com a
/// força e a distância de cada um, os pontos cegos, o corte dos tetos e o que mudou depois da indexação. É a única pergunta que a revisão faz ao mapa
/// sobre dependentes: o juiz <see cref="DependencyImpact"/> e a seção do prompt (<see cref="ReviewImpactSection"/>) leem o mesmo <see cref="ImpactReport"/>,
/// cada um com as suas sementes. Só lê; o texto e o veredito são de quem consome.
/// </summary>
internal sealed class ReviewImpactReader(ProjectStructureMap map, IProjectFilesFactory files)
{
    // Dois saltos: o segundo círculo é o que um defeito no contrato alcança sem ninguém ter mexido nele, e é o que cabe no orçamento de tempo da régua
    // do impacto (650 ms p95 em 10 mil arquivos). A régua não provou ganho de recall acima de um salto, então a profundidade não vira promessa: cada item sai com a força.
    public const int Depth = 2;

    // O teto do motor no total (ReachQuery.DefaultTotal): a revisão mostra todos os que a travessia devolveu e quem consome escolhe quantos cabem.
    private static readonly ImpactQuery Query = new(ReachQuery.DefaultTotal, Depth);

    /// <summary>Só os caminhos que o contrato do motor aceita como semente, sem repetição: um nome estranho de arquivo não pode derrubar a revisão.</summary>
    public static IReadOnlyList<string> Seeds(IEnumerable<string> paths) =>
        [.. paths.Where(ReachRequest.IsSeed).Distinct(StringComparer.Ordinal).Take(ProjectStructureMap.MaxPaths)];

    /// <summary>Nulo quando o mapa não respondeu (sem índice, motor fora do ar ou resposta fora do contrato): quem chama diz isso, nunca finge "sem dependentes".</summary>
    public async Task<ImpactReport?> ReadAsync(string projectId, string root, IReadOnlyList<string> seeds, CancellationToken ct)
    {
        var scans = new Dictionary<string, Regex?>(StringComparer.Ordinal);
        var travel = await ImpactTravel.ReadAsync(map, files.Open(root), projectId, root, seeds, Query, seed => ScanOf(scans, seed), ct);
        if (travel.Result is not { } reach) return null;
        var selection = travel.Selection;
        return new ImpactReport(
            ImpactModes.File, true, [.. seeds.Select(seed => new ImpactDefinition(seed, 1, null))], selection.Dependents, selection.Total, selection.Withheld,
            [.. reach.Limitations], travel.ToReach(Query));
    }

    // As linhas de um dependente direto são onde o nome da semente aparece (sem pasta nem extensão); um nome curto ou genérico não diz nada.
    private static Regex? ScanOf(Dictionary<string, Regex?> scans, string seed)
    {
        if (scans.TryGetValue(seed, out var known)) return known;
        var stem = Path.GetFileNameWithoutExtension(seed);
        return scans[seed] = stem.Length < 3 || ImpactLines.IsGeneric(stem) ? null : ImpactLines.Word(stem);
    }
}
