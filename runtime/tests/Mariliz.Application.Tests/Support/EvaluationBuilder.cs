using Mariliz.Application.Quality.Delivery;

namespace Mariliz.Application.Tests.Support;

// Uma avaliação de entrega (EP-6) montada à mão, com o dado que cada regra de causa da análise crítica precisa. Os testes que usam o motor de verdade
// (git, revisão, indicadores) não passam por aqui.
internal static class EvaluationBuilder
{
    private static IReadOnlyList<IndicatorSource> None => [];

    public static DeliveryEvaluation Make(
        IReadOnlyList<RiskItem>? risks = null, string criteria = CriteriaOrigins.Informed, bool planMeasured = true, IReadOnlyList<PlanStepResult>? steps = null,
        IReadOnlyList<string>? withoutTest = null, string gates = "needs_input", string reviewId = "rev-000000000001")
    {
        var coverage = new CoverageIndicator(IndicatorIds.Coverage, "Cobertura", IndicatorStates.Measured, null, "m", None, [], [], 2, 1, 0.5, criteria, []);
        var plan = new PlanIndicator(IndicatorIds.Plan, "Plano", planMeasured ? IndicatorStates.Measured : IndicatorStates.NotMeasurable, planMeasured ? null : "O plano não declara arquivos.", "m", None, [], [],
            steps?.Count ?? 0, steps?.Count ?? 0, 0, 0, steps ?? [], [], []);
        var tests = new TestIndicator(IndicatorIds.Tests, "Testes", IndicatorStates.Measured, null, "m", None, [], [], TestExecutionStates.Passed, [], 1, 0, 0, withoutTest ?? [], 0, [], []);
        var code = new CodeQualityIndicator(IndicatorIds.Code, "Código", IndicatorStates.Measured, null, "m", None, [], [], 0, 0, 0, [], [], [], []);
        var risk = new ResidualRiskIndicator(IndicatorIds.Risk, "Risco", IndicatorStates.Measured, null, "m", None, [], [], risks?.Count ?? 0, [], risks ?? []);
        var confidence = new ConfidenceIndicator(IndicatorIds.Confidence, "Confiança", IndicatorStates.Measured, null, "m", None, [], [], "medium", 5, 6, []);
        var similarity = new SimilarityIndicator(IndicatorIds.Similarity, "Similaridade", IndicatorStates.NotImplemented, null, "m", None, [], []);
        return new DeliveryEvaluation(DeliveryContract.Version, DeliveryContract.MethodVersion, reviewId, DeliveryFreshnessValues.Fresh, new string('c', 64),
            new DeliveryIndicators(coverage, plan, tests, code, risk, confidence, similarity), new DeliveryGateReport(gates, gates == "blocked", [], [], "default"), [], []);
    }
}
