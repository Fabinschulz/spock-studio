using Mariliz.Application.Iteration;

namespace Mariliz.Application.Learning;

/// <param name="Kind">arquivo, artefato, regra, agente, configuração, passo ou documento que a mudança alcançaria.</param>
public sealed record LessonTarget(string Kind, string Ref);

/// <summary>O texto que viraria conhecimento do projeto, na forma que o registro aceita. Só existe na camada <c>project_memory</c>.</summary>
public sealed record KnowledgePayload(string Kind, string Text, IReadOnlyList<string> Anchors);

public sealed record LessonContent(string Title, string Problem, string Improvement, IReadOnlyList<LessonTarget> Targets, KnowledgePayload? Knowledge);

/// <summary>De onde a lição saiu. A rejeição e a tarefa vêm por referência: nada do texto do ticket entra aqui.</summary>
public sealed record LessonOrigin(string Kind, string? TaskId, string? DecisionId, int? Iteration, IReadOnlyList<DivergenceRef> Evidence);

/// <summary>O que a lição mudaria se fosse adiante: a camada, o alcance e os artefatos. Calculado por regra, sem modelo.</summary>
public sealed record LessonImpact(string Layer, string Scope, IReadOnlyList<string> Artifacts, bool AffectsAllAgents, bool RequiresHarnessApply, string Note);

/// <param name="Kind"><c>pass_fail</c> (passou ou não) ou <c>metric</c> (um número).</param>
public sealed record EvalItem(string Id, string Name, string Kind, bool? Passed, double? Value, bool HigherIsBetter);

/// <summary>Uma leitura de um eval existente: o que foi medido, de qual execução, e a chave que diz se duas leituras medem a mesma coisa.</summary>
public sealed record EvalReading(string RunnerId, string RunId, DateTimeOffset At, string ComparabilityKey, string InputsHash, string Method, IReadOnlyList<EvalItem> Items);

public sealed record EvalComparison(string Id, string Reference, string After, string Change);

/// <param name="Phase"><c>baseline</c> ou <c>after</c> (<see cref="EvalPhases"/>).</param>
/// <param name="ReferenceId">A evidência de referência com que esta foi comparada; nulo na referência e quando não há eval.</param>
public sealed record EvalEvidence(
    string Id, string Phase, DateTimeOffset At, string Verdict, string Method, EvalReading? Reading, string? ReferenceId, IReadOnlyList<EvalComparison> Comparisons, string Note);

public sealed record LessonVersion(int Number, string ContentHash, string EvidenceId, DateTimeOffset At, string By);

public sealed record LessonPromotion(DateTimeOffset At, string By, string Note, string Target, string? TargetRef);

public sealed record LessonEvent(DateTimeOffset At, string Actor, string? From, string To, string Note);

/// <summary>
/// Uma lição de engenharia e o caminho dela até valer. Cada etapa fica registrada, com quem e quando; nada aqui altera sozinho instrução, política nem
/// comportamento de agente. O conteúdo não muda depois de proposto (o hash dele é o que a versão e a promoção ligam).
/// </summary>
public sealed record LessonRecord(
    string Contract,
    string Id,
    string ProjectId,
    string Layer,
    string State,
    string CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    LessonOrigin Origin,
    LessonContent Content,
    string ContentHash,
    LessonImpact? Impact,
    IReadOnlyList<EvalEvidence> Evidences,
    IReadOnlyList<LessonVersion> Versions,
    LessonPromotion? Promotion,
    string? RejectionNote,
    IReadOnlyList<LessonEvent> History);

public sealed record LessonSummary(
    string Id, string Layer, string State, string Title, string? TaskId, string? Verdict, int Version, bool Eligible, DateTimeOffset UpdatedAt);

/// <param name="Eligible">Pronta para promover: versionada, com evidência de não regressão e camada promovível. A promoção ainda exige a pessoa.</param>
public sealed record LessonView(LessonRecord Lesson, LayerInfo Info, string? Verdict, bool Eligible, string? Blocker);

public sealed record LessonOutcome(LessonView View, bool Created);

public sealed record LessonProposal(
    string ProjectId, string Layer, string Title, string Problem, string Improvement, IReadOnlyList<LessonTarget> Targets, KnowledgePayload? Knowledge,
    string OriginKind, string? TaskId, string? DecisionId, int? Iteration, IReadOnlyList<DivergenceRef> Evidence, string? Actor);
