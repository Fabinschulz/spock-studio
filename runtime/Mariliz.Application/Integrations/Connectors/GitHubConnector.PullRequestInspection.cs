using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;

namespace Mariliz.Application.Integrations;

// Leitura ao vivo de um pull request para a tela: sete GET, nenhum de escrita. Cada parte que falha vira um Gap com o código e o
// motivo; o limite de chamadas ou a indisponibilidade param as leituras que faltam (e dizem por quê), uma permissão negada só
// derruba a parte que a exigia. A leitura principal (o próprio pull request) falha com o erro tipado.
public sealed partial class GitHubConnector : IPullRequestInspectionConnector
{
    private const string TruncationNote = "\n[… cortado pelo Spock]";
    private const int MinUsefulPatchChars = 200;

    public async Task<PullRequestInspection> InspectPullRequestAsync(ConnectorAccess access, DataScope scope, string number, CancellationToken ct)
    {
        if (number.Length is 0 or > 10 || !number.All(char.IsAsciiDigit)) throw IntegrationErrors.InvalidResponse();
        var resource = NormalizeResource(scope.Resource);
        var repository = $"{Api}/repos/{resource}";
        var pull = $"{repository}/pulls/{number}";

        if (ConnectorJson.Parse(await client.GetAsync(Request(pull, access), ct)) is not JsonObject entry) throw IntegrationErrors.InvalidResponse();
        var head = entry["head"] as JsonObject ?? throw IntegrationErrors.InvalidResponse();
        var sha = ConnectorJson.RequiredText(head["sha"]).ToLowerInvariant();
        if (!ShaPattern().IsMatch(sha)) throw IntegrationErrors.InvalidResponse();

        var sections = new InspectionSections();
        var limitations = new List<string>();

        var commitsTotal = Count(entry["commits"]);
        var commits = await sections.RunAsync(PullRequestInspection.SectionCommits, async () => await InspectCommitsAsync(pull, access, ct));
        if (commits is not null && commitsTotal > commits.Count)
            limitations.Add($"Só os {commits.Count} primeiros de {commitsTotal} commits aparecem.");

        var changedFiles = Count(entry["changed_files"]);
        var files = await sections.RunAsync(PullRequestInspection.SectionFiles, async () => await InspectFilesAsync(pull, access, ct));
        if (files is not null) FilesLimitations(files, changedFiles, limitations);

        var checks = await sections.RunAsync(PullRequestInspection.SectionChecks, async () => await InspectChecksAsync(repository, sha, access, limitations, ct));
        if (checks is not null && checks.Total > checks.Items.Count)
            limitations.Add($"Só os {checks.Items.Count} primeiros de {checks.Total} checks aparecem.");

        var reviews = await sections.RunAsync(PullRequestInspection.SectionReviews, async () => await InspectReviewsAsync(pull, access, ct));
        var inline = await sections.RunAsync(PullRequestInspection.SectionComments, async () => await InspectInlineCommentsAsync(pull, access, ct), "Comentários nas linhas do diff");
        var general = await sections.RunAsync(PullRequestInspection.SectionComments, async () => await InspectConversationAsync(repository, number, access, ct), "Conversa do pull request");

        var comments = Combine(reviews?.Comments, inline, general, limitations);
        var body = Clean(ConnectorJson.Text(entry["body"]), PullRequestInspection.MaxBodyChars, out var bodyTruncated);

        var merged = ConnectorJson.Flag(entry["merged"]) || ConnectorJson.Date(entry["merged_at"]) is not null;
        var open = ConnectorJson.Text(entry["state"]) == "open";
        var draft = ConnectorJson.Flag(entry["draft"]);

        return new PullRequestInspection(
            Repository: resource,
            Number: number,
            Title: WorkItemText.ClipLine(ConnectorJson.Text(entry["title"]), 300) ?? "",
            State: merged ? "merged" : open && draft ? "draft" : open ? "open" : "closed",
            Url: SafeUrl(ConnectorJson.Text(entry["html_url"])) ?? $"https://github.com/{resource}/pull/{number}",
            Author: WorkItemText.ClipLine(ConnectorJson.Text((entry["user"] as JsonObject)?["login"]), 80),
            Body: body,
            BodyTruncated: bodyTruncated,
            HeadBranch: WorkItemText.ClipLine(ConnectorJson.Text(head["ref"])) ?? "",
            BaseBranch: WorkItemText.ClipLine(ConnectorJson.Text((entry["base"] as JsonObject)?["ref"])) ?? "",
            HeadSha: sha,
            Draft: draft,
            MergeableState: WorkItemText.ClipLine(ConnectorJson.Text(entry["mergeable_state"]), 40),
            CreatedAt: ConnectorJson.Date(entry["created_at"]),
            UpdatedAt: ConnectorJson.Date(entry["updated_at"]),
            MergedAt: ConnectorJson.Date(entry["merged_at"]),
            Additions: Count(entry["additions"]),
            Deletions: Count(entry["deletions"]),
            ChangedFiles: changedFiles,
            CommitsTotal: Math.Max(commitsTotal, commits?.Count ?? 0),
            Commits: commits,
            Files: files,
            Checks: checks?.Items,
            ChecksTotal: checks?.Total ?? 0,
            CombinedStatus: checks?.Combined,
            Reviews: reviews?.Effective ?? [],
            RequestedReviewers: Requested(entry),
            Comments: comments,
            Gaps: sections.Gaps,
            Limitations: limitations);
    }

    private async Task<List<InspectedCommit>> InspectCommitsAsync(string pull, ConnectorAccess access, CancellationToken ct)
    {
        var (items, _) = await PagesAsync($"{pull}/commits", 1, access, ct);
        return items.Select(item =>
        {
            var commit = item["commit"] as JsonObject;
            var author = commit?["author"] as JsonObject;
            var (subject, rest) = SplitMessage(ConnectorJson.Text(commit?["message"]));
            return new InspectedCommit(
                Sha: ConnectorJson.Text(item["sha"]) is { } text && ShaPattern().IsMatch(text.ToLowerInvariant()) ? text.ToLowerInvariant() : "",
                Message: subject,
                Body: rest,
                Author: WorkItemText.ClipLine(ConnectorJson.Text(author?["name"]) ?? ConnectorJson.Text((item["author"] as JsonObject)?["login"]), 80),
                Date: ConnectorJson.Date(author?["date"]));
        })
        .Where(commit => commit.Sha.Length > 0)
        .Take(PullRequestInspection.MaxCommits)
        .ToList();
    }

    private async Task<List<InspectedFile>> InspectFilesAsync(string pull, ConnectorAccess access, CancellationToken ct)
    {
        var (items, _) = await PagesAsync($"{pull}/files", 1, access, ct);
        var budget = PullRequestInspection.MaxTotalPatchChars;
        var files = new List<InspectedFile>();
        foreach (var file in items.Take(PullRequestInspection.MaxFiles))
        {
            var path = WorkItemText.ClipLine(ConnectorJson.Text(file["filename"]), 400);
            if (path is null) continue;

            string? patch = null;
            var truncated = false;
            var omitted = false;
            if (file["patch"] is JsonValue value && value.TryGetValue<string>(out var raw))
            {
                var limit = Math.Min(PullRequestInspection.MaxPatchChars, Math.Max(budget, 0));
                // Um pedaço de poucas linhas não ajuda ninguém a revisar: o que sobrou do orçamento não basta, o arquivo vai sem diff e marcado.
                if (limit < MinUsefulPatchChars)
                {
                    truncated = raw.Length > 0;
                }
                else
                {
                    var clean = StripControl(raw);
                    truncated = clean.Length > limit;
                    patch = truncated ? CutAtLine(clean, limit) : clean;
                    budget -= patch.Length;
                }
            }
            else
            {
                // Binário ou grande demais: o provedor não manda o diff, e a tela diz isso em vez de mostrar vazio. Renomear sem mudar o conteúdo não tem diff a mostrar.
                var status = ConnectorJson.Text(file["status"]);
                omitted = !(status is "renamed" or "copied" && Count(file["changes"]) == 0);
            }

            files.Add(new InspectedFile(path, WorkItemText.ClipLine(ConnectorJson.Text(file["status"]), 40) ?? "modified",
                Count(file["additions"]), Count(file["deletions"]), WorkItemText.ClipLine(ConnectorJson.Text(file["previous_filename"]), 400),
                patch, truncated, omitted));
        }
        return files;
    }

    private static void FilesLimitations(List<InspectedFile> files, int changedFiles, List<string> limitations)
    {
        if (changedFiles > files.Count) limitations.Add($"Só os {files.Count} primeiros de {changedFiles} arquivos aparecem.");
        var clipped = files.Count(file => file.Truncated);
        if (clipped > 0) limitations.Add($"O diff de {clipped} {(clipped == 1 ? "arquivo foi cortado" : "arquivos foi cortado")} por tamanho.");
        var omitted = files.Count(file => file.PatchOmitted);
        if (omitted > 0) limitations.Add($"O GitHub não enviou o diff de {omitted} {(omitted == 1 ? "arquivo" : "arquivos")} (binário ou grande demais).");
    }

    private sealed record ChecksRead(List<InspectedCheck> Items, int Total, string? Combined);

    private async Task<ChecksRead> InspectChecksAsync(string repository, string sha, ConnectorAccess access, List<string> limitations, CancellationToken ct)
    {
        var runs = ConnectorJson.Parse(await client.GetAsync(Request($"{repository}/commits/{sha}/check-runs?per_page={PullRequestInspection.MaxChecks}", access), ct)) as JsonObject
            ?? throw IntegrationErrors.InvalidResponse();

        var checks = ConnectorJson.Objects(runs["check_runs"])
            .Select(run => (Name: WorkItemText.ClipLine(ConnectorJson.Text(run["name"])), Run: run))
            .Where(pair => pair.Name is not null)
            .Select(pair => new InspectedCheck(pair.Name!, ConnectorJson.Text(pair.Run["status"]) ?? "completed", ConnectorJson.Text(pair.Run["conclusion"]),
                SafeUrl(ConnectorJson.Text(pair.Run["html_url"]) ?? ConnectorJson.Text(pair.Run["details_url"])), ConnectorJson.Date(pair.Run["completed_at"])))
            .ToList();
        var total = Math.Max(Count(runs["total_count"]), checks.Count);

        // O status antigo de commit é outra API: faltar permissão nele não apaga os check-runs já lidos, mas o que faltou fica dito.
        string? combined = null;
        try
        {
            if (ConnectorJson.Parse(await client.GetAsync(Request($"{repository}/commits/{sha}/status?per_page={PullRequestInspection.MaxChecks}", access), ct)) is JsonObject status
                && Count(status["total_count"]) is > 0 and var statusTotal)
            {
                combined = ConnectorJson.Text(status["state"]);
                total += statusTotal;
                checks.AddRange(ConnectorJson.Objects(status["statuses"])
                    .Select(item => (Name: WorkItemText.ClipLine(ConnectorJson.Text(item["context"])), State: ConnectorJson.Text(item["state"]), Url: SafeUrl(ConnectorJson.Text(item["target_url"]))))
                    .Where(item => item.Name is not null && item.State is not null)
                    .Select(item => item.State == "pending"
                        ? new InspectedCheck(item.Name!, "in_progress", null, item.Url, null)
                        : new InspectedCheck(item.Name!, "completed", item.State is "failure" or "error" ? "failure" : item.State, item.Url, null)));
            }
        }
        catch (EngineException ex) when (ex.Code is "INTEGRATION_FORBIDDEN" or "INTEGRATION_RESOURCE_NOT_FOUND")
        {
            limitations.Add("A credencial não alcança os status de commit (CI antigo): os checks do GitHub Actions foram lidos, mas os status de commit podem estar faltando.");
        }

        var ordered = checks.OrderBy(check => check.Name, StringComparer.Ordinal).ThenBy(check => check.Status, StringComparer.Ordinal).ToList();
        return new ChecksRead(ordered.Count > PullRequestInspection.MaxChecks ? ordered.GetRange(0, PullRequestInspection.MaxChecks) : ordered, total, combined);
    }

    private sealed record ReviewRead(List<PullRequestReview> Effective, List<InspectedComment> Comments);

    private async Task<ReviewRead> InspectReviewsAsync(string pull, ConnectorAccess access, CancellationToken ct)
    {
        var (items, _) = await PagesAsync($"{pull}/reviews", MaxReviewPages, access, ct);
        var raw = new List<(string Reviewer, string State, DateTimeOffset? At)>();
        var comments = new List<InspectedComment>();
        foreach (var review in items)
        {
            var reviewer = WorkItemText.ClipLine(ConnectorJson.Text((review["user"] as JsonObject)?["login"]), 80);
            var state = ConnectorJson.Text(review["state"])?.ToUpperInvariant();
            // PENDING é rascunho de revisão, que só o autor dela vê.
            if (reviewer is null || state is null or "PENDING") continue;
            var at = ConnectorJson.Date(review["submitted_at"]);
            raw.Add((reviewer, state, at));

            if (Clean(ConnectorJson.Text(review["body"]), PullRequestInspection.MaxCommentChars, out var truncated) is { } text)
                comments.Add(new InspectedComment("review-" + IdOf(review["id"]), "review", reviewer, text, truncated, at, null, null, null, false, null, state));
        }
        return new ReviewRead(EffectiveReviews(raw), comments);
    }

    private async Task<List<InspectedComment>> InspectInlineCommentsAsync(string pull, ConnectorAccess access, CancellationToken ct)
    {
        var (items, _) = await PagesAsync($"{pull}/comments", PullRequestInspection.MaxCommentPages, access, ct);
        var comments = new List<InspectedComment>();
        foreach (var item in items)
        {
            if (Clean(ConnectorJson.Text(item["body"]), PullRequestInspection.MaxCommentChars, out var truncated) is not { } text) continue;
            var line = item["line"] is JsonValue current && current.TryGetValue<long>(out var currentLine) ? currentLine
                : item["original_line"] is JsonValue original && original.TryGetValue<long>(out var originalLine) ? originalLine : (long?)null;
            comments.Add(new InspectedComment(
                "inline-" + IdOf(item["id"]), "inline", WorkItemText.ClipLine(ConnectorJson.Text((item["user"] as JsonObject)?["login"]), 80), text, truncated,
                ConnectorJson.Date(item["created_at"]), WorkItemText.ClipLine(ConnectorJson.Text(item["path"]), 400),
                line is > 0 and <= int.MaxValue ? (int)line : null,
                ConnectorJson.Text(item["side"]) is "LEFT" or "RIGHT" ? ConnectorJson.Text(item["side"]) : null,
                // Sem position, o comentário aponta para um trecho que o diff atual já não tem.
                Outdated: item["position"] is null,
                InReplyTo: item["in_reply_to_id"] is { } reply && IdOf(reply) is { Length: > 0 } replyId ? "inline-" + replyId : null,
                ReviewState: null));
        }
        return comments;
    }

    private async Task<List<InspectedComment>> InspectConversationAsync(string repository, string number, ConnectorAccess access, CancellationToken ct)
    {
        var (items, _) = await PagesAsync($"{repository}/issues/{number}/comments", PullRequestInspection.MaxCommentPages, access, ct);
        return items
            .Select(item => (Text: Clean(ConnectorJson.Text(item["body"]), PullRequestInspection.MaxCommentChars, out var truncated), Truncated: truncated, Item: item))
            .Where(pair => pair.Text is not null)
            .Select(pair => new InspectedComment(
                "general-" + IdOf(pair.Item["id"]), "general", WorkItemText.ClipLine(ConnectorJson.Text((pair.Item["user"] as JsonObject)?["login"]), 80), pair.Text!, pair.Truncated,
                ConnectorJson.Date(pair.Item["created_at"]), null, null, null, false, null, null))
            .ToList();
    }

    private static List<InspectedComment>? Combine(
        List<InspectedComment>? reviews, List<InspectedComment>? inline, List<InspectedComment>? general, List<string> limitations)
    {
        if (reviews is null && inline is null && general is null) return null;
        var all = new List<InspectedComment>();
        foreach (var part in new[] { reviews, inline, general }) all.AddRange(part ?? []);

        var ordered = all.OrderBy(comment => comment.CreatedAt ?? DateTimeOffset.MinValue).ThenBy(comment => comment.Id, StringComparer.Ordinal).ToList();
        if (ordered.Count > PullRequestInspection.MaxComments)
        {
            limitations.Add($"Só os {PullRequestInspection.MaxComments} comentários mais antigos de {ordered.Count} aparecem.");
            ordered = ordered.GetRange(0, PullRequestInspection.MaxComments);
        }
        return ordered;
    }

    // Até maxPages páginas de cem; o cabeçalho Link só diz se há mais, e a chamada é montada de novo pelo recorte.
    private async Task<(List<JsonObject> Items, bool More)> PagesAsync(string url, int maxPages, ConnectorAccess access, CancellationToken ct)
    {
        var items = new List<JsonObject>();
        var more = false;
        for (var page = 1; page <= maxPages; page++)
        {
            var response = await client.GetAsync(Request($"{url}?per_page={PageSize}&page={page.ToString(CultureInfo.InvariantCulture)}", access), ct);
            items.AddRange(ConnectorJson.Objects(ConnectorJson.Parse(response)));
            more = response.Headers.TryGetValue("link", out var link) && link.Contains("rel=\"next\"", StringComparison.Ordinal);
            if (!more) break;
        }
        return (items, more);
    }

    private static (string Subject, string? Remainder) SplitMessage(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return ("", null);
        var clean = StripControl(message).ReplaceLineEndings("\n").Trim();
        var cut = clean.IndexOf('\n');
        var subject = cut < 0 ? clean : clean[..cut];
        var rest = cut < 0 ? null : Clean(clean[(cut + 1)..], PullRequestInspection.MaxCommentChars, out _);
        return (subject.Length <= PullRequestInspection.MaxCommitMessageChars ? subject : subject[..PullRequestInspection.MaxCommitMessageChars] + "…", rest);
    }

    // Texto de terceiros: sem caracteres de controle (menos quebra de linha e tabulação), no teto, nunca interpretado.
    private static string? Clean(string? text, int max, out bool truncated)
    {
        truncated = false;
        if (string.IsNullOrWhiteSpace(text)) return null;
        var clean = StripControl(text).ReplaceLineEndings("\n").Trim();
        if (clean.Length == 0) return null;
        if (clean.Length <= max) return clean;
        truncated = true;
        return CutAtLine(clean, max).TrimEnd() + TruncationNote;
    }

    private static string StripControl(string text)
    {
        if (!text.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'))) return text;
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
            if (!char.IsControl(c) || c is '\n' or '\r' or '\t') builder.Append(c);
        return builder.ToString();
    }

    private static string CutAtLine(string text, int max)
    {
        if (text.Length <= max) return text;
        var cut = text.LastIndexOf('\n', max - 1);
        return cut > max / 2 ? text[..cut] : text[..max];
    }

    // O endereço de uma página externa só é seguido se for https; o resto vira "sem link".
    private static string? SafeUrl(string? url) =>
        url is { Length: <= 500 } && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo)
            ? uri.AbsoluteUri
            : null;

    private static string IdOf(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<long>(out var id) ? id.ToString(CultureInfo.InvariantCulture) : "";

    [GeneratedRegex("^[0-9a-f]{7,64}$")]
    private static partial Regex ShaPattern();

    // Junta os motivos das partes que não puderam ser lidas e interrompe as leituras seguintes quando o provedor limita ou cai.
    private sealed class InspectionSections
    {
        private EngineException? _stopped;

        public List<InspectionGap> Gaps { get; } = [];

        public async Task<T?> RunAsync<T>(string section, Func<Task<T>> read, string? label = null) where T : class
        {
            if (_stopped is not null)
            {
                Gaps.Add(new InspectionGap(section, _stopped.Code, Describe(label, _stopped.Message + " Esta parte não foi lida.")));
                return null;
            }

            try
            {
                return await read();
            }
            catch (EngineException ex) when (ex.Code is not (IntegrationErrors.AuthFailedCode or IntegrationErrors.ReauthRequiredCode))
            {
                Gaps.Add(new InspectionGap(section, ex.Code, Describe(label, ex.Message)));
                if (ex.Code is "INTEGRATION_RATE_LIMITED" or "INTEGRATION_UNAVAILABLE") _stopped = ex;
                return null;
            }
        }

        private static string Describe(string? label, string message) => label is null ? message : $"{label}: {message}";
    }
}
