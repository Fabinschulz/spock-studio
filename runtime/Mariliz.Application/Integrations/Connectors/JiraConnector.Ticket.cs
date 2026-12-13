using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;

namespace Mariliz.Application.Integrations;

// O ticket inteiro de um item e o conteúdo dos anexos. Tudo GET: o Spock não escreve no Jira.
public sealed partial class JiraConnector
{
    public const int CommentPageSize = 50;

    // Teto de chamadas por item: 6 páginas de 50 comentários. Passou disso, valem os mais recentes e o total real vai dito.
    public const int MaxCommentPages = 6;

    private const int MaxAttachmentRedirects = 3;

    private static string? AcceptanceField(ConnectorAccess access) =>
        access.Settings.GetValueOrDefault(AcceptanceFieldSetting) is { Length: > 0 } field && CustomFieldPattern().IsMatch(field) ? field : null;

    private static string FieldsFor(ConnectorAccess access) => AcceptanceField(access) is { } field ? Fields + "," + field : Fields;

    public async Task<WorkItemDetail> FetchWorkItemDetailAsync(ConnectorAccess access, DataScope scope, string key, CancellationToken ct)
    {
        key = ItemKey(key, scope);
        if (IsOAuth(access.Settings)) return await FetchOAuthDetailAsync(access, key, ct);

        var issue = await GetJsonAsync(access, $"/rest/api/3/issue/{key}?fields={Uri.EscapeDataString(FieldsFor(access))}", ct);
        if (issue["fields"] is not JsonObject fields) throw IntegrationErrors.InvalidResponse();

        var detail = JiraTicketReader.FromFields(fields, AcceptanceField(access), oauth: false);
        var sources = new Dictionary<string, string>(detail.Sources ?? new Dictionary<string, string>(), StringComparer.Ordinal);
        var gaps = new Dictionary<string, string>(detail.Gaps ?? new Dictionary<string, string>(), StringComparer.Ordinal);

        var comments = detail.Comments;
        var total = detail.CommentsTotal;
        try
        {
            (comments, total) = await AllCommentsAsync(access, key, ct);
            sources[WorkItemDetail.CommentsPart] = JiraTicketReader.CommentEndpoint;
            gaps.Remove(WorkItemDetail.CommentsPart);
        }
        catch (EngineException ex) when (ex.Code is "INTEGRATION_FORBIDDEN" or "INTEGRATION_RESOURCE_NOT_FOUND")
        {
            // Os comentários da busca, se vieram, continuam valendo; o que faltou fica dito.
            gaps[WorkItemDetail.CommentsPart] = JiraTicketReader.GapForbidden;
        }

        IReadOnlyList<WorkItemRemoteLink>? remote = null;
        try
        {
            remote = JiraTicketReader.RemoteLinks(await GetJsonAsync(access, $"/rest/api/3/issue/{key}/remotelink", ct));
            sources[WorkItemDetail.RemoteLinksPart] = JiraTicketReader.RemoteLinkEndpoint;
            gaps.Remove(WorkItemDetail.RemoteLinksPart);
        }
        catch (EngineException ex) when (ex.Code is "INTEGRATION_FORBIDDEN" or "INTEGRATION_RESOURCE_NOT_FOUND")
        {
            gaps[WorkItemDetail.RemoteLinksPart] = JiraTicketReader.GapForbidden;
        }

        return detail with { Comments = comments, CommentsTotal = total, RemoteLinks = remote, Sources = sources, Gaps = gaps.Count == 0 ? null : gaps };
    }

    // O servidor MCP só tem a busca: comentários e anexos vêm no que ela entrega, e links remotos não há como ler por aqui.
    private async Task<WorkItemDetail> FetchOAuthDetailAsync(ConnectorAccess access, string key, CancellationToken ct)
    {
        var session = await OpenOAuthAsync(access, ct);
        var data = await session.CallToolAsync(McpClient.SearchTool, SearchArguments(access, $"key = \"{key}\"", 1, null), ct);
        if (data["issues"] is not JsonArray issues) throw IntegrationErrors.InvalidResponse();
        var issue = ConnectorJson.Objects(issues).FirstOrDefault() ?? throw IntegrationErrors.ResourceNotFound();
        if (issue["fields"] is not JsonObject fields) throw IntegrationErrors.InvalidResponse();

        var detail = JiraTicketReader.FromFields(fields, AcceptanceField(access), oauth: true);
        var gaps = new Dictionary<string, string>(detail.Gaps ?? new Dictionary<string, string>(), StringComparer.Ordinal)
        {
            [WorkItemDetail.RemoteLinksPart] = JiraTicketReader.GapOAuthNotSupported
        };
        return detail with { Gaps = gaps };
    }

    private async Task<(IReadOnlyList<WorkItemComment>? Comments, int? Total)> AllCommentsAsync(ConnectorAccess access, string key, CancellationToken ct)
    {
        var collected = new JsonArray();
        var reported = 0;
        for (var page = 0; page < MaxCommentPages; page++)
        {
            // O servidor pode devolver menos que o pedido por página: a próxima começa onde a lista já chegou.
            var node = await GetJsonAsync(
                access, $"/rest/api/3/issue/{key}/comment?startAt={collected.Count}&maxResults={CommentPageSize}&orderBy=created", ct);
            if (node is not JsonObject block || block["comments"] is not JsonArray comments) throw IntegrationErrors.InvalidResponse();

            reported = block["total"] is JsonValue value && value.TryGetValue<int>(out var total) ? total : reported;
            foreach (var comment in comments) collected.Add(comment?.DeepClone());
            if (comments.Count == 0 || collected.Count >= reported) break;
        }
        return JiraTicketReader.CommentsOf(new JsonObject { ["comments"] = collected, ["total"] = Math.Max(reported, collected.Count) });
    }

    // A chave vira parte do caminho de uma chamada com a credencial: só passa a forma de chave do Jira e só do projeto vinculado.
    private static string ItemKey(string key, DataScope scope)
    {
        var normalized = (key ?? "").Trim().ToUpperInvariant();
        if (!IssueKeyPattern().IsMatch(normalized) || !normalized.StartsWith(NormalizeResourceKey(scope.Resource) + "-", StringComparison.Ordinal))
            throw IntegrationErrors.ResourceInvalid("A chave do item precisa ser do projeto vinculado, por exemplo APP-123.");
        return normalized;
    }

    private static string NormalizeResourceKey(string resource) => resource.Trim().ToUpperInvariant();

    public bool CanDownloadAttachments(ConnectorAccess access) => attachments is not null && !IsOAuth(access.Settings);

    public async Task<AttachmentDownload> DownloadAttachmentAsync(ConnectorAccess access, string attachmentId, long maxBytes, CancellationToken ct)
    {
        if (!CanDownloadAttachments(access)) return AttachmentDownload.Refused(AttachmentCodes.NotSupported);
        if (!AttachmentPolicy.IsValidId(attachmentId)) return AttachmentDownload.Refused(AttachmentCodes.InvalidId);

        var request = await RequestAsync(access, "/rest/api/3/attachment/content/" + attachmentId, ct);
        request = new ConnectorRequest(request.Url, new Dictionary<string, string>(request.Headers) { ["Accept"] = "*/*" });

        for (var hop = 0; hop <= MaxAttachmentRedirects; hop++)
        {
            AttachmentResponse response;
            try
            {
                response = await attachments!.GetAsync(request, maxBytes, ct);
            }
            catch (ConnectorTransportException)
            {
                throw IntegrationErrors.Unavailable();
            }

            if (response.Status is 301 or 302 or 303 or 307 or 308)
            {
                if (!response.Headers.TryGetValue("location", out var location)) return AttachmentDownload.Refused(AttachmentCodes.DownloadFailed);
                // O endereço do redirecionamento costuma levar uma assinatura: nunca vai a log, a erro nem ao disco, e a credencial não o acompanha.
                if (!Uri.TryCreate(request.Url, location, out var next) || next.Scheme != Uri.UriSchemeHttps || !IsAttachmentHost(next.Host))
                    return AttachmentDownload.Refused(AttachmentCodes.RedirectRefused);
                request = new ConnectorRequest(next, new Dictionary<string, string> { ["Accept"] = "*/*" });
                continue;
            }

            if (response.TooLarge) return AttachmentDownload.Refused(AttachmentCodes.TooLarge);
            switch (response.Status)
            {
                case 200 when response.Body is not null:
                    return AttachmentDownload.Of(response.Body);
                case 401 when hop == 0:
                    throw IntegrationErrors.AuthFailed();
                case 403:
                    return AttachmentDownload.Refused(AttachmentCodes.Forbidden);
                case 404 or 410:
                    return AttachmentDownload.Refused(AttachmentCodes.NotFound);
                case 429:
                    throw IntegrationErrors.RateLimited(clock.UtcNow + (RetryAfter(response) ?? TimeSpan.FromSeconds(60)));
                case >= 500:
                    throw IntegrationErrors.Unavailable();
                default:
                    return AttachmentDownload.Refused(AttachmentCodes.DownloadFailed);
            }
        }
        return AttachmentDownload.Refused(AttachmentCodes.RedirectRefused);
    }

    // O Jira entrega o anexo pelo serviço de mídia da Atlassian, num endereço assinado; qualquer outro destino é recusado.
    private static bool IsAttachmentHost(string host) =>
        host is "api.media.atlassian.com" or "media.atlassian.com" or "api.atlassian.com"
        || host.EndsWith(".media.atlassian.com", StringComparison.Ordinal)
        || SitePattern().IsMatch("https://" + host);

    private static TimeSpan? RetryAfter(AttachmentResponse response) =>
        response.Headers.TryGetValue("retry-after", out var text)
        && long.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
        && seconds is >= 0 and < 3600
            ? TimeSpan.FromSeconds(seconds)
            : null;

    [GeneratedRegex("^[A-Z][A-Z0-9_]{1,19}-[1-9][0-9]{0,9}$")]
    internal static partial Regex IssueKeyPattern();
}
