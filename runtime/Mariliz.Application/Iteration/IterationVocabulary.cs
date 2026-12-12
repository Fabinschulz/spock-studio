namespace Mariliz.Application.Iteration;

/// <summary>A versão do formato gravado e a do método da análise crítica. Uma análise só se compara com outra do mesmo método.</summary>
public static class IterationContract
{
    public const string Version = "pipeline.iteration.v1";
    public const string MethodVersion = "iteration-analysis/1";
}

public static class IterationLimits
{
    /// <summary>Quantas tentativas (iterações) a tarefa tem antes de a pessoa precisar subir o limite de propósito. Conservador: o ciclo não gira sem fim.</summary>
    public const int DefaultMaxIterations = 3;

    public const int HardMaxIterations = 10;
    public const int MaxEvidence = 20;
    public const int MaxScopeKeys = 10;
    public const int MaxDecisions = 200;
    public const int MaxDivergences = 60;
}

/// <summary>
/// O que a pessoa decide sobre a entrega, três coisas distintas. Nenhuma é aprovar o pull request nem o merge: isso é do provedor Git (EP-12), e
/// aprovar a avaliação do Spock não faz nenhum dos dois.
/// </summary>
public static class DecisionKinds
{
    /// <summary>A pessoa aceita a avaliação final do Spock (indicadores e gates). Não fecha a iteração e não mexe no provedor.</summary>
    public const string ApproveEvaluation = "approve_evaluation";

    /// <summary>A pessoa pede alterações: fecha a iteração, analisa a divergência e reabre só o que ela afeta.</summary>
    public const string RequestChanges = "request_changes";

    /// <summary>A pessoa rejeita a implementação: como pedir alterações, e a implementação sempre volta.</summary>
    public const string Reject = "reject";

    public static readonly IReadOnlyList<string> All = [ApproveEvaluation, RequestChanges, Reject];

    public static bool Closes(string kind) => kind is RequestChanges or Reject;
}

public static class CauseKinds
{
    public const string Context = "context";
    public const string Planning = "planning";
    public const string Execution = "execution";
    public const string Validation = "validation";
    public const string Undetermined = "undetermined";

    /// <summary>A ordem do ciclo: contexto antes de plano, plano antes de execução, execução antes de validação. Desempata a causa principal.</summary>
    public static readonly IReadOnlyList<string> Order = [Context, Planning, Execution, Validation, Undetermined];
}

public static class DivergenceKinds
{
    public const string CriterionWithoutEvidence = "criterion_without_evidence";
    public const string PlanStepUntouched = "plan_step_untouched";
    public const string ExtraScope = "extra_scope";
    public const string TestMissing = "test_missing";
    public const string TestDeleted = "test_deleted";
    public const string TestRegression = "test_regression";
    public const string OpenFinding = "open_finding";
    public const string TestsFailed = "tests_failed";
    public const string TestsNotObserved = "tests_not_observed";
    public const string JudgeNotRun = "judge_not_run";
    public const string ReviewNotFresh = "review_not_fresh";
    public const string IndicatorNotMeasurable = "indicator_not_measurable";

    /// <summary>A pessoa apontou algo que nenhum indicador mediu.</summary>
    public const string Reported = "reported";
}

public static class DecisionStates
{
    /// <summary>A decisão e a análise estão gravadas; a reabertura dos passos ainda não terminou (o app fechou no meio, por exemplo).</summary>
    public const string Recorded = "recorded";

    public const string Applied = "applied";
}

/// <summary>O que a reabertura de um passo resultou: reabriu, já estava pendente (por causa da cascata de outro) ou foi dispensado pela política.</summary>
public static class ReopenResults
{
    public const string Reopened = "reopened";
    public const string AlreadyPending = "already_pending";
    public const string Dismissed = "dismissed";
}

public static class IterationErrors
{
    public const string PersonRequired = "DECISION_PERSON_REQUIRED";
    public const string NoEvaluation = "DECISION_NO_EVALUATION";
    public const string GatesBlocked = "DECISION_GATES_BLOCKED";
    public const string AlreadyRecorded = "DECISION_ALREADY_RECORDED";
    public const string LimitReached = "ITERATION_LIMIT_REACHED";
    public const string NoPlan = "ITERATION_NO_PLAN";
    public const string StepInvalid = "ITERATION_STEP_INVALID";
}

public static class DivergenceRefKinds
{
    public const string File = "file";
    public const string Criterion = "criterion";
    public const string Finding = "finding";
    public const string Step = "step";
    public const string Indicator = "indicator";

    public static readonly IReadOnlyList<string> All = [File, Criterion, Finding, Step, Indicator];
}
