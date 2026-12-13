namespace Mariliz.Application.Quality.Assessment;

public static class ExecutionContract
{
    public const string Version = "quality.execution.v1";
}

// O estado de cada cenário vem da regra do motor (ScenarioJudge), nunca do que o executor diz de si ou de um modelo.
public static class ScenarioStates
{
    public const string Passed = "passed";
    public const string Failed = "failed";
    public const string Blocked = "blocked";
    public const string Inconclusive = "inconclusive";
    public const string NotRun = "not_run";
}

public static class StepStates
{
    public const string Done = "done";
    // A expectativa não se cumpriu, ou houve escrita não declarada.
    public const string Unmet = "unmet";
    // O passo não pôde ser executado (localizador ambíguo ou ausente, origem barrada, credencial ausente).
    public const string Blocked = "blocked";
    public const string Skipped = "skipped";
}

public static class ExecutionStates
{
    public const string Running = "running";
    public const string Finished = "finished";
    public const string Cancelled = "cancelled";
    // O motor caiu no meio da execução.
    public const string Interrupted = "interrupted";
    // Não chegou a executar cenário: ambiente barrado ou navegador que não abriu.
    public const string Failed = "failed";
}

public static class ExecutionCodes
{
    public const string LocatorAmbiguous = "LOCATOR_AMBIGUOUS";
    public const string LocatorNotFound = "LOCATOR_NOT_FOUND";
    public const string ExpectationNotMet = "EXPECTATION_NOT_MET";
    public const string UndeclaredWrite = "UNDECLARED_WRITE";
    public const string CredentialsMissing = "CREDENTIALS_MISSING";
    public const string WriteNotConfirmed = "WRITE_NOT_CONFIRMED";
    public const string StepError = "STEP_ERROR";
    public const string BrowserFailed = "BROWSER_FAILED";
    public const string ScenarioTimeout = "SCENARIO_TIMEOUT";
    public const string RunCancelled = "RUN_CANCELLED";
    public const string TotalTimeout = "RUN_TIMEOUT";
    public const string StepsIncomplete = "STEPS_INCOMPLETE";
    public const string EvidenceMissing = "EVIDENCE_MISSING";
    public const string EngineRestarted = "ENGINE_RESTARTED";
    public const string BrowserUnavailable = "BROWSER_UNAVAILABLE";
    public const string InternalError = "INTERNAL_ERROR";
    public const string ApiUnreachable = "API_UNREACHABLE";
    public const string ApiTimeout = "API_TIMEOUT";
    public const string ApiTls = "API_TLS";
    public const string ApiUnavailable = "API_UNAVAILABLE";
    // Uma regra de acessibilidade que o cenário conferiu não se cumpre na página.
    public const string A11yViolation = "A11Y_VIOLATION";
}

public static class ExecutionErrors
{
    public const string PlanMissing = "ASSESSMENT_PLAN_MISSING";
    public const string PlanChanged = "ASSESSMENT_PLAN_CHANGED";
    public const string PlanHasSecret = "ASSESSMENT_PLAN_HAS_SECRET";
    public const string EnvironmentNotReady = "ASSESSMENT_ENVIRONMENT_NOT_READY";
    public const string BrowserUnavailable = "ASSESSMENT_BROWSER_UNAVAILABLE";
    public const string ViewportUnknown = "ASSESSMENT_VIEWPORT_UNKNOWN";
    public const string NotRunning = "ASSESSMENT_NOT_RUNNING";
    public const string EvidenceNotFound = "ASSESSMENT_EVIDENCE_NOT_FOUND";
}

/// <summary>A imagem de uma evidência, já conferida com o hash do resultado.</summary>
public sealed record EvidenceImage(string Mime, byte[] Data, string Sha256);

/// <param name="File">Caminho relativo à pasta da avaliação.</param>
/// <param name="Sha256">Do conteúdo gravado: é com ele que o juiz confere que a evidência está no disco.</param>
public sealed record EvidenceRef(string Id, string Kind, string File, string Sha256, int Bytes, int StepIndex, DateTimeOffset At);

/// <param name="Accessibility">Só no passo a11y: o resultado de cada regra conferida. O motor omite quando não existe, e o resultado de quem não usa o passo não muda.</param>
public sealed record StepResult(
    int Index,
    string Kind,
    string State,
    string? Code,
    string? Detail,
    long DurationMs,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<A11yRuleResult>? Accessibility = null);

/// <param name="Notes">O que a aplicação tentou e a guarda barrou sem impedir o cenário (uma fonte ou imagem de origem não listada).</param>
public sealed record ScenarioResult(
    string ScenarioId,
    string Title,
    string State,
    string? Code,
    string? Reason,
    IReadOnlyList<StepResult> Steps,
    IReadOnlyList<EvidenceRef> Evidence,
    IReadOnlyList<string> Notes)
{
    /// <summary>De onde veio o problema, pela regra de <see cref="FailureClassifier"/> sobre o código. Derivado: não é gravado, e quem lê um resultado antigo também recebe.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? FailureClass => FailureClassifier.Of(State, Code);
}

public sealed record ExecutionTotals(int Passed, int Failed, int Blocked, int Inconclusive, int NotRun)
{
    public static ExecutionTotals Of(IEnumerable<ScenarioResult> scenarios)
    {
        var list = scenarios.ToList();
        int Count(string state) => list.Count(scenario => scenario.State == state);
        return new ExecutionTotals(Count(ScenarioStates.Passed), Count(ScenarioStates.Failed), Count(ScenarioStates.Blocked), Count(ScenarioStates.Inconclusive), Count(ScenarioStates.NotRun));
    }
}

public sealed record ExecutionRecord(
    string Contract,
    string AssessmentId,
    string RunId,
    string PlanHash,
    string State,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    string? Code,
    IReadOnlyList<ScenarioResult> Scenarios,
    ExecutionTotals Totals,
    IReadOnlyList<string> Limitations,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<TimelineEvent>? Timeline = null);

public sealed record StoredEvidence(string File, string Sha256, int Bytes);

/// <summary>O plano, o resultado e as evidências de uma avaliação, na mesma pasta do registro dela.</summary>
public interface IAssessmentArtifacts
{
    void SavePlan(string projectId, string assessmentId, StoredPlan plan);

    // Só devolve um plano cujo hash confere com o conteúdo.
    StoredPlan? FindPlan(string projectId, string assessmentId);

    // As aprovações do plano, da mais antiga à mais nova. Só cresce: uma versão gravada não é reescrita.
    IReadOnlyList<PlanVersion> FindPlanVersions(string projectId, string assessmentId);

    void SavePlanVersions(string projectId, string assessmentId, IReadOnlyList<PlanVersion> versions);

    void SaveExecution(string projectId, string assessmentId, ExecutionRecord execution);

    ExecutionRecord? FindExecution(string projectId, string assessmentId);

    // O relatório é derivado do resultado: nasce quando a execução termina e sai junto com ele.
    void SaveReport(string projectId, string assessmentId, string markdown);

    string? FindReport(string projectId, string assessmentId);

    // Apaga o resultado, o relatório e as evidências da execução anterior, antes de uma nova.
    void ClearExecution(string projectId, string assessmentId);

    StoredEvidence WriteEvidence(string projectId, string assessmentId, string scenarioId, string name, string text);

    // Uma imagem da tela (PNG). Mesmo destino e mesma regra de nome do texto; só muda o que se grava.
    StoredEvidence WriteEvidenceImage(string projectId, string assessmentId, string scenarioId, string name, byte[] png);

    bool VerifyEvidence(string projectId, string assessmentId, EvidenceRef evidence);

    // Os bytes de uma evidência, só se o arquivo existe no lugar certo e confere com o hash registrado; senão, nulo.
    byte[]? ReadEvidence(string projectId, string assessmentId, EvidenceRef evidence);

    long EvidenceSize(string projectId, string assessmentId);

    void SaveSurface(string projectId, string assessmentId, StoredSurface surface);

    StoredSurface? FindSurface(string projectId, string assessmentId);
}
