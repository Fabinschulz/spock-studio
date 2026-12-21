using System.Text.RegularExpressions;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Context;

/// <summary>
/// O que a travessia do motor devolveu para um conjunto de sementes, já passado pelas regras de conhecimento e escolhido para mostrar.
/// <see cref="Result"/> é nulo quando o mapa não respondeu (sem índice, motor fora do ar ou resposta fora do contrato).
/// </summary>
internal sealed record TravelReading(ReachResult? Result, ImpactVisibility? Visible, ImpactSelection Selection)
{
    public static readonly TravelReading Silent = new(null, null, ImpactSelection.Empty);

    /// <summary>O que a resposta de impacto leva além dos dependentes; sem resposta do motor, o ponto cego é o próprio motivo.</summary>
    public ImpactReach ToReach(ImpactQuery query) =>
        Result is null || Visible is null
            ? ImpactReach.NothingSearched("O mapa estrutural não respondeu: nada foi procurado nele.")
            : new ImpactReach(
                Result.Depth, Result.GraphRevision, Selection.Tests, Selection.TestsTotal, Result.Cut,
                new ReachStale(Result.Stale.Checked, [.. Result.Stale.Files.Where(Visible.Allows)]),
                [.. Result.BlindSpots.Where(spot => !ImpactVisibility.IsAboutFile(spot) || Visible.Allows(spot.Where!))]);
}

/// <summary>
/// A pergunta ao motor e a escolha do que mostrar, comuns a quem pergunta o impacto de um alvo (<see cref="ProjectImpact"/>) e a quem pergunta o de um
/// diff (a revisão): o pedido do <c>reach</c>, a leitura de visibilidade e a seleção ordenada. Não escreve texto nem decide veredito.
/// </summary>
internal static class ImpactTravel
{
    // Um salto pede o teto do índice (200); mais de um usa os tetos que a régua do impacto mediu (100 por salto, 300 no total), que é o que dá o tempo.
    public static ReachQuery AsReach(ImpactQuery query) => query.Depth == 1
        ? new ReachQuery(1, null, query.MinConfidence, ProjectStructureMap.MaxDependents, ProjectStructureMap.MaxDependents)
        : new ReachQuery(query.Depth, null, query.MinConfidence);

    /// <param name="scanOf">A palavra que procura as linhas dos dependentes diretos de cada semente (pelo arquivo dela); nulo é sem linha.</param>
    public static async Task<TravelReading> ReadAsync(
        ProjectStructureMap map, IProjectFiles disk, string projectId, string root, IReadOnlyCollection<string> seeds, ImpactQuery query,
        Func<string, Regex?> scanOf, CancellationToken ct)
    {
        var bounded = query with { Depth = Math.Clamp(query.Depth, 1, ReachQuery.MaxDepth) };
        if (await map.ReachAsync(projectId, seeds, ct, AsReach(bounded), root) is not { } reach) return TravelReading.Silent;
        var visible = ImpactVisibility.Read(disk, reach, seeds);
        return new TravelReading(reach, visible, ImpactDependents.Select(reach, visible, bounded, scanOf));
    }
}
