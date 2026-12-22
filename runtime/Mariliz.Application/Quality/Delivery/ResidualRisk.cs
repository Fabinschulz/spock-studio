using Mariliz.Application.Quality.Rules;

namespace Mariliz.Application.Quality.Delivery;

/// <summary>
/// Risco residual: a lista explícita do que continua em aberto ou sem prova. É uma lista, não um número: cada entrada diz o que é e onde
/// olhar, e a ordem é fixa (por tipo e depois por referência), para dois resultados com os mesmos insumos serem iguais.
/// </summary>
internal static class ResidualRisk
{
    public const string Method =
        "residual-risk/2: lista com uma entrada para cada (1) achado bloqueante em aberto, (2) achado que pede conferência em aberto, (3) critério sem evidência, "
        + "(4) juiz da revisão que não rodou, (5) arquivo em escopo extra, (6) revisão que não vale para a pasta de agora, (7) testes não observados ou que falharam, "
        + "(8) indicador não mensurável e (9) dependentes de código fora da alteração que o mapa não liga a nenhum teste, numa só entrada, lida do impacto que a revisão gravou "
        + "(fato do mapa: informa e não reprova). Ordem: tipo na sequência acima, depois referência. Sem pontuação.";

    private static readonly string[] Kinds =
    [
        RiskKinds.OpenBlockingFinding, RiskKinds.OpenNeedsCheckFinding, RiskKinds.CriterionWithoutEvidence, RiskKinds.JudgeNotRun, RiskKinds.ExtraScope,
        RiskKinds.ReviewNotFresh, RiskKinds.TestsFailed, RiskKinds.TestsNotObserved, RiskKinds.IndicatorNotMeasurable,
        RiskKinds.DependentsWithoutTest
    ];

    private static readonly string[] Limitations =
    [
        "A lista cobre só o que o Spock sabe medir: o que ele não olha (comportamento em produção, fluxo dos dados, desempenho) não aparece e não está em risco zero.",
        "Uma lista vazia não é aprovação: veja também os indicadores não mensuráveis e a confiança da avaliação."
    ];

    public static ResidualRiskIndicator Evaluate(DeliveryInputs inputs, CoverageIndicator coverage, PlanIndicator plan, TestIndicator tests)
    {
        var view = inputs.View;
        var review = view.Review;
        var resolved = view.Decisions.Where(decision => FindingDecisions.Resolves(decision.Decision)).Select(decision => decision.FindingId).ToHashSet(StringComparer.Ordinal);
        var items = new List<RiskItem>();

        foreach (var finding in review.Findings.Where(finding => !resolved.Contains(finding.Id)))
        {
            var where = finding.StartLine is { } line ? $"{finding.Path}:{line}" : finding.Path;
            if (ReviewJudges.IsBlocking(finding)) items.Add(new(RiskKinds.OpenBlockingFinding, finding.Id, $"{finding.RuleId}: {finding.Title} ({where})."));
            else if (RuleCatalog.ModeOf(finding) == RuleModes.Warning) items.Add(new(RiskKinds.OpenNeedsCheckFinding, finding.Id, $"{finding.RuleId}: {finding.Title} ({where})."));
        }
        foreach (var criterion in coverage.Items.Where(item => !item.Covered))
            items.Add(new(RiskKinds.CriterionWithoutEvidence, criterion.Id, Clip(criterion.Text)));
        foreach (var judge in review.Judges.Where(judge => judge.Id != JudgeIds.Final && judge.Verdict == ReviewVerdicts.NotRun))
            items.Add(new(RiskKinds.JudgeNotRun, judge.Id, Clip($"{judge.Name}: {judge.Reason}")));
        foreach (var path in plan.ExtraScope)
            items.Add(new(RiskKinds.ExtraScope, path, "Arquivo alterado que nenhum passo do plano cobre."));
        if (inputs.Freshness is DeliveryFreshnessValues.Stale or DeliveryFreshnessValues.Unknown)
            items.Add(new(RiskKinds.ReviewNotFresh, review.Id, inputs.Freshness == DeliveryFreshnessValues.Stale
                ? "A pasta de trabalho mudou depois da revisão: o que ela apurou não vale para o código de agora."
                : "Não deu para saber se a pasta de trabalho mudou depois da revisão."));
        if (tests.Execution == TestExecutionStates.Failed) items.Add(new(RiskKinds.TestsFailed, IndicatorIds.Tests, "Uma verificação de testes concluída falhou."));
        else if (tests.Execution == TestExecutionStates.NotObserved) items.Add(new(RiskKinds.TestsNotObserved, IndicatorIds.Tests, "Nenhuma execução de testes foi observada (tests_not_observed)."));
        foreach (Indicator indicator in new Indicator[] { coverage, plan, tests }.Where(indicator => indicator.State == IndicatorStates.NotMeasurable))
            items.Add(new(RiskKinds.IndicatorNotMeasurable, indicator.Id, Clip(indicator.Reason ?? "Não mensurável.")));

        // Só informa: nenhum gate lê esta entrada, e o impacto que o mapa não respondeu já aparece como juiz que não rodou.
        if (review.Impact is { State: ReviewImpactStates.Read, WithoutTest: > 0 } impact)
            items.Add(new(RiskKinds.DependentsWithoutTest, "impact", Clip(
                $"{impact.WithoutTest} dependente(s) fora da alteração sem teste direto no mapa: {string.Join(", ", impact.WithoutTestPaths.Take(3))}{(impact.WithoutTest > 3 ? $" e mais {impact.WithoutTest - 3}" : "")}. É fato do mapa, não reprovação.")));

        var ordered = items.OrderBy(item => Array.IndexOf(Kinds, item.Kind)).ThenBy(item => item.Ref, StringComparer.Ordinal).ToList();
        var byKind = Kinds.Select(kind => new CountedItem(kind, ordered.Count(item => item.Kind == kind))).Where(item => item.Count > 0).ToList();
        IndicatorSource[] sources = [new("review", review.Id, review.TreeId)];
        return new(IndicatorIds.Risk, "Risco residual", IndicatorStates.Measured, null, Method, sources, [], Limitations, ordered.Count, byKind, ordered);
    }

    private static string Clip(string text) => text.Length <= 160 ? text : text[..157] + "...";
}

// Os valores de frescor são os de spock_delivery_check; aqui só os nomes, para a avaliação não depender da camada do MCP.
public static class DeliveryFreshnessValues
{
    public const string Fresh = "fresh";
    public const string Stale = "stale";
    public const string Unknown = "unknown";
    public const string NotApplicable = "not_applicable";
}
