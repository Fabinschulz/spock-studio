using System.Text.RegularExpressions;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Management;

/// <summary>Os checks do pull request, contados. <paramref name="Read"/> falso quer dizer que a credencial não alcança os checks: nada foi lido, o que é diferente de nenhum check.</summary>
public sealed record DeliveryChecks(bool Read, int Total, int Passed, int Failed, int Running, string? CombinedStatus);

public sealed record DeliveryReviews(int Approved, int ChangesRequested, int Pending);

/// <summary>
/// A revisão de código da Qualidade que olhou exatamente a ponta atual do pull request. O motor só devolve uma revisão que casa: quando a
/// última revisão é de outro commit, ou foi feita só na pasta de trabalho, <see cref="TaskPullRequest.Review"/> vem nulo, porque a revisão
/// não diz de qual pull request ela é (o nome da branch gravado nela é o do checkout, não o do que foi revisado).
/// </summary>
/// <param name="HeadCommit">O commit de 40 caracteres que a revisão leu.</param>
/// <param name="MatchesHead">Sempre verdadeiro quando a revisão vem: fica no contrato para a tela nunca precisar presumir.</param>
/// <param name="DeliveryDecision">A decisão da pessoa sobre a entrega desta revisão (approved ou rejected); nulo se ela ainda não decidiu.</param>
public sealed record TaskPullRequestReview(string ReviewId, string Verdict, string HeadCommit, DateTimeOffset CreatedAt, bool MatchesHead, string? DeliveryDecision);

/// <param name="State">draft, open, merged ou closed.</param>
/// <param name="MatchedBy">branch (a cabeça é a branch combinada com o agente) ou key (a chave da tarefa aparece na branch ou no título).</param>
/// <param name="Checks">Nulo quando o Spock não leu o detalhe deste pull request (só os abertos mais recentes têm).</param>
/// <param name="HeadSha">Os primeiros caracteres do commit da ponta, lidos junto com os checks; nulo sem o detalhe do pull request.</param>
/// <param name="Review">Revisão da Qualidade da ponta atual (ver <see cref="TaskPullRequestReview"/>); nulo quando não há como provar que casa.</param>
public sealed record TaskPullRequest(string Source, string Number, string Title, string State, string Url, string? HeadBranch, string? BaseBranch,
    DateTimeOffset UpdatedAt, string MatchedBy, string? MergeableState, int? ChangedFiles, DeliveryChecks? Checks, DeliveryReviews? Reviews,
    string? HeadSha = null, TaskPullRequestReview? Review = null);

/// <param name="HasPullRequestSource">Há ao menos uma fonte com pull requests vinculada ao projeto; sem ela, não achar nada não quer dizer que o agente não abriu o PR.</param>
/// <param name="Complete">Falso quando alguma fonte não terminou a última sincronização: o PR pode existir e ainda não ter chegado.</param>
public sealed record ProjectTaskDelivery(string ProjectId, DateTimeOffset GeneratedAt, bool Complete, bool HasPullRequestSource,
    IReadOnlyList<TaskPullRequest> PullRequests, IReadOnlyList<string> Limitations)
{
    public const int MaxPullRequests = 5;
}

public static class TaskDeliveryMatcher
{
    public const string ByBranch = "branch";
    public const string ByKey = "key";

    public const int MaxKey = 120;
    public const int MaxBranch = 100;

    private static readonly Regex JiraKey = new(@"^[A-Za-z][A-Za-z0-9]*-\d+$", RegexOptions.CultureInvariant);
    private static readonly Regex BranchName = new(@"^[A-Za-z0-9._/-]+$", RegexOptions.CultureInvariant);

    /// <summary>Só chave no formato do Jira (APP-123) vira critério: o número solto de uma issue do GitHub aparece em qualquer título.</summary>
    public static bool IsKey(string value) => value.Length <= MaxKey && JiraKey.IsMatch(value);

    public static bool IsBranch(string value) => value.Length <= MaxBranch && !value.Contains("..", StringComparison.Ordinal) && BranchName.IsMatch(value);

    /// <summary>Por que este pull request é o da tarefa; nulo quando não é. A branch combinada vale mais que a chave solta.</summary>
    public static string? MatchedBy(WorkItem pullRequest, string? branch, string? key)
    {
        var head = pullRequest.PullRequest?.HeadBranch;
        if (branch is not null && head is not null && string.Equals(head, branch, StringComparison.OrdinalIgnoreCase)) return ByBranch;
        if (key is null) return null;

        return MatchedByKey(pullRequest, KeyPattern(key)) ? ByKey : null;
    }

    /// <summary>Sem letra ou dígito colado dos lados: APP-12 não é APP-123 nem XAPP-12.</summary>
    public static Regex KeyPattern(string key) =>
        new($"(?<![A-Za-z0-9]){Regex.Escape(key)}(?![0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));

    public static bool MatchedByKey(WorkItem pullRequest, Regex pattern)
    {
        var head = pullRequest.PullRequest?.HeadBranch;
        return pattern.IsMatch(pullRequest.Title) || (head is not null && pattern.IsMatch(head));
    }

    public static string State(WorkItem item) =>
        item.PullRequest is { Draft: true } && DeliveryRules.IsOpen(item) ? "draft"
        : item.Status is "draft" or "open" or "merged" or "closed" ? item.Status
        : DeliveryRules.IsOpen(item) ? "open" : "closed";

    public static DeliveryChecks? ChecksOf(PullRequestDetail? detail)
    {
        if (detail is null) return null;
        if (detail.Checks is null) return new DeliveryChecks(false, 0, 0, 0, 0, detail.CombinedStatus);

        var passed = detail.Checks.Count(check => check.Status == "completed" && check.Conclusion is "success" or "neutral" or "skipped");
        var running = detail.Checks.Count(check => check.Status != "completed");
        var failed = detail.Checks.Count - passed - running;
        return new DeliveryChecks(true, Math.Max(detail.ChecksTotal, detail.Checks.Count), passed, failed, running, detail.CombinedStatus);
    }

    /// <summary>Abaixo disto um sha abreviado casaria com commits demais.</summary>
    public const int MinShaPrefix = 7;

    /// <summary>
    /// A revisão mais recente (data, depois id) em modo branch cujo commit começa com a ponta do pull request. Só a revisão de branch
    /// prova a ponta do PR: pasta de trabalho e commit avulso leem outra coisa. Nunca se casa por nome de branch.
    /// </summary>
    public static TaskPullRequestReview? ReviewOf(string? headSha, IReadOnlyList<Quality.ReviewRecord> reviews, Quality.DecisionLog decisions)
    {
        if (headSha is null || headSha.Length < MinShaPrefix) return null;
        var match = reviews
            .Where(review => review.Mode == Quality.ReviewModes.Branch && review.HeadCommit is { } commit && commit.StartsWith(headSha, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(review => review.CreatedAt)
            .ThenByDescending(review => review.Id, StringComparer.Ordinal)
            .FirstOrDefault();
        if (match is null) return null;

        var decision = decisions.Deliveries.LastOrDefault(item => item.ReviewId == match.Id);
        return new TaskPullRequestReview(match.Id, match.Verdict, match.HeadCommit!, match.CreatedAt, true, decision?.Decision);
    }

    public static DeliveryReviews? ReviewsOf(PullRequestDetail? detail) => detail is null
        ? null
        : new DeliveryReviews(detail.Reviews.Count(review => review.State == "APPROVED"),
            detail.Reviews.Count(review => review.State == "CHANGES_REQUESTED"), detail.RequestedReviewers.Count);
}
