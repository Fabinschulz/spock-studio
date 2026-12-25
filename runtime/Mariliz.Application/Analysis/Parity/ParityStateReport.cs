namespace Mariliz.Application.Analysis.Parity;

/// <summary>
/// Os nove estados de paridade de uma capacidade do legado. "Implementado, não validado" não é um décimo estado: é <see cref="Implemented"/> com
/// a validação <see cref="ParityValidations.NotValidated"/> ao lado. Nenhum estado diz "equivalente" nem "migrado".
/// </summary>
public static class ParityStates
{
    public const string Implemented = "implemented";
    public const string Partial = "partial";
    public const string NotImplemented = "not_implemented";
    public const string DifferentBehavior = "different_behavior";
    public const string Replaced = "replaced";
    public const string DependencyNotMigrated = "dependency_not_migrated";
    public const string RuleNotIdentified = "rule_not_identified";
    public const string NeedsHumanValidation = "needs_human_validation";
    public const string NotApplicable = "not_applicable";

    internal static readonly string[] All =
        [Implemented, Partial, NotImplemented, DifferentBehavior, Replaced, DependencyNotMigrated, RuleNotIdentified, NeedsHumanValidation, NotApplicable];
    // Os que afirmam que a responsabilidade está no destino: só eles saem com a validação.
    internal static readonly string[] Present = [Implemented, Partial, Replaced];
    // Os que só saem de um fato que o motor não lê (dependência, regra). "Comportamento diferente" sai do cenário observado, que o motor manda.
    internal static readonly string[] NotRead = [DependencyNotMigrated, RuleNotIdentified];
}

public static class ParityValidations
{
    public const string Validated = "validated";
    public const string NotValidated = "not_validated";

    internal static readonly string[] All = [Validated, NotValidated];
}

/// <summary>A classe de evidência que sustenta o estado: comportamento, contrato, dados, estrutura, texto, declaração da pessoa, regra, ou nenhuma.</summary>
public static class ParitySustainedBy
{
    public const string Behavior = "behavior";
    public const string Declaration = "declaration";
    public const string None = "none";

    internal static readonly string[] All = [Behavior, "contract", "data", "structure", "text", Declaration, "rule", None];
}

public static class ParityCounterpartKinds
{
    // O par que só a pessoa apontou: o casamento não o propôs.
    public const string Declared = "declared";

    internal static readonly string[] All = [.. ParityCorrespondenceKinds.All, Declared];
}

public static class ParityCounterpartRoles
{
    public const string Sustains = "sustains";
    public const string Open = "open";
    public const string Refused = "refused";

    internal static readonly string[] All = [Sustains, Open, Refused];
}

public static class ParityStateReasons
{
    public const string EvidenceConflict = "evidence_conflict";
    public const string ScenarioFailed = "scenario_failed";
    public const string CallsUncovered = "calls_uncovered";
    public const string NoCounterpart = "no_counterpart";

    internal static readonly string[] All =
    [
        "declared_not_applicable", "declared_replaced", EvidenceConflict, ScenarioFailed, "rule_unmatched", CallsUncovered, "sustained", "dependency_absent",
        "only_ambiguous", "all_refused", NoCounterpart
    ];
}

public static class ParityDeclarationEffects
{
    public const string Applied = "applied";
    public const string Idle = "idle";
    public const string Overridden = "overridden";
    public const string Orphaned = "orphaned";

    internal static readonly string[] All = [Applied, Idle, Overridden, Orphaned];
}

public sealed record ParityObserved(int Passed, int Failed);

/// <summary>Uma capacidade do moderno ligada à do legado, pela correspondência do casamento ou só pela declaração da pessoa.</summary>
/// <param name="Correspondence">O id da correspondência do casamento; nulo no par que só a pessoa apontou.</param>
/// <param name="Role">"sustains" (casada e não recusada, ou confirmada pela pessoa), "open" (conflito, grupo ou candidato sem declaração) ou "refused".</param>
/// <param name="Observed">Os cenários observados neste par; nulo quando nenhum foi lido.</param>
public sealed record ParityCounterpart(ParityCapabilityRef Modern, string? Correspondence, string Kind, string Role, string Confidence, IReadOnlyList<string> Basis,
    string? Declaration, string? Verdict, ParityObserved? Observed, IReadOnlyList<ParityEvidence> For, IReadOnlyList<ParityEvidence> Against, IReadOnlyList<string> NotCompared);

/// <param name="Truncated">Verdadeiro quando alguma lista guardada foi cortada: pode faltar mais do que o listado.</param>
public sealed record ParityMissing(IReadOnlyList<ParityCall> Calls, bool Truncated);

public sealed record ParityDependency(string Kind, string Name, string Confidence);

/// <param name="Validation">Só nos estados que afirmam presença no destino; nulo nos outros.</param>
/// <param name="Reason">A linha da tabela de decisão que decidiu o estado.</param>
/// <param name="Confidence">A menor classe; nula só quando a capacidade não tem correspondência nenhuma.</param>
/// <param name="Contested">A declaração da pessoa contradiz a evidência, que continua listada.</param>
/// <param name="Declaration">A declaração sobre a capacidade (substituída ou não aplicável) que decidiu.</param>
/// <param name="Missing">As chamadas do legado que nenhum par que sustenta cobre.</param>
public sealed record ParityStateItem(ParityCapabilityRef Capability, string State, string? Validation, string Reason, string? Confidence, string SustainedBy, bool Contested,
    string? Declaration, ParityObserved Observed, IReadOnlyList<ParityCounterpart> Counterparts, ParityMissing Missing, IReadOnlyList<ParityDependency> Dependencies,
    IReadOnlyList<string> Rules);

public sealed record ParityStateCount(string State, int Total, int Validated, int NotValidated);

public sealed record ParityCount(string Name, int Count);

public sealed record ParityDeclarationCounts(int Received, int Applied, int Idle, int Overridden, int Orphaned);

/// <summary>
/// A distribuição, em contagens de capacidades do legado: por estado (com a validação), por classe de evidência e por menor classe. Não há total
/// "migrado" nem percentual.
/// </summary>
/// <param name="ModernOnly">Capacidades do moderno que nenhum par em pé aponta.</param>
public sealed record ParityStateSummary(int Capabilities, IReadOnlyList<ParityStateCount> ByState, IReadOnlyList<ParityCount> ByEvidence, IReadOnlyList<ParityCount> ByConfidence,
    int Contested, ParityDeclarationCounts Declarations, int ModernOnly);

/// <param name="Missing">O lado cuja capacidade não existe na revisão lida; só a declaração órfã tem algum.</param>
public sealed record ParityDeclarationEffect(string Id, string Effect, IReadOnlyList<string> Missing);

public sealed record ParityStateCut(int Limit, int Items, int ModernOnly);

/// <summary>
/// Os estados de paridade de um par e o relatório deles. São recalculados a cada leitura a partir do casamento guardado e das declarações da
/// pessoa. Fora do casamento "ready" nada é classificado, <see cref="Summary"/> vem nulo e a limitação diz o motivo. Nenhum campo é
/// probabilidade, nota ou percentual de migração. <see cref="BlindSpots"/> nunca vem vazia.
/// </summary>
/// <param name="Answered">Falso quando o runtime de IA não respondeu: os estados ficam "unknown" e a limitação diz o motivo.</param>
/// <param name="Rules">A versão da tabela de decisão de quem respondeu.</param>
public sealed record ParityStateReport(string PairId, bool Answered, string? GeneratedAt, ParitySide Legacy, ParitySide Modern, ParitySpace Space, ParityMatching Matching,
    int Rules, ParityStateSummary? Summary, IReadOnlyList<ParityStateItem> Items, IReadOnlyList<ParityCapabilityRef> ModernOnly,
    IReadOnlyList<ParityDeclarationEffect> Declarations, ParityStateCut Cut, IReadOnlyList<ParityBlindSpot> BlindSpots, IReadOnlyList<ParityLimitation> Limitations);
