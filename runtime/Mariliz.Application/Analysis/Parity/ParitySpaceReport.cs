namespace Mariliz.Application.Analysis.Parity;

public static class ParityActions
{
    public const string Status = "status";
    public const string Open = "open";
    public const string Drop = "drop";
}

public static class ParityRoles
{
    public const string Legacy = "legacy";
    public const string Modern = "modern";
}

public static class ParityIndexStates
{
    public const string Read = "read";
    public const string Missing = "missing";
    public const string SchemaMismatch = "schema_mismatch";
    public const string Unavailable = "unavailable";
    public const string Skipped = "skipped";
    // Só existe deste lado: o runtime de IA não respondeu, então nada se sabe do índice.
    public const string Unknown = "unknown";

    internal static readonly string[] FromRuntime = [Read, Missing, SchemaMismatch, Unavailable, Skipped];
}

public static class ParitySpaceStates
{
    public const string Absent = "absent";
    public const string Ready = "ready";
    public const string Stale = "stale";
    public const string Unverified = "unverified";
    // Só existe deste lado: o runtime de IA não respondeu ou não conseguiu ler o arquivo do par.
    public const string Unknown = "unknown";

    internal static readonly string[] FromRuntime = [Absent, Ready, Stale, Unverified];
}

public static class ParitySpaceChanges
{
    public const string None = "none";
    public const string Created = "created";
    public const string Rebuilt = "rebuilt";
    public const string Dropped = "dropped";

    internal static readonly string[] All = [None, Created, Rebuilt, Dropped];
}

/// <param name="GraphRevision">Nulo quando o lado não foi lido ou o índice ainda não registrou revisão.</param>
/// <param name="SchemaVersion">A versão do esquema do índice encontrado; nula quando não há índice ou ele não abriu.</param>
public sealed record ParitySide(string ProjectId, string Index, int? GraphRevision, int? SchemaVersion, int Files);

/// <param name="RecordedLegacy">A revisão do grafo do legado que o espaço guardou ao ser aberto; nula sem espaço.</param>
/// <param name="StaleChecked">Verdadeiro só quando o espaço existe e os dois lados foram lidos.</param>
/// <param name="StaleSides">Os lados cuja revisão já não é a gravada: o que o espaço guarda não vale até ser refeito.</param>
public sealed record ParitySpace(string State, string Change, string? CreatedAt, int? RecordedLegacy, int? RecordedModern, bool StaleChecked, IReadOnlyList<string> StaleSides)
{
    public bool Exists => State is ParitySpaceStates.Ready or ParitySpaceStates.Stale or ParitySpaceStates.Unverified;

    /// <summary>Só o espaço conferido contra as revisões de hoje dos dois índices pode sustentar uma comparação.</summary>
    public bool Valid => State == ParitySpaceStates.Ready;
}

/// <param name="Where">O lado do par (legacy ou modern); nulo quando vale para a comparação inteira. Nunca um caminho.</param>
public sealed record ParityBlindSpot(string Kind, string Detail, string? Where);

public sealed record ParityLimitation(string Code, string Message, string? Side);

/// <summary>
/// O estado do espaço de comparação de um par. Nesta versão não traz correspondência nenhuma entre legado e moderno, e nenhum campo é
/// percentual ou nota de migração. <see cref="BlindSpots"/> nunca vem vazia.
/// </summary>
/// <param name="Answered">Falso quando o runtime de IA não respondeu: os estados ficam "unknown" e a limitação diz o motivo.</param>
public sealed record ParitySpaceReport(string PairId, string Action, bool Answered, string? GeneratedAt, ParitySide Legacy, ParitySide Modern, ParitySpace Space,
    IReadOnlyList<ParityBlindSpot> BlindSpots, IReadOnlyList<ParityLimitation> Limitations);
