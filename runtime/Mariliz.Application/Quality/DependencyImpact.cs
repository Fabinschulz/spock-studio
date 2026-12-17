using Mariliz.Application.Context;

namespace Mariliz.Application.Quality;

/// <summary>
/// O juiz de dependências entre componentes: lê do mapa estrutural do índice quem importa ou usa os arquivos alterados e aponta os que
/// ficaram fora da alteração. O mapa mostra a relação entre arquivos, não se ela quebra, então o juiz nunca reprova e só pede conferência.
/// Os motivos de não rodar são um conjunto fechado: cada um nomeia a causa que o código observou.
/// </summary>
internal static class DependencyImpact
{
    public const string Name = "Dependências entre componentes";
    public const int MaxShown = 3;

    public static readonly string[] Criteria =
        ["Os arquivos que importam ou usam o que mudou foram identificados no mapa do índice, e os que ficaram fora da alteração estão listados para conferência."];

    public static class NotRunReasons
    {
        public const string NoMapInSession = "Esta sessão do motor não tem o mapa estrutural do índice: não há como saber quem usa o que mudou.";
        public const string NothingToLook = "Nenhum arquivo de código alterado para procurar quem depende dele.";
        public const string MapUnavailable = "O mapa do índice não respondeu (o projeto ainda não foi indexado ou o motor de IA está fora do ar): sem ele, não há como saber quem usa o que mudou.";
        public const string CommitReview = "O índice descreve a pasta de trabalho de hoje, não o commit revisado: o juiz de dependências não roda na revisão de commit.";
    }

    public static IReadOnlyList<string> NotRunReasonsAll { get; } =
        [NotRunReasons.NoMapInSession, NotRunReasons.NothingToLook, NotRunReasons.MapUnavailable, NotRunReasons.CommitReview];

    public static JudgeResult NotRun(string reason) => new(JudgeIds.Dependency, Name, ReviewVerdicts.NotRun, reason, Criteria, [], true);

    public static JudgeResult Judge(IReadOnlyCollection<string> changed, IReadOnlyDictionary<string, MapDependents> map, IReadOnlySet<string> inChange)
    {
        // Teste que depende do arquivo é o esperado; o que pede conferência é código de produção fora da alteração.
        var outside = map.Where(pair => changed.Contains(pair.Key))
            .SelectMany(pair => pair.Value.Items.Where(item => item.Kind != MapKinds.Tests && !inChange.Contains(item.Path)).Select(item => (Changed: pair.Key, item.Path)))
            .ToList();
        var cut = map.Any(pair => changed.Contains(pair.Key) && pair.Value.Cut);
        if (outside.Count == 0 && !cut)
            return new JudgeResult(JudgeIds.Dependency, Name, ReviewVerdicts.Approved,
                $"Nenhum arquivo de código fora da alteração depende dos {changed.Count} arquivo(s) alterado(s), segundo o índice (um arquivo que o índice não conhece também aparece sem dependentes).",
                Criteria, [], true);

        var dependents = outside.Select(item => item.Path).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var affected = outside.Select(item => item.Changed).Distinct(StringComparer.Ordinal).Count();
        var shown = string.Join(", ", dependents.Take(MaxShown));
        var more = dependents.Count > MaxShown ? $" e mais {dependents.Count - MaxShown}" : "";
        var reason = dependents.Count == 0
            ? "O índice tem dependentes demais em algum arquivo alterado e mostra só os primeiros: confira quem o usa."
            : $"{dependents.Count} arquivo(s) fora da alteração dependem de {affected} arquivo(s) alterado(s) ({shown}{more}){(cut ? "; o índice cortou a lista de algum deles" : "")}. O mapa mostra a relação, não se ela quebra: confira.";
        return new JudgeResult(JudgeIds.Dependency, Name, ReviewVerdicts.ApprovedWithWarnings, reason, Criteria, [], true);
    }
}
