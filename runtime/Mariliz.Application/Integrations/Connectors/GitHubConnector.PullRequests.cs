using System.Globalization;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;

namespace Mariliz.Application.Integrations;

// O detalhe de um pull request aberto: cinco leituras (pull, arquivos, revisões, check-runs, status), todas só de leitura.
// Nunca pede o patch nem os comentários, só nomes, estados e contagens.
public sealed partial class GitHubConnector : IPullRequestDetailConnector
{
    private const int MaxReviewPages = 3;

    public async Task<PullRequestDetail> FetchPullRequestDetailAsync(ConnectorAccess access, DataScope scope, string number, CancellationToken ct)
    {
        if (number.Length is 0 or > 10 || !number.All(char.IsAsciiDigit)) throw IntegrationErrors.InvalidResponse();
        var pull = $"{Api}/repos/{NormalizeResource(scope.Resource)}/pulls/{number}";

        if (ConnectorJson.Parse(await client.GetAsync(Request(pull, access), ct)) is not JsonObject entry) throw IntegrationErrors.InvalidResponse();
        var head = entry["head"] as JsonObject ?? throw IntegrationErrors.InvalidResponse();
        var sha = ConnectorJson.RequiredText(head["sha"]);
        var repository = $"{Api}/repos/{NormalizeResource(scope.Resource)}";

        var files = await FilesAsync(pull, access, ct);
        var reviews = await ReviewsAsync(pull, access, ct);
        var (checks, total, combined) = await ChecksAsync(repository, sha, access, ct);

        return new PullRequestDetail(
            HeadBranch: WorkItemText.ClipLine(ConnectorJson.Text(head["ref"])) ?? "",
            BaseBranch: WorkItemText.ClipLine(ConnectorJson.Text((entry["base"] as JsonObject)?["ref"])) ?? "",
            HeadSha: sha.Length > 7 ? sha[..7] : sha,
            MergeableState: WorkItemText.ClipLine(ConnectorJson.Text(entry["mergeable_state"]), 40),
            Draft: ConnectorJson.Flag(entry["draft"]),
            Additions: Count(entry["additions"]),
            Deletions: Count(entry["deletions"]),
            ChangedFiles: Count(entry["changed_files"]),
            ReviewComments: Count(entry["review_comments"]),
            Files: files,
            Reviews: EffectiveReviews(reviews),
            RequestedReviewers: Requested(entry),
            Checks: checks,
            ChecksTotal: total,
            CombinedStatus: combined);
    }

    private async Task<List<PullRequestFile>> FilesAsync(string pull, ConnectorAccess access, CancellationToken ct)
    {
        var page = ConnectorJson.Parse(await client.GetAsync(Request($"{pull}/files?per_page={PullRequestDetail.MaxFiles}", access), ct));
        return ConnectorJson.Objects(page)
            .Select(file => (Path: WorkItemText.ClipLine(ConnectorJson.Text(file["filename"]), 400), File: file))
            .Where(pair => pair.Path is not null)
            .Take(PullRequestDetail.MaxFiles)
            .Select(pair => new PullRequestFile(pair.Path!, WorkItemText.ClipLine(ConnectorJson.Text(pair.File["status"]), 40) ?? "modified",
                Count(pair.File["additions"]), Count(pair.File["deletions"])))
            .ToList();
    }

    private async Task<List<(string Reviewer, string State, DateTimeOffset? At)>> ReviewsAsync(string pull, ConnectorAccess access, CancellationToken ct)
    {
        var reviews = new List<(string, string, DateTimeOffset?)>();
        for (var page = 1; page <= MaxReviewPages; page++)
        {
            var response = await client.GetAsync(Request($"{pull}/reviews?per_page={PageSize}&page={page}", access), ct);
            foreach (var review in ConnectorJson.Objects(ConnectorJson.Parse(response)))
            {
                var reviewer = WorkItemText.ClipLine(ConnectorJson.Text((review["user"] as JsonObject)?["login"]), 80);
                var state = ConnectorJson.Text(review["state"])?.ToUpperInvariant();
                // PENDING é rascunho de revisão, que só o autor dela vê.
                if (reviewer is null || state is null or "PENDING") continue;
                reviews.Add((reviewer, state, ConnectorJson.Date(review["submitted_at"])));
            }
            if (!(response.Headers.TryGetValue("link", out var link) && link.Contains("rel=\"next\"", StringComparison.Ordinal))) break;
        }
        return reviews;
    }

    // Como o GitHub resume: um comentário depois da aprovação não desfaz a aprovação. A ordem da API é a cronológica.
    private static List<PullRequestReview> EffectiveReviews(List<(string Reviewer, string State, DateTimeOffset? At)> reviews) =>
        reviews.GroupBy(review => review.Reviewer, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var decisive = group.LastOrDefault(review => review.State is "APPROVED" or "CHANGES_REQUESTED" or "DISMISSED");
                var chosen = decisive.Reviewer is null ? group.Last() : decisive;
                return new PullRequestReview(chosen.Reviewer, chosen.State, chosen.At);
            })
            .OrderBy(review => review.Reviewer, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static List<string> Requested(JsonObject entry) =>
    [
        .. ConnectorJson.Objects(entry["requested_reviewers"]).Select(user => WorkItemText.ClipLine(ConnectorJson.Text(user["login"]), 80)).OfType<string>(),
        .. ConnectorJson.Objects(entry["requested_teams"]).Select(team => WorkItemText.ClipLine(ConnectorJson.Text(team["slug"]), 80)).OfType<string>().Select(slug => "team:" + slug)
    ];

    // Uma credencial sem acesso aos checks não derruba a leitura do pull request: os checks ficam "não lidos" (nulo) e o resto vale.
    private async Task<(List<PullRequestCheck>? Checks, int Total, string? Combined)> ChecksAsync(string repository, string sha, ConnectorAccess access, CancellationToken ct)
    {
        var runs = await OptionalAsync($"{repository}/commits/{sha}/check-runs?per_page={PullRequestDetail.MaxChecks}", access, ct);
        if (runs is not JsonObject runsBody) return (null, 0, null);

        var checks = ConnectorJson.Objects(runsBody["check_runs"])
            .Select(run => (Name: WorkItemText.ClipLine(ConnectorJson.Text(run["name"])), Run: run))
            .Where(pair => pair.Name is not null)
            .Select(pair => new PullRequestCheck(pair.Name!, ConnectorJson.Text(pair.Run["status"]) ?? "completed",
                ConnectorJson.Text(pair.Run["conclusion"]), ConnectorJson.Date(pair.Run["completed_at"])))
            .ToList();
        var total = Math.Max(Count(runsBody["total_count"]), checks.Count);

        string? combined = null;
        if (await OptionalAsync($"{repository}/commits/{sha}/status?per_page={PullRequestDetail.MaxChecks}", access, ct) is JsonObject status
            && Count(status["total_count"]) is > 0 and var statusTotal)
        {
            combined = ConnectorJson.Text(status["state"]);
            total += statusTotal;
            // O status antigo de commit é mostrado como mais um check: pending ainda roda, failure e error não passaram.
            checks.AddRange(ConnectorJson.Objects(status["statuses"])
                .Select(item => (Name: WorkItemText.ClipLine(ConnectorJson.Text(item["context"])), State: ConnectorJson.Text(item["state"])))
                .Where(pair => pair.Name is not null && pair.State is not null)
                .Select(pair => pair.State == "pending"
                    ? new PullRequestCheck(pair.Name!, "in_progress", null, null)
                    : new PullRequestCheck(pair.Name!, "completed", pair.State is "failure" or "error" ? "failure" : pair.State, null)));
        }

        var ordered = checks.OrderBy(check => check.Name, StringComparer.Ordinal).ThenBy(check => check.Status, StringComparer.Ordinal).ToList();
        return (ordered.Count > PullRequestDetail.MaxChecks ? ordered.GetRange(0, PullRequestDetail.MaxChecks) : ordered, total, combined);
    }

    private async Task<JsonNode?> OptionalAsync(string url, ConnectorAccess access, CancellationToken ct)
    {
        try
        {
            return ConnectorJson.Parse(await client.GetAsync(Request(url, access), ct));
        }
        catch (EngineException ex) when (ex.Code is "INTEGRATION_FORBIDDEN" or "INTEGRATION_RESOURCE_NOT_FOUND")
        {
            return null;
        }
    }

    private static int Count(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<long>(out var number) ? (int)Math.Clamp(number, 0, int.MaxValue) : 0;
}
