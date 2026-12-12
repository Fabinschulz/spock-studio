namespace Mariliz.Application.Quality.Delivery;

/// <summary>
/// Quanto esta avaliação merece ser levada a sério, em três níveis e com a regra escrita. Não é a confiança de que a entrega está
/// certa: é a confiança de que o que ela diz foi medido com insumos suficientes, atuais e de boa origem.
/// </summary>
internal static class EvaluationConfidence
{
    public const string Method =
        "evaluation-confidence/1: nível inicial pelo número de indicadores mensuráveis entre cobertura, aderência ao plano, qualidade dos testes e qualidade do código "
        + "(4 = alta, 3 = média, 2 ou menos = baixa). Depois, em ordem: revisão desatualizada (stale) força 'baixa'; frescor desconhecido baixa um nível; "
        + "critérios inferidos do texto do item (e a cobertura foi calculada com eles) baixam um nível. Nunca sobe além do nível inicial.";

    private static readonly string[] Limitations =
    [
        "É uma estimativa derivada de regras, sem precisão estatística: não foi calibrada contra tarefas reais.",
        "Confiança alta quer dizer insumos suficientes, não que a entrega esteja correta."
    ];

    public static ConfidenceIndicator Evaluate(DeliveryInputs inputs, CoverageIndicator coverage, PlanIndicator plan, TestIndicator tests, CodeQualityIndicator code)
    {
        Indicator[] measured = [coverage, plan, tests, code];
        var count = measured.Count(indicator => indicator.State == IndicatorStates.Measured);
        var rank = count >= 4 ? 2 : count == 3 ? 1 : 0;
        var factors = new List<ConfidenceFactor>
        {
            new("measurable-indicators", "base", $"{count} de {measured.Length} indicadores mensuráveis: nível inicial '{Name(rank)}'.")
        };

        var level = rank;
        if (inputs.Freshness == DeliveryFreshnessValues.Stale)
        {
            level = 0;
            factors.Add(new("review-freshness", "forces-low", "A pasta de trabalho mudou depois da revisão: nada do que ela apurou vale para o código de agora."));
        }
        else if (inputs.Freshness == DeliveryFreshnessValues.Unknown)
        {
            level = Math.Max(0, level - 1);
            factors.Add(new("review-freshness", "lowers-one", "Não deu para saber se a pasta de trabalho mudou depois da revisão."));
        }
        else factors.Add(new("review-freshness", "none", inputs.Freshness == DeliveryFreshnessValues.Fresh ? "A pasta de trabalho é a que a revisão leu." : "A revisão é de ramo ou de commit: não se compara com a pasta de agora."));

        if (coverage.State == IndicatorStates.Measured && coverage.CriteriaOrigin == CriteriaOrigins.Inferred)
        {
            level = Math.Max(0, level - 1);
            factors.Add(new("criteria-origin", "lowers-one", "Os critérios foram inferidos do texto do item, não informados: podem estar mal recortados."));
        }
        else if (coverage.State == IndicatorStates.Measured)
            factors.Add(new("criteria-origin", "none", "Os critérios foram informados ou conferidos por uma pessoa."));

        IndicatorSource[] sources = [new("indicators", DeliveryContract.MethodVersion, DeliveryHash.Of(string.Join('|', measured.Select(indicator => $"{indicator.Id}:{indicator.State}"))))];
        return new(IndicatorIds.Confidence, "Confiança da avaliação", IndicatorStates.Measured, null, Method, sources, [], Limitations, Name(level), count, measured.Length, factors);
    }

    private static string Name(int rank) => rank switch { 2 => ConfidenceLevels.High, 1 => ConfidenceLevels.Medium, _ => ConfidenceLevels.Low };
}

internal static class SemanticSimilarity
{
    public const string Method = "semantic-similarity/1: não implementado.";

    public static SimilarityIndicator Evaluate() => new(IndicatorIds.Similarity, "Similaridade semântica", IndicatorStates.NotImplemented,
        "O produto não tem índice vetorial: a decisão registrada foi não construir o vetor (PB-8), porque o ganho medido não se separou do acaso. Sem vetor, não há similaridade entre o critério e a alteração; usar texto parecido como se fosse similaridade seria inventar o número.",
        Method, [], [], ["Reabre se o produto passar a ter um índice vetorial e uma medição que o justifique."]);
}
