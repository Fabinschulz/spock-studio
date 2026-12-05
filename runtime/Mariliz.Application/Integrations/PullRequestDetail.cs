namespace Mariliz.Application.Integrations;

// O que a sincronização leu de um pull request aberto, além do que a lista de issues traz. Só fatos do provedor, sem patch e
// sem comentários: nomes de arquivo, estados e contagens. Texto de terceiros (branches, logins, nomes de check) entra com teto
// (WorkItemText.ClipLine) e nunca alimenta o texto do índice de conhecimento nem os números da Gestão. A única parte que vai ao índice são os
// caminhos dos arquivos, como arestas pull request para arquivo, e só quando o vínculo autoriza o pull request como contexto.
/// <param name="HeadSha">Os 7 primeiros caracteres do commit da cabeça.</param>
/// <param name="MergeableState">Como o provedor escreve (clean, dirty, blocked, behind, unstable, unknown...); nulo se ele não disse.</param>
/// <param name="ChangedFiles">O total real de arquivos do pull request; <paramref name="Files"/> traz no máximo <see cref="PullRequestDetail.MaxFiles"/>.</param>
/// <param name="Reviews">O estado efetivo de cada revisor: a última aprovação, pedido de mudança ou dispensa; só sem nenhum desses, o último comentário.</param>
/// <param name="RequestedReviewers">Pessoas e equipes (prefixo team:) pedidas e que ainda não revisaram.</param>
/// <param name="Checks">Nulo quando a credencial não alcança os checks do repositório; lista vazia, que não há.</param>
/// <param name="ChecksTotal">O total real de checks e status; <paramref name="Checks"/> traz no máximo <see cref="PullRequestDetail.MaxChecks"/>.</param>
/// <param name="CombinedStatus">O status combinado dos status de commit (success, failure, pending, error); nulo se não há nenhum.</param>
public sealed record PullRequestDetail(
    string HeadBranch,
    string BaseBranch,
    string HeadSha,
    string? MergeableState,
    bool Draft,
    int Additions,
    int Deletions,
    int ChangedFiles,
    int ReviewComments,
    IReadOnlyList<PullRequestFile> Files,
    IReadOnlyList<PullRequestReview> Reviews,
    IReadOnlyList<string> RequestedReviewers,
    IReadOnlyList<PullRequestCheck>? Checks,
    int ChecksTotal,
    string? CombinedStatus)
{
    public const int MaxFiles = 100;
    public const int MaxChecks = 50;
}

public sealed record PullRequestFile(string Path, string Status, int Additions, int Deletions);

/// <param name="State">APPROVED, CHANGES_REQUESTED, COMMENTED ou DISMISSED.</param>
public sealed record PullRequestReview(string Reviewer, string State, DateTimeOffset? SubmittedAt);

/// <param name="Status">queued, in_progress ou completed.</param>
/// <param name="Conclusion">success, failure, neutral, cancelled, skipped, timed_out, action_required...; nulo enquanto não terminou.</param>
public sealed record PullRequestCheck(string Name, string Status, string? Conclusion, DateTimeOffset? CompletedAt);
