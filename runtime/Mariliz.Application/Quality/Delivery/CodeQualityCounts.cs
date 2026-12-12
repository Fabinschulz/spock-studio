namespace Mariliz.Application.Quality.Delivery;

/// <summary>
/// Qualidade do código como o motor a mede: contagem dos achados QR-* da revisão por regra, gravidade e confiança, em aberto e resolvidos
/// pelas decisões da pessoa. Não há nota nem "Quality Score": o painel da revisão recusa um número que pareceria aprovação
/// (docs/quality/PAINEL_DA_REVISAO.md §3), e este indicador segue a mesma regra.
/// </summary>
internal static class CodeQualityCounts
{
    public const string Method =
        "code-quality/1: contagem dos achados da revisão por regra, por gravidade e por confiança, separando os em aberto dos resolvidos "
        + "(resolvido = descartado como falso positivo ou risco aceito pela pessoa, a mesma regra do motor). Sem nota, sem média, sem Quality Score.";

    private static readonly string[] Limitations =
    [
        "Os detectores olham padrões nas linhas adicionadas; não seguem o fluxo dos dados nem leem código fora do diff.",
        "Zero achados é ausência do que as regras procuram, não prova de que o código é bom.",
        "A contagem vale para a revisão citada nas fontes; o código pode ter mudado depois (veja o frescor)."
    ];

    public static CodeQualityIndicator Evaluate(DeliveryInputs inputs)
    {
        var view = inputs.View;
        var review = view.Review;
        var resolved = view.Decisions.Where(decision => FindingDecisions.Resolves(decision.Decision)).Select(decision => decision.FindingId).ToHashSet(StringComparer.Ordinal);
        var open = review.Findings.Where(finding => !resolved.Contains(finding.Id)).ToList();

        static List<CountedItem> Count(IEnumerable<ReviewFinding> findings, Func<ReviewFinding, string> key) =>
            [.. findings.GroupBy(key).Select(group => new CountedItem(group.Key, group.Count())).OrderBy(item => item.Key, StringComparer.Ordinal)];

        var bySeverity = review.Findings.GroupBy(finding => finding.Severity).Select(group => new CountedItem(group.Key, group.Count()))
            .OrderByDescending(item => QualitySeverities.Rank(item.Key)).ThenBy(item => item.Key, StringComparer.Ordinal).ToList();
        var judges = review.Judges.OrderBy(judge => judge.Id, StringComparer.Ordinal).Select(judge => new JudgeStatus(judge.Id, judge.Verdict, judge.Deterministic)).ToList();

        var evidence = open.Where(finding => QualitySeverities.Rank(finding.Severity) >= QualitySeverities.Rank(QualitySeverities.High))
            .OrderBy(finding => finding.Id, StringComparer.Ordinal)
            .Select(finding => new IndicatorEvidence("finding", finding.Id, finding.Path, finding.StartLine, $"{finding.RuleId} ({finding.Severity}, {finding.Confidence}) em aberto.")).ToList();
        IndicatorSource[] sources = [new("review", review.Id, review.TreeId), new("decisions", review.Id, DeliveryHash.Of(string.Join('\n', view.Decisions.Select(decision => $"{decision.FindingId}:{decision.Decision}").Order(StringComparer.Ordinal))))];

        return new(IndicatorIds.Code, "Qualidade do código", IndicatorStates.Measured, null, Method, sources, evidence, Limitations,
            review.Findings.Count, open.Count, review.Findings.Count - open.Count, Count(review.Findings, finding => finding.RuleId), bySeverity,
            Count(review.Findings, finding => finding.Confidence), judges);
    }
}
