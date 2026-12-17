using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Mariliz.Application.Integrations;

// O caminho de escrita do Jira. Fica separado da leitura de propósito: só existe quando o motor do aplicativo entrega um transporte de
// escrita, e o login com a conta (que só lê) nunca chega aqui. Nada daqui repete uma escrita sozinho.
public sealed partial class JiraConnector
{
    public const int MaxIssueTypeLength = 60;

    public PublishAbility Ability(IReadOnlyDictionary<string, string> settings)
    {
        if (writes is null) return new PublishAbility(false, "Esta sessão do motor não publica no Jira: só o aplicativo escreve, e ele não está disponível aqui.");
        if (IsOAuth(settings))
            return new PublishAbility(false, "O login com a conta Atlassian só lê. Para publicar, conecte com um token de API ou com um token com escopos que inclua write:jira-work.");
        return new PublishAbility(true, null);
    }

    public async Task<PublishedIssue> AddCommentAsync(ConnectorAccess access, string issueKey, IReadOnlyList<RichBlock> body, CancellationToken ct)
    {
        if (!IssueKeyPattern().IsMatch(issueKey)) throw IntegrationErrors.ResourceInvalid("Informe a chave da tarefa do Jira, por exemplo APP-12.");
        var payload = new JsonObject { ["body"] = AtlassianDocumentWriter.Build(body) };
        var reply = await SendWriteAsync(access, $"/rest/api/3/issue/{issueKey}/comment", payload.ToJsonString(), null, ct);
        var id = ConnectorJson.Text(reply["id"]);
        if (id is null || !NumericId().IsMatch(id)) throw IntegrationErrors.InvalidResponse();
        return new PublishedIssue(issueKey, $"{SiteOf(access)}/browse/{issueKey}?focusedCommentId={id}");
    }

    public async Task<PublishedIssue> CreateIssueAsync(
        ConnectorAccess access, string projectKey, string issueType, string summary, IReadOnlyList<RichBlock> body, IReadOnlyList<string> labels, CancellationToken ct)
    {
        var project = NormalizeResource(projectKey);
        var type = issueType.Trim();
        if (type.Length is 0 or > MaxIssueTypeLength || type.Any(char.IsControl)) throw IntegrationErrors.WriteRejected("Informe o tipo do item (por exemplo Bug).");

        var fields = new JsonObject
        {
            ["project"] = new JsonObject { ["key"] = project },
            ["issuetype"] = new JsonObject { ["name"] = type },
            ["summary"] = summary,
            ["description"] = AtlassianDocumentWriter.Build(body),
            ["labels"] = new JsonArray([.. labels.Select(label => (JsonNode?)JsonValue.Create(label))])
        };
        var reply = await SendWriteAsync(access, "/rest/api/3/issue", new JsonObject { ["fields"] = fields }.ToJsonString(), null, ct);
        var key = ConnectorJson.Text(reply["key"]);
        if (key is null || !IssueKeyPattern().IsMatch(key)) throw IntegrationErrors.InvalidResponse();
        return new PublishedIssue(key, $"{SiteOf(access)}/browse/{key}");
    }

    public async Task<string?> StartWorkAsync(ConnectorAccess access, string issueKey, CancellationToken ct)
    {
        if (!IssueKeyPattern().IsMatch(issueKey)) throw IntegrationErrors.ResourceInvalid("Informe a chave da tarefa do Jira, por exemplo APP-12.");

        // A categoria do status (new, indeterminate, done) é a mesma em qualquer fluxo; o nome do status muda de projeto para projeto.
        var issue = await GetJsonAsync(access, $"/rest/api/3/issue/{issueKey}?fields=status", ct);
        if (ConnectorJson.Text(issue["fields"]?["status"]?["statusCategory"]?["key"]) != "new") return null;

        var listed = await GetJsonAsync(access, $"/rest/api/3/issue/{issueKey}/transitions", ct);
        var target = (listed["transitions"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Where(transition => ConnectorJson.Text(transition["to"]?["statusCategory"]?["key"]) == "indeterminate")
            .Select(transition => (Id: ConnectorJson.Text(transition["id"]), Name: ConnectorJson.Text(transition["to"]?["name"])))
            .FirstOrDefault(candidate => candidate.Id is not null && NumericId().IsMatch(candidate.Id));
        if (target.Id is null) return null;

        var payload = new JsonObject { ["transition"] = new JsonObject { ["id"] = target.Id } };
        await SendWriteAsync(access, $"/rest/api/3/issue/{issueKey}/transitions", payload.ToJsonString(), null, ct);
        return target.Name is { Length: > 0 } name ? (name.Length > 60 ? name[..60] : name) : "Em andamento";
    }

    public async Task AttachFileAsync(ConnectorAccess access, string issueKey, string fileName, byte[] content, CancellationToken ct)
    {
        if (!IssueKeyPattern().IsMatch(issueKey)) throw IntegrationErrors.ResourceInvalid("Informe a chave da tarefa do Jira, por exemplo APP-12.");
        if (!AttachmentNamePattern().IsMatch(fileName)) throw IntegrationErrors.WriteRejected("O nome do arquivo anexado não é aceito.");
        await SendWriteAsync(access, $"/rest/api/3/issue/{issueKey}/attachments", null, new ConnectorUpload(fileName, "image/png", content), ct);
    }

    private async Task<JsonNode> SendWriteAsync(ConnectorAccess access, string pathAndQuery, string? json, ConnectorUpload? upload, CancellationToken ct)
    {
        if (writes is null) throw IntegrationErrors.PublishUnavailable("Esta sessão do motor não publica no Jira.");
        if (IsOAuth(access.Settings)) throw IntegrationErrors.PublishUnavailable("O login com a conta Atlassian só lê.");

        var basis = await RequestAsync(access, pathAndQuery, ct);
        var headers = new Dictionary<string, string>(basis.Headers, StringComparer.OrdinalIgnoreCase);
        if (json is not null) headers["Content-Type"] = "application/json";
        // O Jira recusa o envio de arquivo sem este cabeçalho (proteção contra pedido forjado de outro site).
        if (upload is not null) headers["X-Atlassian-Token"] = "no-check";

        ConnectorResponse response;
        try
        {
            response = await writes.SendAsync(new ConnectorWriteRequest("POST", basis.Url, headers, json, upload), ct);
        }
        catch (ConnectorTransportException)
        {
            throw IntegrationErrors.WriteUncertain();
        }

        return Judge(response, IsScoped(access.Settings));
    }

    private JsonNode Judge(ConnectorResponse response, bool scoped)
    {
        switch (response.Status)
        {
            case >= 200 and < 300:
                try
                {
                    return JsonNode.Parse(response.Body) ?? new JsonObject();
                }
                catch (JsonException)
                {
                    // Um anexo devolve uma lista, e o corpo pode vir vazio: o que importa é que a escrita foi aceita.
                    return new JsonObject();
                }
            case 401:
                throw IntegrationErrors.AuthFailed(scoped
                    ? $"A Atlassian recusou o token ao escrever. Confira se ele ainda vale e se tem o escopo {string.Join(" e ", PublishScopes)}."
                    : "A Atlassian recusou o token ao escrever. Confira o e-mail e se o token ainda vale.");
            case 403:
                throw IntegrationErrors.Forbidden(
                    $"O Jira não deixou escrever. Confira se o token tem o escopo {string.Join(" e ", PublishScopes)} e se a conta pode comentar e criar itens neste projeto.");
            case 404 or 410:
                throw IntegrationErrors.ResourceNotFound();
            case 429:
                throw IntegrationErrors.RateLimited(clock.UtcNow + RetryAfter(response));
            case 400 or 413 or 422:
                throw IntegrationErrors.WriteRejected(RejectedFields(response.Body));
            case >= 500:
                throw IntegrationErrors.WriteUncertain();
            default:
                throw IntegrationErrors.InvalidResponse();
        }
    }

    private static TimeSpan RetryAfter(ConnectorResponse response) =>
        response.Headers.TryGetValue("retry-after", out var text) && int.TryParse(text.Trim(), out var seconds) && seconds is > 0 and < 3600
            ? TimeSpan.FromSeconds(seconds)
            : TimeSpan.FromSeconds(60);

    // O texto de erro do Jira não volta ao usuário (pode citar conteúdo): só os nomes dos campos que ele recusou.
    private static string RejectedFields(string body)
    {
        var names = new List<string>();
        try
        {
            if (JsonNode.Parse(body)?["errors"] is JsonObject errors)
                names.AddRange(errors.Select(pair => pair.Key).Where(name => FieldName().IsMatch(name)).Take(5));
        }
        catch (JsonException)
        {
        }

        return names.Count == 0
            ? "O Jira recusou o pedido. Confira o tipo do item e se o projeto exige algum campo obrigatório a mais."
            : $"O Jira recusou os campos: {string.Join(", ", names)}. Confira o tipo do item e se o projeto exige algum campo obrigatório a mais.";
    }

    private static string SiteOf(ConnectorAccess access)
    {
        var site = access.Settings.GetValueOrDefault(SiteSetting) ?? "";
        return SitePattern().IsMatch(site) ? site : throw IntegrationErrors.SettingsInvalid("O endereço do site precisa ser https://<nome>.atlassian.net.");
    }

    [GeneratedRegex("^[0-9]{1,20}$")]
    private static partial Regex NumericId();

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{0,79}$")]
    private static partial Regex AttachmentNamePattern();

    [GeneratedRegex("^[A-Za-z0-9_.-]{1,40}$")]
    private static partial Regex FieldName();
}
