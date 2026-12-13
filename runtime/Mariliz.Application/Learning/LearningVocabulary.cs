namespace Mariliz.Application.Learning;

/// <summary>A versão do formato da lição gravada e a do método da comparação dos evals. Um registro de outra versão não é lido.</summary>
public static class LearningContract
{
    public const string Version = "learning.lesson.v1";
    public const string EvalMethod = "lesson-eval/1";
}

public static class LearningLimits
{
    public const int MaxLessonsPerProject = 500;

    /// <summary>Quantas lições propostas por agente esperam a pessoa neste projeto: um agente em laço não enche a fila.</summary>
    public const int MaxPendingFromAgent = 20;

    public const int MaxTitle = 120;
    public const int MaxText = 500;
    public const int MaxTargets = 20;
    public const int MaxEvidences = 20;
    public const int MaxHistory = 200;
    public const int MinNote = 10;
}

/// <summary>
/// As camadas do que se aprende, separadas de propósito: uma lição de uma tarefa não é conhecimento do projeto, e conhecimento do projeto não é regra do
/// Harness. Cada camada diz o escopo, qual eval cobre a regressão e para onde a promoção leva.
/// </summary>
public static class LessonLayers
{
    public const string TaskMemory = "task_memory";
    public const string ProjectMemory = "project_memory";
    public const string EngineeringLesson = "engineering_lesson";
    public const string AgentLearning = "agent_learning";
    public const string ConfigurationChange = "configuration_change";
    public const string HarnessPolicy = "harness_policy";

    public static readonly IReadOnlyList<LayerInfo> All =
    [
        new(TaskMemory, "task", null, false, false, PromotionTargets.None,
            "Vale só para esta tarefa: o que se descobriu nela. Não precisa de eval porque não muda nada fora dela, e não se promove."),
        new(ProjectMemory, "project", EvalRunnerIds.Search, true, false, PromotionTargets.KnowledgeRegistry,
            "Conhecimento do projeto (padrão, problema conhecido, regra, convenção). A promoção usa o registro de conhecimento, com a aprovação de sempre."),
        new(EngineeringLesson, "project", null, true, false, PromotionTargets.DecisionRecord,
            "Lição de engenharia do time. Nenhum eval cobre esta camada hoje: a lição não passa de 'avaliada' até existir um."),
        new(AgentLearning, "agent", EvalRunnerIds.Harness, true, false, PromotionTargets.DecisionRecord,
            "Aprendizado sobre como um agente trabalha. Muda arquivos do Harness só pelo fluxo próprio dele, depois de promovido."),
        new(ConfigurationChange, "configuration", EvalRunnerIds.Harness, true, false, PromotionTargets.DecisionRecord,
            "Mudança de configuração do projeto ou do Harness, aplicada pelo fluxo de plano e aplicação."),
        new(HarnessPolicy, "harness", EvalRunnerIds.Harness, true, true, PromotionTargets.DecisionRecord,
            "Política do Harness: afeta o comportamento de todos os agentes do projeto, por isso é a camada de maior alcance.")
    ];

    public static LayerInfo? Find(string? layer) => All.FirstOrDefault(item => item.Id == layer);
}

/// <param name="Scope"><c>task</c>, <c>project</c>, <c>agent</c>, <c>configuration</c> ou <c>harness</c>.</param>
/// <param name="EvalRunner">O eval que cobre a regressão da camada; nulo quando nenhum cobre.</param>
/// <param name="Promotable">Falso quando a camada não se promove (a lição fica na tarefa). Ser promovível não dispensa o eval: sem <paramref name="EvalRunner"/>, a lição não passa de avaliada.</param>
/// <param name="AffectsAllAgents">A mudança alcança o comportamento de todos os agentes do projeto.</param>
public sealed record LayerInfo(string Id, string Scope, string? EvalRunner, bool Promotable, bool AffectsAllAgents, string PromotionTarget, string Description)
{
    /// <summary>Camada que não precisa de eval porque a lição fica na tarefa e nunca se promove.</summary>
    public bool EvalNotRequired => !Promotable;
}

public static class PromotionTargets
{
    public const string None = "none";

    /// <summary>O registro de conhecimento do projeto (Project Brain): propor e aprovar, sem caminho paralelo.</summary>
    public const string KnowledgeRegistry = "knowledge_registry";

    /// <summary>Uma decisão registrada e versionada, aprovada para adoção. Nada é escrito no projeto: aplicar é do fluxo do Harness, com a própria aprovação.</summary>
    public const string DecisionRecord = "decision_record";
}

public static class EvalRunnerIds
{
    public const string Harness = "harness_validation";
    public const string Search = "search_evals";
}

public static class LessonStates
{
    public const string Proposed = "proposed";
    public const string Evaluated = "evaluated";
    public const string Versioned = "versioned";
    public const string Promoted = "promoted";
    public const string Rejected = "rejected";

    public static readonly IReadOnlyList<string> All = [Proposed, Evaluated, Versioned, Promoted, Rejected];
}

/// <summary>O que a comparação dos evals concluiu. Só <see cref="NoRegression"/> (e <see cref="NotApplicable"/> na camada da tarefa) deixa a lição ir adiante.</summary>
public static class EvalVerdicts
{
    /// <summary>Nenhum eval cobre a camada, ou o que cobre não pôde rodar (a nota diz por quê). Nunca vale como aprovação.</summary>
    public const string NoEvalAvailable = "no_eval_available";

    /// <summary>Primeira leitura: é a referência. Ainda não há o "depois", então nada se provou.</summary>
    public const string BaselineRecorded = "baseline_recorded";

    /// <summary>A leitura de agora é a mesma da referência (mesma execução ou mesmos insumos): não há efeito observado.</summary>
    public const string Unchanged = "unchanged";

    /// <summary>As duas leituras não medem a mesma coisa (outro gabarito, por exemplo): não se comparam.</summary>
    public const string NotComparable = "not_comparable";

    public const string NoRegression = "no_regression";
    public const string Regressed = "regressed";
    public const string NotApplicable = "not_applicable";
}

public static class EvalPhases
{
    public const string Baseline = "baseline";
    public const string After = "after";
}

public static class EvalChanges
{
    public const string Improved = "improved";
    public const string Unchanged = "unchanged";
    public const string Regressed = "regressed";
    public const string Missing = "missing";
    public const string NewFailure = "new_failure";
    public const string New = "new";
}

public static class LessonOriginKinds
{
    public const string Rejection = "rejection";
    public const string Task = "task";
    public const string Manual = "manual";

    public static readonly IReadOnlyList<string> All = [Rejection, Task, Manual];
}

public static class LessonTargetKinds
{
    public static readonly IReadOnlyList<string> All = ["file", "artifact", "rule", "agent", "config", "step", "document"];
}

public static class LessonActors
{
    public const string Person = "person";
    public const string Agent = "agent";
    public const string Engine = "engine";

    public static readonly IReadOnlyList<string> All = [Person, Agent, Engine];
}

public static class LearningErrors
{
    public const string NotFound = "LESSON_NOT_FOUND";
    public const string StateInvalid = "LESSON_STATE_INVALID";
    public const string PersonRequired = "LESSON_PERSON_REQUIRED";
    public const string NoEval = "LESSON_NO_EVAL";
    public const string NotProven = "LESSON_NOT_PROVEN";
    public const string Regression = "LESSON_REGRESSION";
    public const string NotPromotable = "LESSON_LAYER_NOT_PROMOTABLE";
    public const string Unavailable = "LESSON_SOURCE_UNAVAILABLE";
    public const string TooMany = "LESSON_LIMIT_REACHED";
    public const string StoreBusy = "LESSON_STORE_BUSY";
}
