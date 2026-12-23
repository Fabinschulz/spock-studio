namespace Mariliz.Application.Registry;

public static class KnowledgeKinds
{
    public const string Pattern = "pattern";
    public const string KnownProblem = "known-problem";
    public const string BusinessRule = "business-rule";
    public const string Convention = "convention";

    public static readonly IReadOnlyList<string> All = [Pattern, KnownProblem, BusinessRule, Convention];

    public static string Label(string kind) => kind switch
    {
        Pattern => "padrão",
        KnownProblem => "problema conhecido",
        BusinessRule => "regra de negócio",
        _ => "convenção"
    };
}

// Nada é apagado: recusar um candidato e invalidar um conhecimento levam ao mesmo estado, com a nota de quem decidiu.
public static class KnowledgeStates
{
    public const string Candidate = "candidate";
    public const string Valid = "valid";
    public const string Superseded = "superseded";
    public const string Invalidated = "invalidated";
}

public static class KnowledgeFreshness
{
    public const string Fresh = "fresh";
    public const string Stale = "stale";
    public const string AnchorMissing = "anchor_missing";
}

// O hash é o do arquivo no instante em que a pessoa viu o conhecimento; pasta não tem hash.
public sealed record KnowledgeAnchor(string Path, string? Hash)
{
    /// <summary>O mesmo caminho, um arquivo ancorado dentro da pasta pedida ou uma pasta ancorada que contém o caminho pedido.</summary>
    public bool Touches(string path) =>
        string.Equals(Path, path, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(Path.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase)
        || Path.StartsWith(path.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);
}

// Quem propôs: a funcionalidade (ou a pessoa), a execução e o modelo, quando houve um.
public sealed record KnowledgeOrigin(string Source, string? RunId, string? Model);

public sealed record KnowledgeEntry(
    string Id,
    string ProjectId,
    string Kind,
    string Title,
    string Text,
    string State,
    string Classification,
    IReadOnlyList<KnowledgeAnchor> Anchors,
    string? Supersedes,
    string? SupersededBy,
    IReadOnlyList<string> ConflictsWith,
    KnowledgeOrigin Origin,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? DecidedAt,
    string? DecisionNote,
    bool Shareable);

public interface IKnowledgeStore
{
    IReadOnlyList<KnowledgeEntry> List(string projectId);
    KnowledgeEntry? Get(string projectId, string entryId);
    void Save(KnowledgeEntry entry);
}
