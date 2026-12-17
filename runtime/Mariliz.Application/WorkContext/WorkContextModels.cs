using Mariliz.Application.Integrations;
using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.WorkContext;

/// <summary>De onde a pessoa que lê pode conferir cada fato do contexto, e quanto ele vale.</summary>
public static class ContextConfidence
{
    /// <summary>Lido agora da fonte (o git da pasta) ou gravado pela fonte na última sincronização.</summary>
    public const string Confirmed = "confirmed";

    /// <summary>Ligado por convenção (a chave da tarefa no nome da branch): vale como pista, não como prova.</summary>
    public const string Inferred = "inferred";
}

/// <summary>Em torno de que o contexto está: a pergunta "da atividade atual" muda de sentido conforme o escopo.</summary>
public static class WorkScopes
{
    public const string PullRequest = "pull_request";
    public const string Branch = "branch";
    public const string DefaultBranch = "default_branch";
    public const string NoRepository = "no_repository";
}

/// <param name="Source">git, github ou jira.</param>
/// <param name="AsOf">Quando o fato foi lido (git) ou sincronizado (provedor); nulo se a fonte não diz.</param>
public sealed record ContextOrigin(string Source, string Label, DateTimeOffset? AsOf, string Confidence);

/// <param name="State">repository, not-repository ou git-unavailable (<see cref="GitStates"/>).</param>
/// <param name="Base">A referência com que a branch foi comparada; nulo quando não há base.</param>
public sealed record GitContext(
    ContextOrigin Origin,
    string State,
    string? Branch,
    string? Base,
    int Staged,
    int Modified,
    int Untracked,
    int Conflicted,
    int? Ahead,
    int? Behind,
    IReadOnlyList<GitCommitSummary> Commits,
    int CommitsTotal,
    IReadOnlyList<string> ChangedFiles,
    int ChangedFilesTotal);

/// <param name="MatchedBy">branch: a cabeça do pull request é a branch atual.</param>
/// <param name="Checks">Nulo quando a credencial não alcançou os checks (não é o mesmo que "não há checks").</param>
public sealed record PullRequestContext(
    ContextOrigin Origin,
    string IntegrationId,
    string Provider,
    string Number,
    string Title,
    string State,
    string Url,
    string HeadBranch,
    string BaseBranch,
    bool Draft,
    string? MergeableState,
    IReadOnlyList<PullRequestReview> Reviews,
    IReadOnlyList<string> RequestedReviewers,
    IReadOnlyList<PullRequestCheck>? Checks,
    string? CombinedStatus,
    string MatchedBy);

/// <param name="MatchedBy">branch ou title: onde a chave da tarefa apareceu.</param>
/// <param name="BlockedBy">As chaves dos itens que o provedor diz bloquearem esta tarefa; vazio quando o vínculo foi lido e não há, ou não foi lido.</param>
public sealed record TaskContext(
    ContextOrigin Origin,
    string IntegrationId,
    string Provider,
    string Key,
    string Title,
    string Status,
    string StatusCategory,
    string Url,
    IReadOnlyList<string> Labels,
    IReadOnlyList<string> BlockedBy,
    string MatchedBy);

/// <param name="State">linked (vinculada), not_linked (nenhuma fonte deste tipo no projeto) ou attention (vinculada, mas a conexão não responde).</param>
/// <param name="SyncedAt">A última sincronização completa; nulo se nunca houve.</param>
public sealed record IntegrationContext(string Provider, string State, DateTimeOffset? SyncedAt, string? Detail);

/// <summary>O que o contexto não conseguiu dizer, e por quê. Nada some em silêncio.</summary>
public sealed record ContextGap(string Code, string Message);

/// <summary>
/// O retrato consolidado do trabalho em andamento no projeto: git, pull request e tarefa, cada um com origem, data e confiança.
/// Quem pergunta pela "atividade atual" lê isto em vez de redescobrir a branch e a PR por conta própria.
/// </summary>
public sealed record ActiveWork(
    string ProjectId,
    string ProjectName,
    string Scope,
    DateTimeOffset ReadAt,
    GitContext? Git,
    PullRequestContext? PullRequest,
    TaskContext? Task,
    IReadOnlyList<IntegrationContext> Integrations,
    IReadOnlyList<ContextGap> Gaps);

public static class ContextGapCodes
{
    public const string GitUnavailable = "GIT_UNAVAILABLE";
    public const string NotRepository = "NOT_REPOSITORY";
    public const string DetachedHead = "DETACHED_HEAD";
    public const string SyncStale = "SYNC_STALE";
    public const string SourceProblem = "SOURCE_PROBLEM";
    public const string PullRequestNotSynced = "PULL_REQUEST_NOT_SYNCED";
    public const string TaskNotLinked = "TASK_NOT_LINKED";
    public const string ChecksNotRead = "CHECKS_NOT_READ";
}
