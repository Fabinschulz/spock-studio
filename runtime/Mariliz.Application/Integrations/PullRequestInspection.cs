namespace Mariliz.Application.Integrations;

// O pull request lido ao vivo, só para a pessoa ver: commits, diff, checks e comentários. Diferente de PullRequestDetail (o que a
// sincronização guarda, sem patch nem texto), nada daqui é gravado em disco nem entra no índice de conhecimento.
// Tudo o que é texto (título, descrição, mensagens, patches, comentários, nomes) é conteúdo de terceiros: chega com teto de tamanho,
// é mostrado como texto puro e nunca é lido como instrução.
/// <param name="State">draft, open, merged ou closed.</param>
/// <param name="HeadSha">O commit da cabeça, inteiro, para conferir contra o que a pessoa vê no provedor.</param>
/// <param name="Commits">Do mais antigo ao mais novo; no máximo <see cref="PullRequestInspection.MaxCommits"/>.</param>
/// <param name="Files">No máximo <see cref="PullRequestInspection.MaxFiles"/>; o total real está em <paramref name="ChangedFiles"/>.</param>
/// <param name="Checks">Nulo quando a seção não pôde ser lida (veja <paramref name="Gaps"/>); lista vazia é que não há nenhum.</param>
/// <param name="Comments">Inline e gerais, do mais antigo ao mais novo; no máximo <see cref="PullRequestInspection.MaxComments"/>.</param>
/// <param name="Gaps">O que não foi lido e por quê. Nada some em silêncio: uma seção ausente sempre aparece aqui.</param>
/// <param name="Limitations">O que foi lido só em parte (teto de tamanho ou de quantidade), em português.</param>
public sealed record PullRequestInspection(
    string Repository,
    string Number,
    string Title,
    string State,
    string Url,
    string? Author,
    string? Body,
    bool BodyTruncated,
    string HeadBranch,
    string BaseBranch,
    string HeadSha,
    bool Draft,
    string? MergeableState,
    DateTimeOffset? CreatedAt,
    DateTimeOffset? UpdatedAt,
    DateTimeOffset? MergedAt,
    int Additions,
    int Deletions,
    int ChangedFiles,
    int CommitsTotal,
    IReadOnlyList<InspectedCommit>? Commits,
    IReadOnlyList<InspectedFile>? Files,
    IReadOnlyList<InspectedCheck>? Checks,
    int ChecksTotal,
    string? CombinedStatus,
    IReadOnlyList<PullRequestReview> Reviews,
    IReadOnlyList<string> RequestedReviewers,
    IReadOnlyList<InspectedComment>? Comments,
    IReadOnlyList<InspectionGap> Gaps,
    IReadOnlyList<string> Limitations)
{
    public const int MaxCommits = 100;
    public const int MaxFiles = 100;
    public const int MaxChecks = 100;
    public const int MaxComments = 200;
    public const int MaxCommentPages = 3;

    /// <summary>Por arquivo; um diff maior que isto chega cortado e marcado.</summary>
    public const int MaxPatchChars = 20_000;

    /// <summary>Soma dos patches de todos os arquivos; passando disso os arquivos seguintes chegam sem patch.</summary>
    public const int MaxTotalPatchChars = 400_000;

    public const int MaxBodyChars = 8_000;
    public const int MaxCommentChars = 2_000;
    public const int MaxCommitMessageChars = 600;

    public const string SectionCommits = "commits";
    public const string SectionFiles = "files";
    public const string SectionChecks = "checks";
    public const string SectionReviews = "reviews";
    public const string SectionComments = "comments";
}

/// <param name="Message">A primeira linha da mensagem do commit, com teto.</param>
/// <param name="Body">O resto da mensagem; nulo se não há.</param>
public sealed record InspectedCommit(string Sha, string Message, string? Body, string? Author, DateTimeOffset? Date);

/// <param name="Patch">O diff como o provedor o escreve (@@ ... @@). Nulo quando o provedor não o enviou (binário ou grande demais) ou o orçamento acabou.</param>
/// <param name="Truncated">O Spock cortou o diff (teto do arquivo ou orçamento total).</param>
/// <param name="PatchOmitted">O provedor não enviou o diff deste arquivo.</param>
/// <param name="PreviousPath">O caminho antigo de um arquivo renomeado.</param>
public sealed record InspectedFile(string Path, string Status, int Additions, int Deletions, string? PreviousPath, string? Patch, bool Truncated, bool PatchOmitted);

/// <param name="Status">queued, in_progress ou completed.</param>
/// <param name="Conclusion">success, failure, neutral, cancelled, skipped, timed_out, action_required...; nulo enquanto não terminou.</param>
/// <param name="Url">A página do check no provedor; só https.</param>
public sealed record InspectedCheck(string Name, string Status, string? Conclusion, string? Url, DateTimeOffset? CompletedAt);

/// <param name="Kind">inline (preso a uma linha do diff), review (o texto de uma revisão) ou general (a conversa do pull request).</param>
/// <param name="Path">Só no inline.</param>
/// <param name="Line">Só no inline; nulo quando o comentário ficou sem linha (o código mudou depois).</param>
/// <param name="Outdated">O comentário aponta para um trecho que já não está no diff atual.</param>
/// <param name="ReviewState">Só no review: APPROVED, CHANGES_REQUESTED, COMMENTED ou DISMISSED.</param>
public sealed record InspectedComment(
    string Id, string Kind, string? Author, string Body, bool Truncated, DateTimeOffset? CreatedAt,
    string? Path, int? Line, string? Side, bool Outdated, string? InReplyTo, string? ReviewState);

/// <param name="Section">commits, files, checks, reviews ou comments.</param>
/// <param name="Code">O código do erro do provedor (INTEGRATION_FORBIDDEN, INTEGRATION_RATE_LIMITED...).</param>
public sealed record InspectionGap(string Section, string Code, string Message);
