using System.Text;
using Mariliz.Application.Context;

namespace Mariliz.Application.Quality;

/// <summary>
/// O juiz de dependências entre componentes: lê o impacto do motor (<see cref="ReviewImpactReader"/>) dos arquivos alterados e aponta os que dependem
/// deles e ficaram fora da alteração, com a distância e a força do caminho, os pontos cegos e o que os tetos cortaram. O mapa mostra a relação entre
/// arquivos, não se ela quebra, então o juiz nunca reprova e só pede conferência. Diz também, como fato do mapa (<see cref="DependentTests"/>), quais desses
/// dependentes não têm teste direto: o veredito é o mesmo com ou sem essa frase (DD-PBI-13). Puro sobre o impacto que recebe: quem pergunta ao motor e o que
/// fazer quando ele não responde são da borda. Os motivos de não rodar são um conjunto fechado: cada um nomeia a causa que o código observou.
/// </summary>
internal static class DependencyImpact
{
    public const string Name = "Dependências entre componentes";
    public const int MaxShown = 3;
    private const int MaxBlindSpotKinds = 8;

    public static readonly string[] Criteria =
        ["Os arquivos que importam ou usam o que mudou foram identificados no mapa do índice, e os que ficaram fora da alteração estão listados para conferência.",
         "Dos que ficaram fora da alteração, o relatório diz quais o mapa não liga a nenhum teste, como fato do mapa e sem mudar o veredito."];

    public static class NotRunReasons
    {
        public const string NoMapInSession = "Esta sessão do motor não tem o mapa estrutural do índice: não há como saber quem usa o que mudou.";
        public const string NothingToLook = "Nenhum arquivo de código alterado para procurar quem depende dele.";
        public const string MapUnavailable = "O mapa do índice não respondeu (o projeto ainda não foi indexado ou o motor de IA está fora do ar): sem ele, não há como saber quem usa o que mudou.";
    }

    public static IReadOnlyList<string> NotRunReasonsAll { get; } = [NotRunReasons.NoMapInSession, NotRunReasons.NothingToLook, NotRunReasons.MapUnavailable];

    /// <summary>Na revisão de commit o mapa é o da pasta de trabalho de hoje, não o do commit: o resumo diz isso, porque muda o que "depende" quer dizer.</summary>
    public const string CommitNote = "O índice descreve a pasta de trabalho de hoje, não o commit revisado: o impacto mostra quem depende desses arquivos hoje, e um arquivo do commit que mudou ou sumiu depois pode estar fora do mapa.";

    public static JudgeResult NotRun(string reason) => new(JudgeIds.Dependency, Name, ReviewVerdicts.NotRun, reason, Criteria, [], true);

    public static JudgeResult Judge(ImpactReport impact, IReadOnlyCollection<string> changed, IReadOnlySet<string> inChange)
    {
        // Teste que depende do arquivo é o esperado; o que pede conferência é código de produção fora da alteração.
        var outside = DependentTests.Outside(impact, inChange);
        var indexCut = impact.Reach.BlindSpots.Any(spot => spot.Kind == BlindSpotKinds.DependentsCut);
        var cut = indexCut || impact.Reach.Cut.Omitted > 0;
        if (outside.Count == 0 && !cut)
            return new JudgeResult(JudgeIds.Dependency, Name, ReviewVerdicts.Approved,
                $"Nenhum arquivo de código fora da alteração depende dos {changed.Count} arquivo(s) alterado(s), segundo o índice (um arquivo que o índice não conhece também aparece sem dependentes).",
                Criteria, [], true);

        // Já vem do mais perto e firme ao mais longe e fraco, como o corte de texto da revisão: os três citados são os que mais provavelmente quebram.
        var dependents = outside.Select(item => item.Path).Distinct(StringComparer.Ordinal).ToList();
        var affected = outside.Select(Seed).Distinct(StringComparer.Ordinal).Count();
        var shown = string.Join(", ", dependents.Take(MaxShown));
        var more = dependents.Count > MaxShown ? $" e mais {dependents.Count - MaxShown}" : "";
        var reason = dependents.Count == 0
            ? $"{(indexCut ? "O índice" : "O mapa")} tem dependentes demais em algum arquivo alterado e mostra só os primeiros: confira quem o usa."
            : $"{dependents.Count} arquivo(s) fora da alteração dependem de {affected} arquivo(s) alterado(s) ({shown}{more}){(cut ? $"; {(indexCut ? "o índice" : "o mapa")} cortou a lista de algum deles" : "")}. O mapa mostra a relação, não se ela quebra: confira.{Spread(outside)}{Tests(impact, outside, cut)}";
        return new JudgeResult(JudgeIds.Dependency, Name, ReviewVerdicts.ApprovedWithWarnings, reason, Criteria, [], true);
    }

    /// <summary>
    /// O que a revisão diz além do veredito: o limite do mapa, os pontos cegos desta análise, o que os tetos cortaram, o que mudou depois da indexação
    /// e o que ficou de fora das regras de conhecimento. Sai em toda revisão em que o juiz rodou, mesmo sem dependente: sem isso "nenhum dependente"
    /// pareceria "ninguém usa".
    /// </summary>
    public static IReadOnlyList<string> Limitations(ImpactReport impact)
    {
        var notes = new List<string>
        {
            "O juiz de dependências lê o mapa do que foi indexado (quem importa, usa ou testa cada arquivo): um dependente novo ainda não indexado não aparece, e contratos, eventos e serviços entre repositórios não estão no mapa."
        };
        if (BlindSpotSummary(impact.Reach.BlindSpots) is { Length: > 0 } spots) notes.Add($"Pontos cegos do mapa neste diff: {spots}.");
        if (impact.Reach.Cut.Omitted > 0)
            notes.Add($"A travessia (até {impact.Reach.Depth} saltos) viu {impact.Reach.Cut.Omitted} arquivo(s) a mais e não os mostrou pelos tetos; saem primeiro os de menor força, com vagas guardadas para testes.");
        if (impact.Reach.Stale.Files.Count > 0)
            notes.Add($"{impact.Reach.Stale.Files.Count} arquivo(s) do caminho mudaram depois da indexação: a relação que o mapa tem deles pode estar velha.");
        if (impact.Withheld > 0)
            notes.Add($"{impact.Withheld} arquivo(s) ligados pelo mapa não são citados: saíram das regras de conhecimento do projeto ou não existem mais.");
        if (impact.Dependents.Any(item => item.Kind != MapKinds.Tests))
            notes.Add("Teste direto, aqui, é o arquivo que o mapa liga ao dependente pela convenção de teste: um teste que só importa o arquivo, sem a convenção, não aparece, e \"sem teste direto\" é o que o mapa mostra, não prova de que ninguém o testa. Não reprova.");
        return notes;
    }

    private static int Distance(ImpactDependent item) => DependentTests.Distance(item);

    // O fato sobre testes, depois do aviso de sempre: quem o mapa não liga a um teste, e o que a travessia não deixou conferir.
    private static string Tests(ImpactReport impact, IReadOnlyList<ImpactDependent> outside, bool cut)
    {
        var states = DependentTests.Classify(impact, outside);
        var without = states.Where(item => item.State == DependentTestStates.None).Select(item => item.Dependent.Path).ToList();
        var checkedCount = states.Count(item => item.State != DependentTestStates.NotVerifiable);
        var notVerifiable = states.Count - checkedCount;
        var text = new StringBuilder();
        if (without.Count > 0)
            text.Append($" Sem teste direto no mapa: {string.Join(", ", without.Take(MaxShown))}{(without.Count > MaxShown ? $" e mais {without.Count - MaxShown}" : "")} (de {checkedCount} conferido(s)).");
        else if (checkedCount > 0)
            text.Append($" Os {checkedCount} dependente(s) conferido(s) têm teste direto no mapa.");
        if (notVerifiable > 0)
            text.Append($" {notVerifiable} no último salto ({impact.Reach.Depth}) não foram conferidos: o teste deles ficaria além do alcance.");
        if (without.Count > 0 && cut) text.Append(" A travessia foi cortada: um teste que não apareceu pode existir.");
        return text.ToString();
    }

    // O arquivo alterado de onde o dependente veio: o primeiro da rota.
    private static string Seed(ImpactDependent item) => item.Way is { Route.Count: > 0 } way ? way.Route[0] : item.Path;

    // Só quando há algo além do dependente direto e firme, que é o que a frase de sempre já diz.
    private static string Spread(IReadOnlyList<ImpactDependent> outside)
    {
        if (outside.All(item => Distance(item) == 1 && item.Way?.Strength == ImpactStrength.Strong)) return "";
        var steps = outside.GroupBy(Distance).OrderBy(group => group.Key).Select(group =>
            $"{group.Count()} a {group.Key} {(group.Key == 1 ? "salto" : "saltos")} ({string.Join(", ", ImpactStrength.All
                .Select(strength => (strength, count: group.Count(item => (item.Way?.Strength ?? ImpactStrength.Possible) == strength))).Where(part => part.count > 0)
                .Select(part => $"{part.count} {part.strength}"))})");
        return $" Por distância e força: {string.Join("; ", steps)}.";
    }

    // O tipo de cada ponto cego e onde vale (arquivos contados, linguagens ditas); a frase de aproximação já abre a explicação do juiz.
    internal static string BlindSpotSummary(IReadOnlyList<ReachBlindSpot> spots)
    {
        var groups = spots.Where(spot => spot.Kind != BlindSpotKinds.Approximation).GroupBy(spot => spot.Kind).ToList();
        var parts = groups.Take(MaxBlindSpotKinds).Select(group =>
        {
            var wheres = group.Select(spot => spot.Where).Where(where => where is { Length: > 0 }).Distinct(StringComparer.Ordinal).ToList();
            if (wheres.Count == 0) return group.Key;
            return BlindSpotKinds.PerFile.Contains(group.Key) ? $"{group.Key} ({wheres.Count} arquivo(s))" : $"{group.Key} ({string.Join(", ", wheres)})";
        }).ToList();
        return string.Join(", ", parts) + (groups.Count > MaxBlindSpotKinds ? $" e mais {groups.Count - MaxBlindSpotKinds}" : "");
    }
}
