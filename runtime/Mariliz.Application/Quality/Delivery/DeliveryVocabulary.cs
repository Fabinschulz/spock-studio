namespace Mariliz.Application.Quality.Delivery;

public static class DeliveryContract
{
    // Muda só com incompatibilidade: quem lê uma avaliação confere esta versão antes de interpretá-la.
    public const string Version = "quality.delivery.v1";

    // Muda quando qualquer fórmula ou regra de indicador muda: dois resultados só se comparam com a mesma versão de método.
    public const string MethodVersion = "delivery-eval/2";
}

public static class IndicatorIds
{
    public const string Coverage = "requirements-coverage";
    public const string Plan = "plan-adherence";
    public const string Tests = "test-quality";
    public const string Code = "code-quality";
    public const string Risk = "residual-risk";
    public const string Confidence = "evaluation-confidence";
    public const string Similarity = "semantic-similarity";
}

public static class IndicatorStates
{
    public const string Measured = "measured";

    /// <summary>Faltou o insumo: o indicador não é zero, não existe. O motivo vai no próprio indicador.</summary>
    public const string NotMeasurable = "not_measurable";

    public const string NotImplemented = "not_implemented";
}

/// <summary>De onde vêm os critérios de aceite. Inferido (lido do texto do item) reduz a confiança; informado foi dito ou conferido por uma pessoa.</summary>
public static class CriteriaOrigins
{
    public const string Informed = "informed";
    public const string Inferred = "inferred";

    /// <summary>Lido da história que o pedido cita, no backlog versionado do projeto: um documento que a pessoa aprovou etapa por etapa.</summary>
    public const string Backlog = "backlog";
}

/// <summary>Como um critério ganhou evidência. Nenhuma base é "o modelo achou que sim": só conferência registrada com linha do diff, ou o diff.</summary>
public static class EvidenceBases
{
    public const string ModelCheck = "model-check";
    public const string AddedLine = "added-line";
    public const string TestChange = "test-change";
    public const string None = "none";
}

public static class PlanStepStates
{
    public const string Touched = "touched";
    public const string Untouched = "untouched";

    /// <summary>O passo não declara arquivos nem áreas: não há como conferi-lo contra o diff.</summary>
    public const string Unmappable = "unmappable";
}

public static class TestExecutionStates
{
    public const string NotObserved = "tests_not_observed";
    public const string Passed = "passed";
    public const string Failed = "failed";
}

public static class ConfidenceLevels
{
    public const string Low = "low";
    public const string Medium = "medium";
    public const string High = "high";
}

public static class RiskKinds
{
    public const string OpenBlockingFinding = "open_blocking_finding";
    public const string OpenNeedsCheckFinding = "open_needs_check_finding";
    public const string CriterionWithoutEvidence = "criterion_without_evidence";
    public const string JudgeNotRun = "judge_not_run";
    public const string ExtraScope = "extra_scope";
    public const string ReviewNotFresh = "review_not_fresh";
    public const string TestsNotObserved = "tests_not_observed";
    public const string TestsFailed = "tests_failed";
    public const string IndicatorNotMeasurable = "indicator_not_measurable";
    public const string DependentsWithoutTest = "dependents_without_test";
}

public static class DeliveryGateStatuses
{
    public const string Passed = "passed";
    public const string Blocked = "blocked";
    public const string NeedsInput = "needs_input";
}

/// <summary>
/// O que conta como avaliação independente do código que o agente escreveu. Uma regra determinística e uma execução real contam:
/// não compartilham o raciocínio do autor. "Outro prompt com o mesmo modelo e o mesmo contexto" não conta, e um modelo de outro
/// provedor só entra depois da decisão do dono: até lá nenhum juiz de modelo é independente por definição.
/// </summary>
public static class JudgeIndependence
{
    public const string Deterministic = "deterministic";
    public const string Execution = "execution";
    public const string ModelOtherProvider = "model-other-provider";
    public const string ModelSameContext = "model-same-context";

    public static bool Counts(string kind) => kind is Deterministic or Execution;
}
