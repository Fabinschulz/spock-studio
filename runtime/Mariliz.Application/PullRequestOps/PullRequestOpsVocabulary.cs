using Mariliz.Application.Execution;

namespace Mariliz.Application.PullRequestOps;

/// <summary>As seis operações que o Spock faz no provedor, sempre a pedido da pessoa e depois de uma confirmação própria.</summary>
public static class PrActions
{
    public const string Create = "create";
    public const string Update = "update";
    public const string Comment = "comment";
    public const string Approve = "approve";
    public const string RequestChanges = "request_changes";
    public const string Merge = "merge";

    public static readonly IReadOnlyList<string> All = [Create, Update, Comment, Approve, RequestChanges, Merge];

    /// <summary>As operações que mexem num pull request que já existe (têm número); só <c>create</c> parte de uma branch.</summary>
    public static bool NeedsNumber(string action) => action != Create;
}

public static class PrMergeMethods
{
    public const string Squash = "squash";
    public const string Merge = "merge";
    public const string Rebase = "rebase";

    public static readonly IReadOnlyList<string> All = [Squash, Merge, Rebase];
}

/// <summary>Pendente e bloqueada impedem a confirmação; a diferença é para a pessoa: pendente tem saída (esperar, atualizar), bloqueada não muda sozinha.</summary>
public static class PrPreconditionStatus
{
    public const string Ok = "ok";
    public const string Pending = "pending";
    public const string Blocked = "blocked";
}

/// <summary>
/// Quanto o Spock pergunta antes de escrever no provedor. Só existe <see cref="Always"/>: cada ação pede a própria confirmação, e o merge é sempre uma
/// confirmação separada, nunca encadeada a uma aprovação. Não há valor que dispense a pessoa nem que dispare a ação sozinha.
/// </summary>
public static class PrConfirmationLevels
{
    public const string Always = "always";

    public static readonly IReadOnlyList<string> All = [Always];
}

public static class PrLimits
{
    public const int MaxTitleChars = 256;
    public const int MaxBodyChars = 20_000;
    public const int MaxCommentChars = 8_000;
    public const int MaxBranchChars = 128;
    public const int MaxChecksShown = 20;

    /// <summary>Teto de cada chamada ao provedor; o pedido inteiro tem o prazo próprio do protocolo.</summary>
    public static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(20);

    public static readonly TimeSpan ConfirmationTtl = TimeSpan.FromMinutes(5);

    /// <summary>O merge vale menos: o estado do PR muda, e a pessoa tem de estar olhando para o resumo.</summary>
    public static readonly TimeSpan MergeConfirmationTtl = TimeSpan.FromMinutes(2);

    public const int MaxOpenConfirmations = 64;
}

/// <summary>Os códigos que a tela lê. Nenhum carrega texto, URL ou credencial vindos do provedor.</summary>
public static class PrErrors
{
    public const string PersonRequired = "PR_PERSON_REQUIRED";
    public const string InvalidInput = "PR_INVALID_INPUT";
    public const string SourceNotFound = "PR_SOURCE_NOT_FOUND";
    public const string ProviderUnsupported = "PR_PROVIDER_UNSUPPORTED";
    public const string ContentSecret = "PR_CONTENT_SECRET";
    public const string PreconditionFailed = "PR_PRECONDITION_FAILED";

    public const string ConfirmationNotFound = "PR_CONFIRMATION_NOT_FOUND";
    public const string ConfirmationExpired = "PR_CONFIRMATION_EXPIRED";
    public const string ConfirmationUsed = "PR_CONFIRMATION_USED";
    public const string ConfirmationMismatch = "PR_CONFIRMATION_MISMATCH";
    public const string ConfirmationRequired = "PR_CONFIRMATION_REQUIRED";

    public const string CredentialRejected = "PR_CREDENTIAL_REJECTED";
    public const string PermissionDenied = "PR_PERMISSION_DENIED";
    public const string SsoRequired = "PR_SSO_REQUIRED";
    public const string NotFound = "PR_NOT_FOUND";
    public const string BranchProtected = "PR_BRANCH_PROTECTED";
    public const string NotMergeable = "PR_NOT_MERGEABLE";
    public const string Conflict = "PR_CONFLICT";
    public const string ValidationFailed = "PR_VALIDATION_FAILED";
    public const string AlreadyExists = "PR_ALREADY_EXISTS";
    public const string NoChanges = "PR_NO_CHANGES";
    public const string RateLimited = "PR_RATE_LIMITED";
    public const string Network = "PR_NETWORK";
    public const string Timeout = "PR_TIMEOUT";
    public const string ProviderUnavailable = "PR_PROVIDER_UNAVAILABLE";
    public const string ProviderRejected = "PR_PROVIDER_REJECTED";
    public const string InvalidResponse = "PR_INVALID_RESPONSE";

    public static EngineException Invalid(string message) => new(InvalidInput, message);
}
