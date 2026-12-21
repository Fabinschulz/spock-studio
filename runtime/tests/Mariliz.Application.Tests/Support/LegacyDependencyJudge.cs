using Mariliz.Application.Context;
using Mariliz.Application.Quality;

namespace Mariliz.Application.Tests.Support;

/// <summary>
/// O juiz de dependências como era antes da entrega 4.7: lê a lista de dependentes de um salto (<c>graph.dependents</c>) e fala dela. É a régua do teste de
/// equivalência: com um impacto que só tem dependentes diretos fortes, o juiz novo diz o mesmo que este, palavra por palavra.
/// </summary>
internal static class LegacyDependencyJudge
{
    private const int MaxShown = 3;

    public static JudgeResult Judge(IReadOnlyCollection<string> changed, IReadOnlyDictionary<string, MapDependents> map, IReadOnlySet<string> inChange)
    {
        var outside = map.Where(pair => changed.Contains(pair.Key))
            .SelectMany(pair => pair.Value.Items.Where(item => item.Kind != MapKinds.Tests && !inChange.Contains(item.Path)).Select(item => (Changed: pair.Key, item.Path)))
            .ToList();
        var cut = map.Any(pair => changed.Contains(pair.Key) && pair.Value.Cut);
        if (outside.Count == 0 && !cut)
            return new JudgeResult(JudgeIds.Dependency, DependencyImpact.Name, ReviewVerdicts.Approved,
                $"Nenhum arquivo de código fora da alteração depende dos {changed.Count} arquivo(s) alterado(s), segundo o índice (um arquivo que o índice não conhece também aparece sem dependentes).",
                DependencyImpact.Criteria, [], true);

        var dependents = outside.Select(item => item.Path).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var affected = outside.Select(item => item.Changed).Distinct(StringComparer.Ordinal).Count();
        var shown = string.Join(", ", dependents.Take(MaxShown));
        var more = dependents.Count > MaxShown ? $" e mais {dependents.Count - MaxShown}" : "";
        var reason = dependents.Count == 0
            ? "O índice tem dependentes demais em algum arquivo alterado e mostra só os primeiros: confira quem o usa."
            : $"{dependents.Count} arquivo(s) fora da alteração dependem de {affected} arquivo(s) alterado(s) ({shown}{more}){(cut ? "; o índice cortou a lista de algum deles" : "")}. O mapa mostra a relação, não se ela quebra: confira.";
        return new JudgeResult(JudgeIds.Dependency, DependencyImpact.Name, ReviewVerdicts.ApprovedWithWarnings, reason, DependencyImpact.Criteria, [], true);
    }

    /// <summary>O mesmo mapa antigo como o impacto que o juiz novo lê: cada dependente direto forte, e o corte do índice como o ponto cego que o motor emite.</summary>
    public static ImpactReport AsImpact(IReadOnlyCollection<string> changed, IReadOnlyDictionary<string, MapDependents> map)
    {
        var dependents = map.Where(pair => changed.Contains(pair.Key))
            .SelectMany(pair => pair.Value.Items.Select(item => ReviewImpacts.Dependent(item.Path, pair.Key, kind: item.Kind))).ToList();
        var spots = map.Where(pair => changed.Contains(pair.Key) && pair.Value.Cut)
            .Select(pair => ReviewImpacts.Spot(BlindSpotKinds.DependentsCut, "O índice mostra só os primeiros 200 dependentes deste arquivo: há mais.", pair.Key));
        return ReviewImpacts.Report([.. changed], dependents, spots: spots, depth: 1);
    }
}
