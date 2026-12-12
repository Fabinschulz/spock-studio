using System.Text.Json.Nodes;
using Mariliz.Application.Execution;

namespace Mariliz.Application.Integrations;

// A pré-checagem do Jira: só GET, com a credencial da conexão, e só o que o propósito pede. O anexo não é baixado: pede-se o conteúdo
// com teto de um byte e sem seguir o redirecionamento, então o endereço assinado que o Jira devolve nunca é aberto, guardado nem dito.
public sealed partial class JiraConnector : IPreflightConnector
{
    private sealed record PreflightSample(string? Key, JsonObject? Fields);

    public async Task ProbeCapabilitiesAsync(
        ConnectorAccess access, DataScope scope, PreflightRequest request, Action<ProbeFinding> report, CancellationToken ct)
    {
        var wanted = request.Capabilities;
        var others = wanted.Where(capability => capability != PreflightCapabilities.JiraConnected).ToList();

        var connected = await RunAsync(PreflightCapabilities.JiraConnected, request, ct, token => ConnectedAsync(access, token));
        if (wanted.Contains(PreflightCapabilities.JiraConnected)) report(connected);
        if (connected.Status != PreflightStatus.Ok)
        {
            // Sem uma credencial que o Jira aceite, nada mais se confere; um problema passageiro vale para todas.
            foreach (var capability in others) report(connected with { Capability = capability });
            return;
        }
        if (others.Count == 0) return;

        PreflightSample? sample = null;
        ProbeFinding item;
        try
        {
            sample = await PreflightProbes.BoundedAsync(request.PerCall, ct, token => SampleAsync(access, scope, request.SampleKey, token));
            item = ProbeFinding.Ok(PreflightCapabilities.JiraReadItem);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && PreflightProbes.FindingOf(PreflightCapabilities.JiraReadItem, ex) is { } failed)
        {
            item = failed;
        }
        if (wanted.Contains(PreflightCapabilities.JiraReadItem)) report(item);
        if (item.Status != PreflightStatus.Ok)
        {
            foreach (var capability in others.Where(capability => capability != PreflightCapabilities.JiraReadItem))
                report(ProbeFinding.NotVerified(capability, PreflightReasons.NoSample));
            return;
        }

        if (wanted.Contains(PreflightCapabilities.JiraReadComments))
            report(await RunAsync(PreflightCapabilities.JiraReadComments, request, ct, token => CommentsAsync(access, sample, token)));
        if (wanted.Contains(PreflightCapabilities.JiraReadAttachments))
            report(await RunAsync(PreflightCapabilities.JiraReadAttachments, request, ct, token => AttachmentsAsync(access, scope, sample, request, token)));
    }

    private static async Task<ProbeFinding> RunAsync(string capability, PreflightRequest request, CancellationToken ct, Func<CancellationToken, Task<ProbeFinding>> check)
    {
        try
        {
            return await PreflightProbes.BoundedAsync(request.PerCall, ct, check);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && PreflightProbes.FindingOf(capability, ex) is { } finding)
        {
            return finding;
        }
    }

    private async Task<ProbeFinding> ConnectedAsync(ConnectorAccess access, CancellationToken ct)
    {
        await ProbeAsync(access, ct);
        return ProbeFinding.Ok(PreflightCapabilities.JiraConnected);
    }

    // O item de amostra: a tarefa da pessoa, se a chave é do projeto; senão o item mais recente do projeto. Projeto sem itens não é
    // erro: o item é lido (o projeto está ao alcance) e o resto fica sem amostra.
    private async Task<PreflightSample> SampleAsync(ConnectorAccess access, DataScope scope, string? sampleKey, CancellationToken ct)
    {
        var project = NormalizeResourceKey(scope.Resource);
        if (!IsOAuth(access.Settings) && TaskKey(sampleKey, project) is { } key)
        {
            var issue = await GetJsonAsync(access, $"/rest/api/3/issue/{key}?fields=summary,attachment", ct);
            return new PreflightSample(key, issue["fields"] as JsonObject ?? throw IntegrationErrors.InvalidResponse());
        }
        return await FirstIssueAsync(access, $"project = \"{project}\" ORDER BY updated DESC", ct);
    }

    private async Task<PreflightSample> FirstIssueAsync(ConnectorAccess access, string jql, CancellationToken ct)
    {
        JsonNode data;
        if (IsOAuth(access.Settings))
            data = await (await OpenOAuthAsync(access, ct)).CallToolAsync(McpClient.SearchTool, SearchArguments(access, jql, 1, null), ct);
        else
            data = await GetJsonAsync(access, $"/rest/api/3/search/jql?jql={Uri.EscapeDataString(jql)}&fields=summary,attachment&maxResults=1", ct);

        if (data["issues"] is not JsonArray issues) throw IntegrationErrors.InvalidResponse();
        var first = ConnectorJson.Objects(issues).FirstOrDefault();
        return first is null
            ? new PreflightSample(null, null)
            : new PreflightSample(ConnectorJson.Text(first["key"]), first["fields"] as JsonObject);
    }

    private async Task<ProbeFinding> CommentsAsync(ConnectorAccess access, PreflightSample? sample, CancellationToken ct)
    {
        if (sample?.Key is null) return ProbeFinding.NotVerified(PreflightCapabilities.JiraReadComments, PreflightReasons.NoSample);

        // Pelo login com a conta só existe a busca, e os comentários vêm no que ela entrega.
        if (IsOAuth(access.Settings))
            return sample.Fields?["comment"] is JsonObject
                ? ProbeFinding.Ok(PreflightCapabilities.JiraReadComments)
                : ProbeFinding.NotVerified(PreflightCapabilities.JiraReadComments, PreflightReasons.NotSupported);

        var page = await GetJsonAsync(access, $"/rest/api/3/issue/{sample.Key}/comment?maxResults=1", ct);
        return page is JsonObject { } block && block["comments"] is JsonArray
            ? ProbeFinding.Ok(PreflightCapabilities.JiraReadComments)
            : throw IntegrationErrors.InvalidResponse();
    }

    private async Task<ProbeFinding> AttachmentsAsync(
        ConnectorAccess access, DataScope scope, PreflightSample? sample, PreflightRequest request, CancellationToken ct)
    {
        // O que este acesso nunca entrega não depende de amostra: o login com a conta não alcança o conteúdo dos anexos.
        if (!CanDownloadAttachments(access)) return ProbeFinding.Missing(PreflightCapabilities.JiraReadAttachments, PreflightReasons.NotSupported);
        if (sample?.Key is null) return ProbeFinding.NotVerified(PreflightCapabilities.JiraReadAttachments, PreflightReasons.NoSample);

        var id = FirstAttachmentId(sample.Fields);
        if (id is null)
        {
            // O item de amostra não tem anexo: procura, no projeto, um que tenha, para o download ser testado de verdade.
            var withFiles = await PreflightProbes.BoundedAsync(request.PerCall, ct, token => FirstIssueAsync(
                access, $"project = \"{NormalizeResourceKey(scope.Resource)}\" AND attachments is not EMPTY ORDER BY updated DESC", token));
            id = FirstAttachmentId(withFiles.Fields);
        }
        if (id is null) return ProbeFinding.NotVerified(PreflightCapabilities.JiraReadAttachments, PreflightReasons.NoSample);

        var response = await ContentProbeAsync(access, id, ct);
        return response.Status switch
        {
            >= 200 and < 300 => ProbeFinding.Ok(PreflightCapabilities.JiraReadAttachments),
            301 or 302 or 303 or 307 or 308 => RedirectAllowed(response, access)
                ? ProbeFinding.Ok(PreflightCapabilities.JiraReadAttachments)
                : ProbeFinding.Missing(PreflightCapabilities.JiraReadAttachments, PreflightReasons.RedirectRefused),
            401 => ProbeFinding.Missing(PreflightCapabilities.JiraReadAttachments, PreflightReasons.CredentialRejected),
            403 => ProbeFinding.Missing(PreflightCapabilities.JiraReadAttachments, PreflightReasons.PermissionDenied),
            404 or 410 => ProbeFinding.NotVerified(PreflightCapabilities.JiraReadAttachments, PreflightReasons.NotFound),
            429 => ProbeFinding.NotVerified(PreflightCapabilities.JiraReadAttachments, PreflightReasons.RateLimited),
            >= 500 => ProbeFinding.NotVerified(PreflightCapabilities.JiraReadAttachments, PreflightReasons.ProviderUnavailable),
            _ => ProbeFinding.NotVerified(PreflightCapabilities.JiraReadAttachments, PreflightReasons.InvalidResponse)
        };
    }

    private async Task<AttachmentResponse> ContentProbeAsync(ConnectorAccess access, string id, CancellationToken ct)
    {
        var request = await RequestAsync(access, "/rest/api/3/attachment/content/" + id, ct);
        request = new ConnectorRequest(request.Url, new Dictionary<string, string>(request.Headers) { ["Accept"] = "*/*" });
        try
        {
            return await attachments!.GetAsync(request, 1, ct);
        }
        catch (ConnectorTransportException)
        {
            throw IntegrationErrors.Unavailable();
        }
    }

    // Só o destino é conferido, como no download de verdade; o endereço assinado não é guardado.
    private static bool RedirectAllowed(AttachmentResponse response, ConnectorAccess access) =>
        response.Headers.TryGetValue("location", out var location)
        && Uri.TryCreate(new Uri(access.Settings.GetValueOrDefault(SiteSetting) ?? "https://invalid.invalid"), location, out var next)
        && next.Scheme == Uri.UriSchemeHttps
        && IsAttachmentHost(next.Host);

    private static string? FirstAttachmentId(JsonObject? fields) =>
        fields?["attachment"] is JsonArray list
            ? ConnectorJson.Objects(list).Select(entry => ConnectorJson.Text(entry["id"])).FirstOrDefault(AttachmentPolicy.IsValidId)
            : null;

    private static string? TaskKey(string? key, string project)
    {
        var normalized = (key ?? "").Trim().ToUpperInvariant();
        return IssueKeyPattern().IsMatch(normalized) && normalized.StartsWith(project + "-", StringComparison.Ordinal) ? normalized : null;
    }
}
