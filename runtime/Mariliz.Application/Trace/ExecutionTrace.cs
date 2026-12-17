namespace Mariliz.Application.Trace;

public static class TraceSchema
{
    public const string Current = "spock.trace.v1";
}

// Derivado, nunca gravado: o que a tarefa parece estar fazendo pelo que o Spock viu.
public static class TraceStates
{
    // Só leitura e planejamento até agora.
    public const string Open = "open";
    // Houve leitura das alterações da pasta (ou pedido de correção) depois da última revisão: há edição que ninguém revisou.
    public const string Implementing = "implementing";
    // Há revisão e nada pendente depois dela, mas a pessoa ainda não aprovou a entrega.
    public const string Verifying = "verifying";
    // A pessoa aprovou a entrega da última revisão da sessão.
    public const string Delivered = "delivered";
    // Parou há mais de um dia com pendência.
    public const string Abandoned = "abandoned";
    // Parou há mais de um dia sem pendência (uma investigação, por exemplo).
    public const string Closed = "closed";
}

public static class TraceStepKinds
{
    public const string Boot = "boot";
    public const string Context = "context";
    public const string Tool = "tool";
    public const string Review = "review";
    public const string Decision = "decision";
    public const string Hook = "hook";
    public const string Denied = "denied";
}

// Como o passo foi ligado à sessão: exact pelo connectionId (ou pelo id de uma revisão da sessão); window só por projeto e horário.
public static class TraceLinks
{
    public const string Exact = "exact";
    public const string Window = "window";
}

// O que a projeção não consegue ver, e portanto nunca afirma. Vale para todo trace desta versão.
public static class TraceNotCovered
{
    public const string TraceIdNotRecorded = "trace_id_not_recorded";
    public const string HandoffNotRecorded = "handoff_not_recorded";
    public const string CodeAuthorshipNotRecorded = "code_authorship_not_recorded";
    public const string TestsNotObserved = "tests_not_observed";
    public const string EndOfTurnOnlyWhenReminded = "end_of_turn_only_when_reminded";
    public const string DesignDecisionNotRecorded = "design_decision_not_recorded";
    public const string LessonReuseCountsDeliveries = "lesson_reuse_counts_deliveries_not_tasks";

    public static readonly IReadOnlyList<string> All =
    [
        TraceIdNotRecorded, HandoffNotRecorded, CodeAuthorshipNotRecorded, TestsNotObserved, EndOfTurnOnlyWhenReminded, DesignDecisionNotRecorded, LessonReuseCountsDeliveries
    ];
}

/// <param name="Kind">Um de <see cref="TraceStepKinds"/>.</param>
/// <param name="Name">A ferramenta, o hook, o canal ou a decisão; sempre vocabulário fechado ou identificador curto.</param>
/// <param name="Outcome">ok, refused, o veredito da revisão, o estado do Boot... o que o registro de origem disse; vazio quando ele não disse.</param>
/// <param name="Ms">Duração; nulo quando o registro de origem não a guarda.</param>
/// <param name="Ref">O id do registro de origem (bootId, reviewId, deliveryId); nulo nos eventos só de auditoria.</param>
public sealed record TraceStep(
    string Id, DateTimeOffset At, string Kind, string Name, string Outcome, long? Ms, string? Ref, string Link,
    int? Items = null, int? Tokens = null, string? Version = null, string? Tree = null);

public sealed record TraceTask(string Kind, string Risk);

/// <param name="Planned">Os passos do brief da tarefa.</param>
/// <param name="Done">Os passos planejados que o Spock viu acontecer.</param>
public sealed record TracePlan(IReadOnlyList<string> Planned, IReadOnlyList<string> Required, IReadOnlyList<string> Done);

/// <summary>O que a sessão tem de lição a guardar, só pelo que o trace viu.</summary>
public static class TraceLessonSignals
{
    // O tipo do brief é correção ou segurança e houve revisão: algo foi corrigido e conferido, e a causa raiz vale um problema conhecido.
    public const string RootCauseFix = "root_cause_fix";
    public const string None = "none";
}

/// <param name="Signal">Um de <see cref="TraceLessonSignals"/>. Decisão de projeto não tem registro no trace, então não vira sinal.</param>
/// <param name="Proposed">Quantos candidatos de conhecimento esta sessão propôs (ids distintos em <c>knowledge.proposed</c>, que a conexão carimba).</param>
public sealed record TraceLesson(string Signal, int Proposed);

/// <summary>Um conhecimento sugerido por agente e aprovado pela pessoa, e quantas vezes voltou como evidência depois, noutra sessão.</summary>
/// <param name="Reappeared">Entregas de contexto a IDEs, depois da aprovação e fora da janela da sessão que o propôs; nulo quando as entregas não puderam ser lidas.</param>
public sealed record TraceLessonEntry(string EntryId, string Kind, string State, DateTimeOffset ApprovedAt, int? Reappeared, DateTimeOffset? LastReappearedAt);

/// <summary>
/// A métrica de lições do projeto: das sugestões de agentes, quantas esperam, quantas a pessoa aprovou e quantas dessas voltaram como evidência
/// em outra sessão. <c>Approved</c> conta o que a pessoa já aprovou alguma vez (mesmo o que depois foi superado ou invalidado).
/// </summary>
/// <param name="Limit">O teto de candidatos de agentes que esperam a pessoa (a ferramenta recusa acima dele).</param>
/// <param name="ReappearedApproved">Aprovados com ao menos uma reaparição; nulo quando as entregas não puderam ser lidas.</param>
/// <param name="Entries">Os aprovados mais recentes (até <see cref="ExecutionTraceService.MaxLessonEntries"/>); sem título nem texto.</param>
public sealed record TraceLessons(int Limit, int Proposed, int Waiting, int Approved, int Rejected, int? ReappearedApproved, IReadOnlyList<TraceLessonEntry> Entries);

/// <param name="TraceId">O <c>taskId</c> da tarefa do ciclo que a sessão tocou, carimbado pelas ferramentas <c>spock_task_*</c>; nulo quando a sessão não chamou nenhuma.</param>
/// <param name="HandoffRecorded">A tarefa tem o artefato <c>agent_handoff</c> (a passagem ao agente); nulo quando não há <paramref name="TraceId"/> ou o registro não pôde ser lido.</param>
/// <param name="OriginBootId">O Boot cujo handoff abriu a tarefa do ciclo (<paramref name="TraceId"/>), lido do registro de abertura da tarefa; nulo quando a tarefa não nasceu de um Boot ou não há <paramref name="TraceId"/>.</param>
/// <param name="OriginBootFound">O registro desse Boot ainda existe; nulo quando não há <paramref name="OriginBootId"/> ou o registro de Boot não pôde ser lido. Falso soma <c>boot_record_not_found</c> às lacunas.</param>
/// <param name="OriginBootRecoversId">Quando o Boot de origem foi uma retomada, o Boot interrompido que ele recuperou; nulo caso contrário.</param>
/// <param name="OriginBootRecoveredById">Quando o Boot de origem foi interrompido e depois retomado, o Boot que o recuperou; nulo caso contrário.</param>
/// <param name="Client">O nome que a IDE deu de si, sem conferência.</param>
/// <param name="Gaps">O que faltou, calculado: <c>required_step_not_run:&lt;passo&gt;</c>, <c>review_not_run_after_changes</c>,
/// <c>fix_requested_not_rechecked</c>, <c>last_review_rejected</c>, <c>boot_record_not_found</c>, <c>overlapping_connections</c>.</param>
public sealed record ExecutionTrace(
    string ConnectionId, string? Client, string Origin, DateTimeOffset OpenedAt, DateTimeOffset LastActivityAt,
    TraceTask? Task, TracePlan? Plan, IReadOnlyList<TraceStep> Steps, string State, IReadOnlyList<string> Gaps, TraceLesson Lesson,
    string? TraceId = null, bool? HandoffRecorded = null, string? OriginBootId = null, bool? OriginBootFound = null,
    string? OriginBootRecoversId = null, string? OriginBootRecoveredById = null);

// Available é falso quando a fonte falhou: as outras seguem.
public sealed record TraceSource(string Kind, string Label, int Count, bool Available);

/// <param name="Lessons">Nulo quando o registro de conhecimento não pôde ser lido (a fonte <c>knowledge</c> aparece como indisponível).</param>
public sealed record ExecutionTraces(
    string Schema, string ProjectId, DateTimeOffset GeneratedAt, IReadOnlyList<ExecutionTrace> Traces, IReadOnlyList<TraceSource> Sources,
    IReadOnlyList<string> NotCovered, TraceLessons? Lessons = null);
