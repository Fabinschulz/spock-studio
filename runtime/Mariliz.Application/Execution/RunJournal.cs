using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Mariliz.Application.Execution;

// Gravado antes e depois de cada operação, então sobrevive a uma queda.
public sealed class RunJournal
{
    public string RunId { get; set; } = "";
    public string ProjectId { get; set; } = "";
    public string Kind { get; set; } = "";
    public string PlanId { get; set; } = "";

    // Origem do disparo das rotinas: manual | interval | event.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Trigger { get; set; }

    // Detalhe do gatilho (ex.: sync.finished). Nulo em disparo manual.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TriggerDetail { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RoutineId { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RoutineName { get; set; }

    // O Boot cujo handoff originou a execução; nulo quando o pedido não nasceu de um Boot. Só referência: o registro do Boot é a fonte.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BootId { get; set; }

    // Só o workflow preenche; o diário do harness não.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ExecutionId { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? InterruptId { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ApprovalId { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? ApprovedAt { get; set; }

    // Quantas ações a pessoa marcou na decisão. Zero é uma recusa, mesmo com ApprovedAt preenchido; nulo em diário de antes deste campo.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ApprovedActions { get; set; }

    public string State { get; set; } = RunStates.Running;
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public string? RevertedByRunId { get; set; }
    public string? RevertsRunId { get; set; }
    public string? Error { get; set; }
    public bool ChangesApplied { get; set; }
    public bool RolledBack { get; set; }
    public List<JournalOp> Ops { get; set; } = [];
    public List<JournalStep> Steps { get; set; } = [];
    public List<string> NotApplied { get; set; } = [];
    public List<string> Pending { get; set; } = [];
    public List<EvalSummary> Evals { get; set; } = [];

    // A revisão das alterações locais no fim do apply. Nula quando o apply não a pediu.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JournalReview? Review { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JournalModelUsage? ModelUsage { get; set; }

    // Não decide o resultado.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JournalJudgment? Judgment { get; set; }

    // As dependências dos arquivos citados no impacto, como o mapa as registrava quando a execução rodou (já conferidas, ver
    // WorkflowResult.TryDependencyGraph). Nulo em diário de antes deste campo ou de execução sem impacto.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonObject? DependencyGraph { get; set; }

    public List<JournalAction> Actions { get; set; } = [];

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ActionsHash { get; set; }

    [JsonIgnore]
    public bool CanBeReverted => ChangesApplied && !RolledBack && RevertedByRunId is null && RunKinds.IsRevertible(Kind);
}
