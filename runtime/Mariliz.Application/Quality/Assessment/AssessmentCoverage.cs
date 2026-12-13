namespace Mariliz.Application.Quality.Assessment;

/// <summary>O que o último resultado diz de um item do mapa. Vale o pior entre os cenários que o percorrem.</summary>
public static class CoverageResults
{
    public const string None = "none";

    // Do pior para o melhor.
    private static readonly string[] Order = [ScenarioStates.Failed, ScenarioStates.Blocked, ScenarioStates.Inconclusive, ScenarioStates.NotRun, ScenarioStates.Passed];

    public static string Worst(IEnumerable<string> states)
    {
        var list = states.ToList();
        foreach (var state in Order) if (list.Contains(state)) return state;
        return None;
    }
}

/// <summary>Uma tela ou um endpoint do mapa com os três sinais de risco, lado a lado. Não há nota que os some.</summary>
/// <param name="Changes">Quantas vezes o arquivo que declara o item mudou no histórico do git; nulo quando o git não foi lido.</param>
/// <param name="HasScenario">Algum cenário do plano percorre o item.</param>
/// <param name="LastResult">O pior resultado, na última execução do plano, entre os cenários que o percorrem; <c>none</c> sem cenário ou sem resultado.</param>
/// <param name="Covered">Algum cenário que passou na última execução percorre o item: é isto que a cobertura conta.</param>
public sealed record CoverageItem(SurfaceRef Item, int? Changes, bool HasScenario, string LastResult, bool Covered, IReadOnlyList<string> ScenarioIds);

/// <param name="Total">Telas ou endpoints do mapa com caminho conhecido: o denominador.</param>
/// <param name="WithScenario">Os que algum cenário do plano percorre, tenha ele passado ou não.</param>
/// <param name="Covered">Os que algum cenário que passou percorre: o numerador.</param>
/// <param name="OutOfCalculation">Itens do código cujo caminho é montado em execução ou é curinga: ficam fora da conta, e a tela diz quantos são.</param>
public sealed record CoverageSummary(int Total, int WithScenario, int Covered, int Pages, int PagesCovered, int Endpoints, int EndpointsCovered, int OutOfCalculation)
{
    public double? Rate => Total == 0 ? null : (double)Covered / Total;
}

/// <summary>
/// Cobertura do mapa (QD-13): a fração das telas e dos endpoints que o código declara e que ao menos um cenário que passou percorre. É a
/// cobertura do <b>mapa</b>, e não do sistema: o que o mapa não leu (rota montada em execução, rota de outra camada) não está na conta.
/// O risco são três sinais por item e nenhuma nota: quantas vezes o arquivo mudou, se há cenário, se o último resultado falhou.
/// </summary>
public static class CoverageCalculator
{
    public const string Formula = "cobertura do mapa = telas e endpoints do mapa percorridos por ao menos um cenário que passou na última execução ÷ telas e endpoints do mapa com caminho conhecido";

    // Quem o motor mostra primeiro: a lista mostra quem pede atenção sem somar sinais. O desempate é sempre o próprio sinal, nunca um peso.
    public const int MaxItems = 200;

    /// <param name="results">Estado de cada cenário na última execução; vazio quando o plano de agora não é o que rodou.</param>
    /// <param name="changes">Mudanças por arquivo (sem diferenciar a caixa); nulo quando o git não foi lido.</param>
    public static (CoverageSummary Summary, IReadOnlyList<CoverageItem> Items) Calculate(
        IReadOnlyList<SurfaceItem> items, AssessmentPlan? plan, IReadOnlyDictionary<string, string> results, IReadOnlyDictionary<string, int>? changes)
    {
        var code = items.Where(item => item.Origin == SurfaceOrigins.Code && item.Kind is SurfaceKinds.Page or SurfaceKinds.Endpoint).ToList();
        var inside = code.Where(item => item.Path is { } path && path != "/*" && path != "*").ToList();
        var targets = (plan?.Scenarios ?? []).Select(scenario => (scenario.Id, Targets: RegressionSelector.TargetsOf(scenario))).ToList();

        var rows = new List<CoverageItem>();
        foreach (var item in inside)
        {
            var reference = new SurfaceRef(item.Kind, item.Path, item.Method, item.File ?? "", item.Line);
            var ids = targets.Where(entry => entry.Targets.Any(target => RegressionSelector.Matches(reference, target))).Select(entry => entry.Id).ToList();
            var states = ids.Where(results.ContainsKey).Select(id => results[id]).ToList();
            var changed = changes is null || item.File is null ? (int?)null : changes.GetValueOrDefault(Key(item.File), 0);
            rows.Add(new CoverageItem(reference, changed, ids.Count > 0, CoverageResults.Worst(states), states.Contains(ScenarioStates.Passed), ids));
        }

        var summary = new CoverageSummary(
            rows.Count, rows.Count(row => row.HasScenario), rows.Count(row => row.Covered),
            rows.Count(row => row.Item.Kind == SurfaceKinds.Page), rows.Count(row => row.Item.Kind == SurfaceKinds.Page && row.Covered),
            rows.Count(row => row.Item.Kind == SurfaceKinds.Endpoint), rows.Count(row => row.Item.Kind == SurfaceKinds.Endpoint && row.Covered),
            code.Count - inside.Count);
        return (summary, [.. Ordered(rows).Take(MaxItems)]);
    }

    // Último resultado falhou primeiro, depois quem não tem cenário, depois quem mais mudou. Cada critério é um sinal, não uma nota.
    private static IEnumerable<CoverageItem> Ordered(IEnumerable<CoverageItem> rows) => rows
        .OrderBy(row => row.LastResult == ScenarioStates.Failed ? 0 : 1)
        .ThenBy(row => row.HasScenario ? 1 : 0)
        .ThenByDescending(row => row.Changes ?? 0)
        .ThenBy(row => row.Item.Path, StringComparer.OrdinalIgnoreCase)
        .ThenBy(row => row.Item.Method, StringComparer.OrdinalIgnoreCase);

    public static string Key(string file) => file.Replace('\\', '/').TrimStart('/').ToLowerInvariant();

    /// <summary>A execução terminou e o plano gravado é o que rodou. Um plano que mudou depois não tem como ler o resultado de antes.</summary>
    public static bool ResultsMatch(ExecutionRecord? execution, StoredPlan? plan) =>
        execution is { State: not ExecutionStates.Running } && plan is not null && string.Equals(plan.Hash, execution.PlanHash, StringComparison.Ordinal);

    public static IReadOnlyDictionary<string, string> ResultsOf(ExecutionRecord? execution, StoredPlan? plan) =>
        ResultsMatch(execution, plan)
            ? execution!.Scenarios.ToDictionary(scenario => scenario.ScenarioId, scenario => scenario.State, StringComparer.Ordinal)
            : new Dictionary<string, string>(StringComparer.Ordinal);
}
