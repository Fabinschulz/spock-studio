namespace Mariliz.Application.Analysis.Parity;

public static class ParityMatchActions
{
    public const string Read = "read";
    public const string Run = "run";
}

public static class ParityMatchStates
{
    public const string Absent = "absent";
    public const string Ready = "ready";
    public const string Stale = "stale";
    public const string Unverified = "unverified";
    // Só existe deste lado: o runtime de IA não respondeu ou não conseguiu ler o arquivo do par.
    public const string Unknown = "unknown";

    internal static readonly string[] FromRuntime = [Absent, Ready, Stale, Unverified];
}

public static class ParityMatchChanges
{
    public const string None = "none";
    public const string Computed = "computed";
    public const string Recomputed = "recomputed";

    internal static readonly string[] All = [None, Computed, Recomputed];
}

/// <summary>Nenhum tipo diz "equivalente" nem "migrado": o casamento diz que o contrato coincide, não que as duas telas fazem a mesma coisa.</summary>
public static class ParityCorrespondenceKinds
{
    public const string Matched = "matched";
    public const string Conflicting = "conflicting";
    public const string Grouped = "grouped";
    public const string Candidate = "candidate";

    internal static readonly string[] All = [Matched, Conflicting, Grouped, Candidate];
}

public static class ParityEvidenceKinds
{
    public const string Route = "route";
    public const string Calls = "calls";
    public const string Shape = "shape";
    public const string Name = "name";

    internal static readonly string[] All = [Route, Calls, Shape, Name];
    // Só o contrato confirma: a forma do conjunto de chamadas e o nome abrem candidato e nada mais.
    internal static readonly string[] Contract = [Route, Calls];
}

/// <param name="Rules">A versão das regras de casamento de quem respondeu: um casamento guardado por outra versão sai como desatualizado.</param>
public sealed record ParityMatching(string State, string Change, string? ComputedAt, int Rules)
{
    /// <summary>Só o casamento conferido contra as revisões de hoje dos dois índices traz correspondências.</summary>
    public bool Valid => State == ParityMatchStates.Ready;
}

/// <param name="Method">O verbo, só em endpoint.</param>
/// <param name="Route">A rota sem o jeito de escrever o parâmetro de cada framework; nula quando o caminho não foi resolvido.</param>
public sealed record ParityCapabilityRef(string Id, string Kind, string? Method, string? Path, string? Route);

public sealed record ParityCall(string? Method, string? Host, string Path);

/// <param name="Count">Uma contagem (chamadas em comum ou que sobram, palavras em comum), nunca uma nota.</param>
/// <param name="VerbUnknown">Das chamadas em comum, quantas casaram só pelo caminho porque um lado não escreve o verbo.</param>
public sealed record ParityEvidence(string Kind, string Finding, string Confidence, int Count, int VerbUnknown, string? Legacy, string? Modern,
    IReadOnlyList<string> Tokens, IReadOnlyList<ParityCall> Calls, int Omitted);

/// <param name="Confidence">A menor classe entre as evidências que sustentam o tipo e as contrárias.</param>
/// <param name="Basis">As evidências que sustentam o tipo. Nome e forma só aparecem aqui em candidato.</param>
/// <param name="RivalsLegacy">Quantas outras capacidades do legado cobrem as mesmas chamadas: com rival, o contrato aponta um grupo e não um par.</param>
/// <param name="NotCompared">O que não pôde ser comparado neste par, para a ausência de evidência contrária não passar por concordância.</param>
public sealed record ParityCorrespondence(string Id, string Kind, string Confidence, IReadOnlyList<string> Basis, ParityCapabilityRef Legacy, ParityCapabilityRef Modern,
    IReadOnlyList<ParityEvidence> For, IReadOnlyList<ParityEvidence> Against, int RivalsLegacy, int RivalsModern, IReadOnlyList<string> NotCompared);

/// <summary>Capacidade que o contrato não casou com nenhuma do outro lado. Pode ter candidato ou conflito, e isso vai contado.</summary>
public sealed record ParityUnmatched(ParityCapabilityRef Capability, int Candidates, int Conflicting, int Calls);

/// <param name="CallsCut">Chamadas distintas que entraram na comparação (caminho resolvido, fora do núcleo comum do lado).</param>
/// <param name="CallsCore">Chamadas do núcleo comum, que quase toda capacidade alcança e por isso não distinguem nenhuma.</param>
public sealed record ParitySideCapabilities(int Capabilities, int Pages, int Layouts, int Endpoints, int Others, int Routed, int WithCalls, int Paired, int Unmatched,
    int CallsCut, int CallsCore, int CallsUnresolved, int CallsWithoutVerb, int SurveySpots, bool PopulationCut);

/// <param name="RouteOnly">Correspondências casadas só pela rota, sem chamada que confirmasse ou negasse.</param>
public sealed record ParityMatchCounts(int Correspondences, int Matched, int Conflicting, int Grouped, int Candidate, int ByRoute, int ByCalls, int ByShape, int ByName, int RouteOnly);

/// <param name="Correspondences">Quantas correspondências ficaram fora desta resposta por causa do limite pedido.</param>
/// <param name="BeyondCeiling">Quantas o cálculo deixou de guardar por passar do teto do motor.</param>
public sealed record ParityMatchCut(int Limit, int Correspondences, int UnmatchedLegacy, int UnmatchedModern, int Ceiling, int BeyondCeiling);

/// <summary>
/// O casamento determinístico de um par. Cada correspondência traz as evidências a favor, as contrárias e a menor classe; nenhum campo é
/// probabilidade, nota ou percentual de migração, e nenhuma correspondência diz que as duas telas são equivalentes. Fora do estado "ready" as
/// listas vêm vazias e a limitação diz o motivo. <see cref="BlindSpots"/> nunca vem vazia.
/// </summary>
/// <param name="Answered">Falso quando o runtime de IA não respondeu: os estados ficam "unknown" e a limitação diz o motivo.</param>
public sealed record ParityMatchReport(string PairId, string Action, bool Answered, string? GeneratedAt, ParitySide Legacy, ParitySide Modern, ParitySpace Space,
    ParityMatching Matching, ParitySideCapabilities? LegacyCapabilities, ParitySideCapabilities? ModernCapabilities, ParityMatchCounts? Counts,
    IReadOnlyList<ParityCorrespondence> Correspondences, IReadOnlyList<ParityUnmatched> UnmatchedLegacy, IReadOnlyList<ParityUnmatched> UnmatchedModern, ParityMatchCut Cut,
    IReadOnlyList<ParityBlindSpot> BlindSpots, IReadOnlyList<ParityLimitation> Limitations);
