using System.Text.RegularExpressions;
using Mariliz.Core.Text;

namespace Mariliz.Application.Pipeline;

/// <summary>A versão do formato da tarefa gravada e a do contrato dos 16 passos. Um registro de outra versão não é lido.</summary>
public static class PipelineContract
{
    public const string Version = "pipeline.task.v1";
    public const string CatalogVersion = "pipeline.steps.v1";
}

public static class PipelineLimits
{
    public const int MaxKeys = 20;
    public const int MaxArtifacts = 500;
    public const int MaxHistory = 1000;
    public const int MaxRefChars = 200;
    public const int MaxReasonChars = 500;
    public const int MaxRequestChars = 20_000;
    public const int MaxFacts = 8;
    public const int MaxFactValueChars = 80;
    public const int MaxTasksPerProject = 2000;
}

public static class StepStates
{
    public const string Pending = "pending";
    public const string Running = "running";
    public const string Done = "done";
    public const string Blocked = "blocked";
    public const string Failed = "failed";
    public const string Skipped = "skipped";

    public static readonly IReadOnlyList<string> All = [Pending, Running, Done, Blocked, Failed, Skipped];
}

/// <summary>Quem é o dono do passo: o motor calcula, o agente produz, a pessoa decide.</summary>
public static class StepOwners
{
    public const string Engine = "engine";
    public const string Agent = "agent";
    public const string Person = "person";
}

/// <summary>Quem pede a mudança. É declarado por quem chama (o protocolo não autentica a quem chama): vale para a trilha e para a regra "decisão de pessoa".</summary>
public static class PipelineActors
{
    public const string Engine = "engine";
    public const string Agent = "agent";
    public const string Person = "person";

    public static readonly IReadOnlyList<string> All = [Engine, Agent, Person];
}

public static class Applicability
{
    public const string Required = "required";
    public const string Optional = "optional";
    public const string Dismissed = "dismissed";
}

/// <summary>De onde vem a marca de um estado: da política (o catálogo dispensou) ou de quem pediu.</summary>
public static class StateBasis
{
    public const string Policy = "policy";
    public const string Declared = "declared";
}

public static class ArtifactBasis
{
    /// <summary>O motor leu o registro no disco (ou no git) e calculou o hash: o agente não pode afirmar o que não existe.</summary>
    public const string Observed = "observed";

    /// <summary>Quem chamou disse o tipo e o hash; o motor só confere o formato. Vale como "declarado", nunca como prova.</summary>
    public const string Declared = "declared";
}

public static class ArtifactSources
{
    public const string Declared = "declared";
    public const string ContextDelivery = "context_delivery";
    public const string Review = "review";
    public const string DeliveryEvaluation = "delivery_evaluation";
    public const string TaskEnvironment = "task_environment";
    public const string Plan = "plan";
    public const string TicketSnapshot = "ticket_snapshot";
    public const string PullRequest = "pull_request";

    // Produtores do Spock para os passos que antes só o agente declarava (ou que ninguém produzia): cada um lê um registro que já existe.
    /// <summary>O tipo e o risco da tarefa, derivados do pedido pelas regras de sinais do Boot (<c>task-signals/1</c>).</summary>
    public const string RiskRules = "risk_rules";

    /// <summary>A viabilidade lida por regra escrita (<c>feasibility-rules/1</c>) da evidência que a entrega de contexto da tarefa trouxe do projeto.</summary>
    public const string FeasibilityRules = "feasibility_rules";

    /// <summary>O plano técnico mínimo derivado por regra (<c>tech-plan-rules/1</c>): os arquivos-alvo da evidência, os dependentes e os testes do mapa de impacto.</summary>
    public const string TechPlanRules = "tech_plan_rules";

    /// <summary>O conhecimento aprovado e as decisões que a entrega de contexto da tarefa trouxe.</summary>
    public const string ContextKnowledge = "context_knowledge";

    /// <summary>Quem usa e os testes dos arquivos que a evidência da entrega de contexto aponta (o mapa de <c>spock_impact</c>).</summary>
    public const string ContextImpact = "context_impact";

    /// <summary>A mudança da branch da tarefa lida do git (commits à frente da base e alterações ainda não commitadas na worktree).</summary>
    public const string BranchChanges = "branch_changes";

    /// <summary>O resultado das verificações de teste que a pessoa autorizou na revisão da tarefa.</summary>
    public const string ReviewTests = "review_tests";

    /// <summary>O parecer dos juízes determinísticos gravado na revisão da tarefa.</summary>
    public const string ReviewJudges = "review_judges";

    /// <summary>Os evals de conformidade do Harness, como a última validação ou aplicação os deixou no diário do projeto.</summary>
    public const string HarnessEvals = "harness_evals";

    /// <summary>O pull request que o próprio Spock criou ou atualizou no provedor, a pedido da pessoa. Não é adaptador de leitura: só o serviço das operações de PR grava com esta origem.</summary>
    public const string Spock = "spock";

    public static readonly IReadOnlyList<string> Adapters =
        [ContextDelivery, Review, DeliveryEvaluation, TaskEnvironment, Plan, TicketSnapshot, PullRequest, RiskRules, FeasibilityRules, TechPlanRules, ContextKnowledge, ContextImpact, BranchChanges, ReviewTests, ReviewJudges, HarnessEvals];
}

public static class StepIds
{
    public const string Intake = "intake";
    public const string Context = "context";
    public const string Feasibility = "feasibility";
    public const string Knowledge = "knowledge";
    public const string Impact = "impact";
    public const string Risk = "risk";
    public const string TechPlan = "tech_plan";
    public const string PlanValidation = "plan_validation";
    public const string Workspace = "workspace";
    public const string Implementation = "implementation";
    public const string Tests = "tests";
    public const string CodeReview = "code_review";
    public const string Judges = "judges";
    public const string Evals = "evals";
    public const string Evidence = "evidence_consolidation";
    public const string PullRequest = "pr_prepare";
}

/// <summary>Os tipos de artefato do ciclo: o vocabulário fechado de "o que um passo entrega". O conteúdo nunca entra aqui, só o tipo, o hash e uma referência.</summary>
public static class ArtifactKinds
{
    public const string TicketSnapshot = "ticket_snapshot";
    public const string ContextPackage = "context_package";
    public const string FeasibilityAssessment = "feasibility_assessment";
    public const string KnowledgeRefs = "knowledge_refs";
    public const string ImpactMap = "impact_map";
    public const string RiskAssessment = "risk_assessment";
    public const string TechnicalPlan = "technical_plan";
    public const string PlanApproval = "plan_approval";
    public const string TaskEnvironment = "task_environment";
    public const string ChangeSet = "change_set";
    public const string TestReport = "test_report";
    public const string ReviewReport = "review_report";
    public const string JudgeVerdict = "judge_verdict";
    public const string EvalReport = "eval_report";
    public const string DeliveryEvaluation = "delivery_evaluation";
    public const string PullRequest = "pull_request";
}

/// <summary>Os fatos curtos que o critério de aprovação de um passo lê no artefato (<c>result=passed</c>, <c>decision=approved</c>).</summary>
public static class FactKeys
{
    public const string Result = "result";
    public const string Decision = "decision";
    public const string Gates = "gates";
}

public static class PipelineErrors
{
    public const string NotFound = "TASK_NOT_FOUND";
    public const string BranchDuplicate = "TASK_BRANCH_DUPLICATE";
    public const string WorktreeDuplicate = "TASK_WORKTREE_DUPLICATE";
    public const string PullRequestDuplicate = "TASK_PR_DUPLICATE";
    public const string BindingConflict = "TASK_BINDING_CONFLICT";
    public const string StepOrder = "TASK_STEP_ORDER";
    public const string InputMissing = "TASK_INPUT_MISSING";
    public const string OutputMissing = "TASK_OUTPUT_MISSING";
    public const string CriterionNotMet = "TASK_CRITERION_NOT_MET";
    public const string TransitionInvalid = "TASK_TRANSITION_INVALID";
    public const string StepRequired = "TASK_STEP_REQUIRED";
    public const string OwnerMismatch = "TASK_OWNER_MISMATCH";
    public const string ArtifactInvalid = "TASK_ARTIFACT_INVALID";
    public const string SourceNotFound = "TASK_SOURCE_NOT_FOUND";
    public const string SourceMismatch = "TASK_SOURCE_MISMATCH";
    public const string SourceUnavailable = "TASK_SOURCE_UNAVAILABLE";
    public const string PlanMismatch = "TASK_PLAN_MISMATCH";

    /// <summary>O eval existe no Spock, mas não rodou (ou rodou antes da mudança da tarefa): o passo fica pendente com este motivo.</summary>
    public const string EvalNotRun = "TASK_EVAL_NOT_RUN";
    public const string TooMany = "TASK_LIMIT_REACHED";
}

public static partial class PipelineIds
{
    public const string Prefix = "tsk-";

    [GeneratedRegex(@"\Atsk-[0-9a-f]{12}\z")]
    private static partial Regex Pattern();

    public static bool IsValid(string? value) => value is not null && Pattern().IsMatch(value);

    public static string New() => Ids.New(Prefix);
}
