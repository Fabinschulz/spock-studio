namespace Mariliz.Application.Quality.Delivery;

/// <summary>Um insumo que o indicador leu: o tipo, o id (ou a origem) e o hash do conteúdo, para dois resultados se compararem pelas mesmas fontes.</summary>
public sealed record IndicatorSource(string Kind, string Id, string? Hash);

/// <summary>Onde olhar para conferir. Nunca traz o trecho de código: só o arquivo e a linha, que o motor já provou existirem.</summary>
public sealed record IndicatorEvidence(string Kind, string Ref, string? Path, int? Line, string Note);

public sealed record CountedItem(string Key, int Count);

/// <summary>
/// O que todo indicador carrega: o estado, o método (a fórmula ou a regra, em texto estável, com versão), as fontes, as evidências e o
/// que ele não alcança. Um indicador não mensurável diz por quê em <paramref name="Reason"/>, e nunca é um número zero.
/// </summary>
public abstract record Indicator(
    string Id,
    string Name,
    string State,
    string? Reason,
    string Method,
    IReadOnlyList<IndicatorSource> Sources,
    IReadOnlyList<IndicatorEvidence> Evidence,
    IReadOnlyList<string> Limitations);

public sealed record CriterionResult(string Id, string Text, bool Covered, string Basis, string Reason);

public sealed record CoverageIndicator(
    string Id, string Name, string State, string? Reason, string Method, IReadOnlyList<IndicatorSource> Sources, IReadOnlyList<IndicatorEvidence> Evidence, IReadOnlyList<string> Limitations,
    int Total, int Covered, double? Ratio, string? CriteriaOrigin, IReadOnlyList<CriterionResult> Items)
    : Indicator(Id, Name, State, Reason, Method, Sources, Evidence, Limitations);

public sealed record PlanStepResult(string Id, string Title, string State, IReadOnlyList<string> Files);

public sealed record PlanIndicator(
    string Id, string Name, string State, string? Reason, string Method, IReadOnlyList<IndicatorSource> Sources, IReadOnlyList<IndicatorEvidence> Evidence, IReadOnlyList<string> Limitations,
    int Steps, int Mappable, int Touched, double? Ratio, IReadOnlyList<PlanStepResult> StepResults, IReadOnlyList<string> ExtraScope, IReadOnlyList<string> Ignored)
    : Indicator(Id, Name, State, Reason, Method, Sources, Evidence, Limitations);

public sealed record TestRun(string Id, string Kind, string State);

public sealed record TestIndicator(
    string Id, string Name, string State, string? Reason, string Method, IReadOnlyList<IndicatorSource> Sources, IReadOnlyList<IndicatorEvidence> Evidence, IReadOnlyList<string> Limitations,
    string Execution, IReadOnlyList<TestRun> Runs, int ProductionFilesChanged, int ProductionWithTest, double? PairRatio, IReadOnlyList<string> ProductionWithoutTest,
    int TestFilesChanged, IReadOnlyList<string> DeletedTestFiles, IReadOnlyList<string> RegressionFindings)
    : Indicator(Id, Name, State, Reason, Method, Sources, Evidence, Limitations);

public sealed record JudgeStatus(string Id, string Verdict, bool Deterministic);

public sealed record CodeQualityIndicator(
    string Id, string Name, string State, string? Reason, string Method, IReadOnlyList<IndicatorSource> Sources, IReadOnlyList<IndicatorEvidence> Evidence, IReadOnlyList<string> Limitations,
    int Findings, int Open, int Resolved, IReadOnlyList<CountedItem> ByRule, IReadOnlyList<CountedItem> BySeverity, IReadOnlyList<CountedItem> ByConfidence, IReadOnlyList<JudgeStatus> Judges)
    : Indicator(Id, Name, State, Reason, Method, Sources, Evidence, Limitations);

public sealed record RiskItem(string Kind, string Ref, string Description);

public sealed record ResidualRiskIndicator(
    string Id, string Name, string State, string? Reason, string Method, IReadOnlyList<IndicatorSource> Sources, IReadOnlyList<IndicatorEvidence> Evidence, IReadOnlyList<string> Limitations,
    int Total, IReadOnlyList<CountedItem> ByKind, IReadOnlyList<RiskItem> Items)
    : Indicator(Id, Name, State, Reason, Method, Sources, Evidence, Limitations);

public sealed record ConfidenceFactor(string Name, string Effect, string Detail);

public sealed record ConfidenceIndicator(
    string Id, string Name, string State, string? Reason, string Method, IReadOnlyList<IndicatorSource> Sources, IReadOnlyList<IndicatorEvidence> Evidence, IReadOnlyList<string> Limitations,
    string Level, int Measurable, int OfIndicators, IReadOnlyList<ConfidenceFactor> Factors)
    : Indicator(Id, Name, State, Reason, Method, Sources, Evidence, Limitations);

public sealed record SimilarityIndicator(
    string Id, string Name, string State, string? Reason, string Method, IReadOnlyList<IndicatorSource> Sources, IReadOnlyList<IndicatorEvidence> Evidence, IReadOnlyList<string> Limitations)
    : Indicator(Id, Name, State, Reason, Method, Sources, Evidence, Limitations);

public sealed record DeliveryIndicators(
    CoverageIndicator Coverage,
    PlanIndicator Plan,
    TestIndicator Tests,
    CodeQualityIndicator Code,
    ResidualRiskIndicator Risk,
    ConfidenceIndicator Confidence,
    SimilarityIndicator Similarity);

/// <summary>A opinião de um juiz extra, com a classe de independência dele. Hoje nenhum está registrado, e uma opinião nunca entra nos gates.</summary>
public sealed record JudgeOpinion(string JudgeId, string Independence, string Verdict, string Reason);

/// <summary>O ponto de extensão para um juiz que não é regra nem execução. Não há implementação no produto (INT-18, DD-EP-5).</summary>
public interface IDeliveryJudge
{
    string Id { get; }

    /// <summary>Uma das classes de <see cref="JudgeIndependence"/>.</summary>
    string Independence { get; }

    JudgeOpinion Opine(DeliveryInputs inputs);
}

public sealed record GateOutcome(
    string Id,
    string Name,
    string Indicator,
    string Status,
    string Mode,
    bool Mandatory,
    string Source,
    string Observed,
    string Limit,
    string Why);

public sealed record GatePolicyIssue(string GateId, string Code, string Message);

public sealed record DeliveryGateReport(
    string Outcome,
    bool BlocksAutomaticCompletion,
    IReadOnlyList<GateOutcome> Results,
    IReadOnlyList<GatePolicyIssue> PolicyIssues,
    string PolicySource);

public sealed record DeliveryEvaluation(
    string Contract,
    string MethodVersion,
    string ReviewId,
    string Freshness,
    string InputsHash,
    DeliveryIndicators Indicators,
    DeliveryGateReport Gates,
    IReadOnlyList<JudgeOpinion> Opinions,
    IReadOnlyList<string> Limitations);
