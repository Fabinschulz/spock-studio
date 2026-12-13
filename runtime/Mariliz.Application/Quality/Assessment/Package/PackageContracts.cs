namespace Mariliz.Application.Quality.Assessment.Package;

/// <summary>Um comentário livre da pessoa sobre o passo de um cenário, gravado já sem o que for segredo.</summary>
public sealed record EvidenceComment(string ScenarioId, int StepIndex, string Text, DateTimeOffset At);

/// <summary>Os comentários de uma execução. Cada arquivo diz de qual execução é: uma nova execução troca as evidências, e os comentários da anterior deixam de valer.</summary>
public sealed record EvidenceCommentFile(string RunId, IReadOnlyList<EvidenceComment> Comments);

public sealed record EvidenceCommentSet(IReadOnlyList<EvidenceComment> Comments, bool Redacted);

public interface IEvidenceCommentStore
{
    EvidenceCommentFile? Find(string projectId, string assessmentId);

    void Save(string projectId, string assessmentId, EvidenceCommentFile file);
}

/// <summary>A pasta Downloads da pessoa. Quem a resolve é o sistema operacional: ela pode estar redirecionada para outro disco.</summary>
public interface IDownloadsFolder
{
    string Resolve();
}

/// <summary>Um arquivo que ficou de fora do pacote, e por quê. Aparece no manifesto e na tela: o que falta num pacote nunca some em silêncio.</summary>
public sealed record PackageOmission(string File, string Reason);

public sealed record PackagePreview(
    string EnvironmentKind,
    bool NonLocal,
    int Files,
    int Images,
    int Comments,
    long Bytes,
    string Folder,
    IReadOnlyList<PackageOmission> Omitted);

public sealed record PackageResult(string FileName, string Path, long Bytes, string Sha256, int Files, bool NonLocal, IReadOnlyList<PackageOmission> Omitted);

public static class PackageErrors
{
    public const string NoResult = "PACKAGE_NO_RESULT";
    public const string Running = "PACKAGE_RUNNING";
    public const string TooLarge = "PACKAGE_TOO_LARGE";
    public const string NeedsAcknowledgement = "PACKAGE_NEEDS_ACKNOWLEDGEMENT";
    public const string DownloadsUnavailable = "PACKAGE_DOWNLOADS_UNAVAILABLE";
    public const string CommentTarget = "EVIDENCE_COMMENT_TARGET_NOT_FOUND";
    public const string CommentTooLong = "EVIDENCE_COMMENT_TOO_LONG";
}

public static class PackageReasons
{
    public const string HashMismatch = "hash_mismatch";
    public const string SecretFound = "secret_found";
}
