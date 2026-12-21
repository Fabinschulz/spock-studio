using Mariliz.Application.Context;
using Mariliz.Application.Quality;

namespace Mariliz.Application.Tests.Support;

/// <summary>Um impacto de diff montado à mão, para o juiz e a seção do prompt serem testados puros, sem motor nem disco.</summary>
internal static class ReviewImpacts
{
    public const string Approximation = FakeMap.Approximation;

    public static ReachBlindSpot Spot(string kind, string detail, string? where = null) => new(kind, detail, where);

    public static readonly ReachBlindSpot[] Always =
    [
        Spot(BlindSpotKinds.Approximation, Approximation),
        Spot(BlindSpotKinds.Behavior, "O mapa mede alcance estrutural, não comportamento.")
    ];

    /// <param name="seed">O arquivo alterado de onde o dependente veio (o primeiro da rota).</param>
    /// <param name="via">Os arquivos entre a semente e o dependente.</param>
    public static ImpactDependent Dependent(string path, string seed, int distance = 1, string strength = ImpactStrength.Strong, string kind = MapKinds.Uses, string line = "", params string[] via)
    {
        var route = new List<string> { seed };
        route.AddRange(via);
        route.Add(path);
        var confidence = strength switch { ImpactStrength.Strong => MapConfidence.Extracted, ImpactStrength.Probable => MapConfidence.Inferred, _ => MapConfidence.Ambiguous };
        return new ImpactDependent(path, kind, line.Length == 0 ? [] : [new ImpactLine(7, line)], new ImpactWay(distance, strength, confidence, route, [new ReachEvidence(path, 7, 7)], [], 0));
    }

    public static ImpactReport Report(
        IReadOnlyList<string> seeds, IReadOnlyList<ImpactDependent> dependents, ReachCut? cut = null, IEnumerable<ReachBlindSpot>? spots = null, IReadOnlyList<string>? stale = null,
        int withheld = 0, int depth = ReviewImpactReader.Depth) =>
        new(ImpactModes.File, true, [.. seeds.Select(seed => new ImpactDefinition(seed, 1, null))], dependents, dependents.Count, withheld, ["limite do motor"],
            new ImpactReach(depth, 7, [], 0, cut ?? new ReachCut([], 0, 0), new ReachStale(stale is not null, stale ?? []), [.. Always, .. spots ?? []]));
}
