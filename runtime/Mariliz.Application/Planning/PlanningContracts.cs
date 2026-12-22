using System.Text.Json.Serialization;

namespace Mariliz.Application.Planning;

/// <summary>A versão do formato do plano gravado. Um registro de outra versão não é lido.</summary>
public static class PlanContract
{
    public const string Version = "planning.plan.v1";
}

public static class PlanLimits
{
    public const int MaxItems = 100;
    public const int MaxTextChars = 20_000;
    public const int MaxLinksPerItem = 50;
    public const int MaxListEntries = 50;
    public const int MaxHistory = 500;
    public const int DefaultParallel = 2;
    public const int MaxParallel = 8;
    /// <summary>Quantas tarefas concluídas do mesmo tipo o histórico precisa ter para o plano estimar esforço.</summary>
    public const int MinEffortSamples = 5;
}

/// <summary>O que a ligação diz sobre a ordem: <c>blocks</c> e <c>depends</c> ordenam, o resto só relaciona.</summary>
public static class PlanLinkKinds
{
    public const string Blocks = "blocks";
    public const string Depends = "depends";
    public const string Duplicates = "duplicates";
    public const string Relates = "relates";

    public const string Outward = "outward";
    public const string Inward = "inward";
}

public static class StatusCategories
{
    public const string Todo = "todo";
    public const string InProgress = "in_progress";
    public const string Done = "done";
    public const string Unknown = "unknown";
}

/// <summary>Uma ligação do item com outro, como o tracker a declara.</summary>
/// <param name="Type"><c>blocks</c>, <c>depends</c>, <c>duplicates</c> ou <c>relates</c>.</param>
/// <param name="Direction"><c>outward</c>: este item é o sujeito ("este bloqueia o outro"); <c>inward</c>: o outro é o sujeito ("o outro bloqueia este").</param>
/// <param name="StatusCategory">Onde o outro item está (<c>todo</c>, <c>in_progress</c>, <c>done</c>, <c>unknown</c>); só importa quando ele está fora da seleção.</param>
public sealed record PlanLinkInput(string Type, string Direction, string Key, string? Status, string StatusCategory);

/// <summary>Um item de trabalho da seleção. Tudo o que o tracker não informou fica vazio: o plano não preenche o que não sabe.</summary>
public sealed record PlanItemInput(
    string Key,
    string Title,
    string Type,
    string Priority,
    string Status,
    string StatusCategory,
    string Text,
    IReadOnlyList<string> Labels,
    IReadOnlyList<string> Components,
    string? ParentKey,
    IReadOnlyList<string> Subtasks,
    IReadOnlyList<PlanLinkInput> Links,
    IReadOnlyList<string> Criteria);

/// <summary>Uma tarefa já concluída de que o esforço real é conhecido; é a única base da estimativa.</summary>
public sealed record EffortSample(string Type, double Hours);

public sealed record PlanOptions(int MaxParallel, IReadOnlyList<EffortSample> History);

/// <summary>A entrada normalizada: itens por chave, opções com padrão. É o que se grava ao lado do plano para o ajuste de seleção.</summary>
public sealed record PlanInput(IReadOnlyList<PlanItemInput> Items, PlanOptions Options);

// ---------------------------------------------------------------------------------------------------------------------------------
// Saída
// ---------------------------------------------------------------------------------------------------------------------------------

public static class EvidenceBasis
{
    /// <summary>O tracker disse (link, pai, subtarefa).</summary>
    public const string Declared = "declared";

    /// <summary>O motor conferiu no projeto (o caminho citado existe).</summary>
    public const string Observed = "observed";

    /// <summary>Palpite: veio de busca no índice, de palavra no texto ou de módulo em comum. Pode estar errado.</summary>
    public const string Inferred = "inferred";
}

public static class EvidenceKinds
{
    public const string TrackerLink = "tracker_link";
    public const string Parent = "parent";
    public const string TextMention = "text_mention";
    public const string CitedFile = "cited_file";
    public const string IndexFile = "index_file";
    public const string ImpactedFile = "impacted_file";
    public const string SharedModule = "shared_module";
    public const string SharedComponent = "shared_component";
    public const string SharedContract = "shared_contract";
    public const string OutsideSelection = "outside_selection";
    public const string MissingInfo = "missing_info";
    public const string Cycle = "cycle";
    public const string Isolation = "isolation";
    public const string Keyword = "keyword";
    public const string History = "history";
}

public sealed record PlanEvidence(string Kind, string Basis, string Detail);

public static class EdgeKinds
{
    /// <summary>Pré-requisito declarado ou citado: <c>From</c> termina antes de <c>To</c> começar.</summary>
    public const string Dependency = "dependency";

    /// <summary>A subtarefa antes do pai.</summary>
    public const string Parent = "parent";

    public const string SharedFile = "shared_file";
    public const string SharedContract = "shared_contract";
    public const string SharedModule = "shared_module";
    public const string Related = "related";
}

/// <param name="Ordered">Verdadeiro: <c>From</c> precisa terminar antes de <c>To</c>. Falso: a relação não tem ordem própria (<c>From</c> e <c>To</c> estão em ordem alfabética).</param>
/// <param name="Conflict">Verdadeiro: dois itens que mexem no mesmo arquivo ou contrato; o plano nunca os põe em paralelo.</param>
public sealed record PlanEdge(string From, string To, string Kind, bool Ordered, bool Conflict, IReadOnlyList<PlanEvidence> Evidence);

public sealed record PlanCycle(IReadOnlyList<string> Keys, IReadOnlyList<PlanEvidence> Evidence);

public static class PlanClasses
{
    public const string Independent = "independent";
    public const string Dependent = "dependent";
    public const string Related = "related";
    public const string Conflicting = "conflicting";
    public const string Blocked = "blocked";
}

public static class BlockerKinds
{
    public const string OpenDependencyOutside = "open_dependency_outside_selection";
    public const string DependencyBlocked = "dependency_blocked";
    public const string MissingInformation = "missing_information";
    public const string NoCriteria = "no_acceptance_criteria";
    public const string Cycle = "dependency_cycle";
}

public sealed record PlanBlocker(string Kind, string Reason, IReadOnlyList<PlanEvidence> Evidence);

/// <param name="Path">Arquivo do projeto, relativo à raiz.</param>
/// <param name="Distance">Quantos saltos o separam do arquivo citado (1 é dependente direto).</param>
/// <param name="Strength">Uma faixa de <c>ImpactStrength</c> (<c>strong</c>, <c>probable</c> ou <c>possible</c>): nunca probabilidade.</param>
public sealed record PlanImpactFile(string Path, int Distance, string Strength);

/// <summary>Uma coisa que o mapa não vê, com o texto que o motor deu; o <c>Where</c> é um arquivo ou uma linguagem, quando o ponto cego tem lugar.</summary>
public sealed record PlanBlindSpot(string Kind, string Detail, string? Where);

/// <param name="Depth">Até quantos saltos o mapa foi percorrido: um dependente a dois saltos não é o mesmo achado que um direto.</param>
/// <param name="Omitted">Quantos arquivos os tetos do motor e deste plano deixaram de fora; a lista de dependentes é só o começo quando é maior que zero.</param>
/// <param name="StaleChecked">O motor conferiu com o disco o que mudou depois da indexação; falso diz que não se sabe.</param>
/// <param name="StaleFiles">Quantos arquivos citados ou alcançados mudaram depois da indexação (o mapa deles pode estar velho).</param>
/// <param name="Dependents">Os mesmos arquivos de <see cref="PlanFiles.Impacted"/>, com a distância e a força de cada um.</param>
public sealed record PlanReach(int Depth, int? GraphRevision, int Omitted, bool StaleChecked, int StaleFiles, IReadOnlyList<PlanImpactFile> Dependents);

/// <param name="Cited">Caminhos que o texto do item cita e que existem no projeto (e que as regras de conhecimento deixam ler).</param>
/// <param name="CitedMissing">Caminhos citados que não existem no projeto.</param>
/// <param name="Probable">Arquivos que a busca no índice do projeto devolveu para o texto do item. É palpite.</param>
/// <param name="Impacted">Arquivos que dependem dos citados pelo mapa do índice, sem os testes (que vão em <paramref name="Tests"/>). É palpite.</param>
/// <param name="Tests">Os testes que o mapa liga aos citados, do mais perto e firme ao mais longe. Vazio quando o mapa respondeu e não achou teste; nulo quando o mapa não foi lido.</param>
/// <param name="BlindSpots">O que o mapa não vê para estes arquivos. Presente em toda resposta em que o mapa foi lido, nunca vazio.</param>
/// <param name="Reach">Profundidade, corte e arquivos velhos da leitura do mapa.</param>
public sealed record PlanFiles(
    IReadOnlyList<string> Cited, IReadOnlyList<string> CitedMissing, IReadOnlyList<string> Probable, IReadOnlyList<string> Impacted,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<PlanImpactFile>? Tests = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<PlanBlindSpot>? BlindSpots = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PlanReach? Reach = null);

public static class RiskKinds
{
    public const string Migration = "migration";
    public const string PublicContract = "public_contract";
    public const string SharedFile = "shared_file";
    public const string NoCriteria = "no_criteria";
    public const string MissingInformation = "missing_information";
    public const string Cycle = "cycle";
    public const string Blocked = "blocked_dependency";
    public const string DependencyMention = "dependency_mention_outside_selection";
    public const string PossibleDuplicate = "possible_duplicate";
    public const string AlreadyDone = "already_done";
    public const string NoCodeSignal = "no_code_signal";
    public const string CitedMissing = "cited_file_missing";
}

public static class RiskLevels
{
    public const string Low = "low";
    public const string Medium = "medium";
    public const string High = "high";
}

public sealed record PlanRisk(string Kind, string Level, string Detail, IReadOnlyList<PlanEvidence> Evidence);

public static class EstimateStatus
{
    public const string Estimated = "estimated";
    public const string NotEstimated = "not_estimated";
}

/// <param name="Hours">Mediana do esforço das tarefas concluídas do mesmo tipo; nulo quando não estimado.</param>
/// <param name="Low">Primeiro quartil do mesmo histórico; nulo quando não estimado.</param>
/// <param name="High">Terceiro quartil do mesmo histórico; nulo quando não estimado.</param>
public sealed record PlanEstimate(string Status, string Reason, string? Method, int Samples, double? Hours, double? Low, double? High);

public sealed record PlanParallel(bool Allowed, string Reason);

public sealed record PlanItem(
    string Key,
    string Title,
    string Type,
    string Priority,
    string Area,
    string Classification,
    IReadOnlyList<string> Also,
    string Reason,
    IReadOnlyList<PlanEvidence> Evidence,
    IReadOnlyList<PlanBlocker> Blockers,
    IReadOnlyList<string> DependsOn,
    IReadOnlyList<string> Enables,
    IReadOnlyList<string> ConflictsWith,
    IReadOnlyList<string> RelatedTo,
    PlanFiles Files,
    IReadOnlyList<string> Modules,
    PlanParallel Parallel,
    IReadOnlyList<PlanRisk> Risks,
    PlanEstimate Estimate);

public sealed record PlanPhaseGroup(string Area, IReadOnlyList<string> Items);

/// <param name="Index">De 1 em diante; nasce da camada do grafo, não de uma lista fixa de fases.</param>
public sealed record PlanPhase(int Index, string Title, string Reason, IReadOnlyList<string> Items, IReadOnlyList<PlanPhaseGroup> Groups);

public static class StepModes
{
    public const string Parallel = "parallel";
    public const string Sequence = "sequence";
}

/// <param name="Checks">O que o motor conferiu para decidir (por exemplo, "sem aresta entre ABC-1 e ABC-2").</param>
public sealed record PlanStep(int Index, int Phase, string Mode, IReadOnlyList<string> Items, string Reason, IReadOnlyList<string> Checks, IReadOnlyList<PlanEvidence> Evidence);

public sealed record PlanIsolation(bool Available, string Reason);

public sealed record PlanSchedule(int MaxParallel, PlanIsolation Isolation, IReadOnlyList<PlanStep> Steps);

/// <param name="Indexed">O índice do projeto respondeu; sem ele os arquivos prováveis e os impactados não existem.</param>
public sealed record PlanCodeInfo(bool Indexed, IReadOnlyList<string> Limitations);

/// <summary>
/// O que o cálculo concluiu. É determinístico: a mesma entrada e os mesmos sinais de código dão o mesmo conteúdo, e o hash dele é o que a
/// aprovação liga. Nada aqui vem de modelo.
/// </summary>
public sealed record PlanContent(
    string InputHash,
    IReadOnlyList<string> Selection,
    IReadOnlyList<PlanItem> Items,
    IReadOnlyList<PlanEdge> Edges,
    IReadOnlyList<PlanCycle> Cycles,
    IReadOnlyList<PlanPhase> Phases,
    IReadOnlyList<string> Blocked,
    IReadOnlyList<string> Done,
    PlanSchedule Schedule,
    IReadOnlyList<PlanRisk> Risks,
    PlanEstimate Estimate,
    PlanCodeInfo Code,
    IReadOnlyList<string> Limitations);

// ---------------------------------------------------------------------------------------------------------------------------------
// Versões
// ---------------------------------------------------------------------------------------------------------------------------------

public static class PlanStatuses
{
    public const string Proposed = "proposed";
    public const string Approved = "approved";
    public const string Superseded = "superseded";
}

public sealed record PlanEvent(DateTimeOffset At, string Status, string Note);

/// <summary>Uma versão do plano. O conteúdo e o hash nunca mudam depois de gravados; só o estado e os eventos andam.</summary>
/// <param name="ParentVersion">A versão de que esta saiu quando a seleção mudou; nulo na primeira.</param>
/// <param name="ApprovedHash">O hash que a pessoa aprovou; só confere com <paramref name="ContentHash"/> se nada mudou desde então.</param>
/// <param name="SupersededBy">A versão que a substituiu; nulo enquanto for a mais recente.</param>
public sealed record PlanVersionRecord(
    string Contract,
    string PlanId,
    string ProjectId,
    int Version,
    int? ParentVersion,
    string Status,
    string ContentHash,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ApprovedAt,
    string? ApprovedHash,
    int? SupersededBy,
    PlanInput Input,
    PlanContent Content,
    IReadOnlyList<PlanEvent> Events);

public sealed record PlanVersionSummary(
    string PlanId, int Version, int? ParentVersion, string Status, string ContentHash, DateTimeOffset CreatedAt, DateTimeOffset? ApprovedAt,
    int? SupersededBy, IReadOnlyList<string> Selection, int Blocked, int Phases);

/// <param name="Created">Falso quando a entrada era a mesma de uma versão que já existia: nada foi duplicado.</param>
public sealed record PlanOutcome(PlanVersionRecord Plan, bool Created);
