using System.Text.RegularExpressions;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Management;

/// <summary>Os checks do pull request, contados. <paramref name="Read"/> falso quer dizer que a credencial não alcança os checks: nada foi lido, o que é diferente de nenhum check.</summary>
public sealed record DeliveryChecks(bool Read, int Total, int Passed, int Failed, int Running, string? CombinedStatus);

public sealed record DeliveryReviews(int Approved, int ChangesRequested, int Pending);

/// <param name="State">draft, open, merged ou closed.</param>
/// <param name="MatchedBy">branch (a cabeça é a branch combinada com o agente) ou key (a chave da tarefa aparece na branch ou no título).</param>
/// <param name="Checks">Nulo quando o Spock não leu o detalhe deste pull request (só os abertos mais recentes têm).</param>
public sealed record TaskPullRequest(string Source, string Number, string Title, string State, string Url, string? HeadBranch, string? BaseBranch,
    DateTimeOffset UpdatedAt, string MatchedBy, string? MergeableState, int? ChangedFiles, DeliveryChecks? Checks, DeliveryReviews? Reviews);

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

    public static DeliveryReviews? ReviewsOf(PullRequestDetail? detail) => detail is null
        ? null
        : new DeliveryReviews(detail.Reviews.Count(review => review.State == "APPROVED"),
            detail.Reviews.Count(review => review.State == "CHANGES_REQUESTED"), detail.RequestedReviewers.Count);
}
