using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Integrations;

// O site precisa ser *.atlassian.net: a credencial nunca é enviada a outro domínio, só ao site ou, no token com escopos, ao gateway
// api.atlassian.com. Jira Server e Data Center não são atendidos.
public sealed partial class JiraConnector(ConnectorClient client, IClock clock) : IIntegrationConnector
{
    public const int PageSize = 100;
    public const string SiteSetting = "site";
    public const string EmailSetting = "email";

    /// <summary>Ausente (ou `classic`) é o token clássico, chamado no próprio site; `scoped` é o token com escopos, chamado pelo gateway.</summary>
    public const string AccessModeSetting = "accessMode";
    public const string ScopedMode = "scoped";
    public const string ClassicMode = "classic";
    public static readonly string[] RequiredScopes = ["read:jira-work", "read:jira-user"];

    private const string GatewayRoot = "https://api.atlassian.com/ex/jira/";
    private readonly ConcurrentDictionary<string, string> _cloudIds = new(StringComparer.Ordinal);

    private const string Fields = "summary,status,issuetype,assignee,labels,created,updated,resolutiondate,duedate,parent,issuelinks,fixVersions,description,priority";

    public ConnectorDescriptor Descriptor { get; } = new(
        IntegrationProviders.Jira,
        "Jira Cloud",
        "1.0.0",
        Settings:
        [
            new ConnectorField(SiteSetting, "Endereço do site", "Por exemplo https://sua-empresa.atlassian.net."),
            new ConnectorField(EmailSetting, "E-mail da conta", "O e-mail da conta Atlassian dona do token.")
        ],
        Secret: new ConnectorField("token", "Token de API", "Um token de API da conta Atlassian."),
        Resource: new ConnectorField("project", "Projeto do Jira", "A chave do projeto, por exemplo APP."),
        DataKinds: [new ConnectorDataKind(DataKinds.Issues, "Issues")],
        ScopesNote: "O token de API não informa escopos: o alcance é o da conta no Jira.",
        ScopedToken: new ConnectorScopedToken(
            "Token com escopos",
            "O token só alcança o que os escopos permitem (leitura de tarefas e de perfis). É o tipo que a Atlassian recomenda: " +
            "o clássico tem o alcance inteiro da sua conta.",
            RequiredScopes));

    public IReadOnlyDictionary<string, string> NormalizeSettings(IReadOnlyDictionary<string, string> settings)
    {
        var site = (settings.GetValueOrDefault(SiteSetting) ?? "").Trim().TrimEnd('/').ToLowerInvariant();
        if (!SitePattern().IsMatch(site))
            throw IntegrationErrors.SettingsInvalid("O endereço do site precisa ser https://<nome>.atlassian.net.");

        var email = (settings.GetValueOrDefault(EmailSetting) ?? "").Trim();
        if (email.Length is < 3 or > 254 || !EmailPattern().IsMatch(email))
            throw IntegrationErrors.SettingsInvalid("Informe o e-mail da conta Atlassian.");

        var normalized = new Dictionary<string, string> { [SiteSetting] = site, [EmailSetting] = email };
        switch ((settings.GetValueOrDefault(AccessModeSetting) ?? "").Trim())
        {
            case "" or ClassicMode: break;
            case ScopedMode: normalized[AccessModeSetting] = ScopedMode; break;
            default: throw IntegrationErrors.SettingsInvalid("Escolha token com escopos ou token clássico.");
        }
        return normalized;
    }

    public string NormalizeResource(string resource)
    {
        var key = resource.Trim().ToUpperInvariant();
        if (!ProjectKeyPattern().IsMatch(key))
            throw IntegrationErrors.ResourceInvalid("Informe a chave do projeto do Jira, por exemplo APP.");
        return key;
    }

    public async Task<ConnectionProbe> ProbeAsync(ConnectorAccess access, CancellationToken ct)
    {
        var myself = await GetJsonAsync(access, "/rest/api/3/myself", ct);
        return new ConnectionProbe(ConnectorJson.RequiredText(myself["displayName"]), []);
    }

    public async Task<ResourceProbe> ProbeResourceAsync(ConnectorAccess access, string resource, CancellationToken ct)
    {
        var project = await GetJsonAsync(access, "/rest/api/3/project/" + NormalizeResource(resource), ct);
        return new ResourceProbe(NormalizeResource(ConnectorJson.RequiredText(project["key"])), ConnectorJson.RequiredText(project["name"]));
    }

    public async Task<SyncPage> FetchPageAsync(ConnectorAccess access, DataScope scope, SyncCursor cursor, CancellationToken ct)
    {
        if (!scope.DataKinds.Contains(DataKinds.Issues)) return new SyncPage([], null);

        var query = $"/rest/api/3/search/jql?jql={Uri.EscapeDataString(Jql(scope, cursor))}&fields={Fields}&expand=changelog&maxResults={PageSize}";
        if (cursor.Page is not null) query += "&nextPageToken=" + Uri.EscapeDataString(cursor.Page);

        var result = await GetJsonAsync(access, query, ct);
        if (result["issues"] is not JsonArray issues) throw IntegrationErrors.InvalidResponse();

        var site = access.Settings[SiteSetting];
        var items = issues.OfType<JsonObject>().Select(issue => ToWorkItem(issue, site)).ToList();
        var next = ConnectorJson.Flag(result["isLast"]) ? null : ConnectorJson.Text(result["nextPageToken"]);
        return new SyncPage(items, next);
    }

    /// <summary>
    /// O JQL interpreta data absoluta no fuso da conta, que o motor não conhece. A janela relativa em minutos não depende de
    /// fuso; a folga cobre a diferença de relógio, e reler um item já gravado não o altera.
    /// </summary>
    private string Jql(DataScope scope, SyncCursor cursor)
    {
        var jql = $"project = \"{NormalizeResource(scope.Resource)}\"";
        if (cursor.UpdatedSince is { } since)
        {
            var minutes = Math.Max(0, (long)Math.Ceiling((clock.UtcNow - since).TotalMinutes)) + 5;
            jql += $" AND updated >= -{minutes.ToString(CultureInfo.InvariantCulture)}m";
        }
        return jql + " ORDER BY updated ASC";
    }

    private static WorkItem ToWorkItem(JsonObject issue, string site)
    {
        var key = ConnectorJson.RequiredText(issue["key"]);
        var fields = issue["fields"] as JsonObject ?? throw IntegrationErrors.InvalidResponse();
        var status = fields["status"] as JsonObject;
        var assignee = ConnectorJson.Text(fields["assignee"]?["displayName"]);

        return new WorkItem(
            Kind: DataKinds.Issues,
            ExternalId: key,
            Title: ConnectorJson.Text(fields["summary"]) ?? "",
            Type: ConnectorJson.Text(fields["issuetype"]?["name"]) ?? "",
            Status: ConnectorJson.Text(status?["name"]) ?? "",
            StatusCategory: ConnectorJson.Text(status?["statusCategory"]?["key"]) switch
            {
                "done" => StatusCategories.Done,
                "indeterminate" => StatusCategories.InProgress,
                _ => StatusCategories.Todo
            },
            Assignees: assignee is null ? [] : [assignee],
            Labels: fields["labels"] is JsonArray labels ? labels.Select(ConnectorJson.Text).OfType<string>().ToList() : [],
            CreatedAt: ConnectorJson.RequiredDate(fields["created"]),
            UpdatedAt: ConnectorJson.RequiredDate(fields["updated"]),
            ClosedAt: ConnectorJson.Date(fields["resolutiondate"]),
            DueDate: ConnectorJson.Day(fields["duedate"]),
            Parent: ConnectorJson.Text(fields["parent"]?["key"]),
            Url: $"{site}/browse/{key}",
            Transitions: Transitions(issue),
            BlockedBy: BlockedBy(fields),
            Milestones: Milestones(fields),
            Description: WorkItemText.Clip(AtlassianDocument.ToText(fields["description"])),
            Priority: ConnectorJson.Text(fields["priority"]?["name"]));
    }

    // Com inwardIssue, a relação deste item com o outro é a descrição de entrada ("is blocked by"). Só o tipo padrão "Blocks" é lido porque os campos de bloqueio mudam em cada site; um site que o renomeou não vira "sem bloqueio". Sem o campo, devolve null (não lido).
    private static List<string>? BlockedBy(JsonObject fields)
    {
        if (fields["issuelinks"] is not JsonArray links) return null;

        return ConnectorJson.Objects(links)
            .Where(link => link["inwardIssue"] is JsonObject && IsBlocksLink(link["type"] as JsonObject))
            .Select(link => link["inwardIssue"] as JsonObject)
            .Where(blocker => ConnectorJson.Text(blocker?["fields"]?["status"]?["statusCategory"]?["key"]) != "done")
            .Select(blocker => ConnectorJson.Text(blocker?["key"]))
            .OfType<string>()
            .ToList();
    }

    // Sem o campo, devolve null (não lido); com o campo vazio, lista vazia (o item não tem versão).
    private static List<WorkItemMilestone>? Milestones(JsonObject fields)
    {
        if (fields["fixVersions"] is not JsonArray versions) return null;
        return ConnectorJson.Objects(versions)
            .Select(version => (Name: ConnectorJson.Text(version["name"]), Due: ConnectorJson.Day(version["releaseDate"])))
            .Where(version => !string.IsNullOrEmpty(version.Name))
            .Select(version => new WorkItemMilestone(version.Name!, version.Due))
            .ToList();
    }

    private static bool IsBlocksLink(JsonObject? type) =>
        string.Equals(ConnectorJson.Text(type?["name"]), "Blocks", StringComparison.OrdinalIgnoreCase)
        || string.Equals(ConnectorJson.Text(type?["inward"]), "is blocked by", StringComparison.OrdinalIgnoreCase);

    private static List<WorkItemTransition> Transitions(JsonObject issue) =>
        ConnectorJson.Objects(issue["changelog"]?["histories"])
            .SelectMany(history => ConnectorJson.Objects(history["items"])
                .Where(change => ConnectorJson.Text(change["field"]) == "status" && ConnectorJson.Date(history["created"]) is not null)
                .Select(change => new WorkItemTransition(
                    ConnectorJson.Date(history["created"])!.Value,
                    ConnectorJson.Text(change["fromString"]) ?? "",
                    ConnectorJson.Text(change["toString"]) ?? "")))
            .OrderBy(transition => transition.At)
            .ToList();

    private static bool IsScoped(IReadOnlyDictionary<string, string> settings) =>
        settings.GetValueOrDefault(AccessModeSetting) == ScopedMode;

    // A Atlassian recusa com 401 tanto o token revogado quanto o token com escopo faltando; o texto diz os dois caminhos.
    private async Task<JsonNode> GetJsonAsync(ConnectorAccess access, string pathAndQuery, CancellationToken ct)
    {
        var scoped = IsScoped(access.Settings);
        try
        {
            return ConnectorJson.Parse(await client.GetAsync(await RequestAsync(access, pathAndQuery, ct), ct));
        }
        catch (EngineException ex) when (ex.Code == IntegrationErrors.AuthFailedCode)
        {
            throw IntegrationErrors.AuthFailed(scoped
                ? "A Atlassian recusou o token. Confira o e-mail, se o token ainda vale (um token pessoal sem uso por 90 dias é revogado) " +
                  $"e se ele tem os escopos {string.Join(" e ", RequiredScopes)}."
                : "A Atlassian recusou o token. Confira o e-mail e se o token ainda vale (um token pessoal sem uso por 90 dias é revogado). " +
                  "Se ele foi criado com escopos, conecte pelo tipo «Token com escopos».");
        }
        catch (EngineException ex) when (scoped && ex.Code == "INTEGRATION_FORBIDDEN")
        {
            throw IntegrationErrors.Forbidden($"O token não tem permissão para isso. Confira os escopos: {string.Join(" e ", RequiredScopes)}.");
        }
    }

    private async Task<ConnectorRequest> RequestAsync(ConnectorAccess access, string pathAndQuery, CancellationToken ct)
    {
        var site = access.Settings.GetValueOrDefault(SiteSetting) ?? "";
        if (!SitePattern().IsMatch(site)) throw IntegrationErrors.SettingsInvalid("O endereço do site precisa ser https://<nome>.atlassian.net.");
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{access.Settings.GetValueOrDefault(EmailSetting)}:{access.Secret}"));
        var root = IsScoped(access.Settings) ? GatewayRoot + await CloudIdAsync(site, ct) : site;
        return new ConnectorRequest(new Uri(root + pathAndQuery), new Dictionary<string, string>
        {
            ["Authorization"] = "Basic " + basic,
            ["Accept"] = "application/json"
        });
    }

    // O gateway endereça o site pelo identificador da nuvem, que o próprio site publica sem credencial. O valor entra no caminho de
    // uma URL com a credencial, então só passa o formato de identificador.
    private async Task<string> CloudIdAsync(string site, CancellationToken ct)
    {
        if (_cloudIds.TryGetValue(site, out var known)) return known;

        var response = await client.GetAsync(
            new ConnectorRequest(new Uri(site + "/_edge/tenant_info"), new Dictionary<string, string> { ["Accept"] = "application/json" }), ct);
        if (response.Status is 404 or 410)
            throw IntegrationErrors.SettingsInvalid("Não encontrei um site do Jira neste endereço. Confira se é o endereço que você usa para abrir o Jira.");

        var id = ConnectorJson.Text(ConnectorJson.Parse(response)["cloudId"]);
        if (id is null || !CloudIdPattern().IsMatch(id)) throw IntegrationErrors.InvalidResponse();
        return _cloudIds[site] = id;
    }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9-]{7,63}$")]
    private static partial Regex CloudIdPattern();

    [GeneratedRegex(@"^https://[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.atlassian\.net$")]
    private static partial Regex SitePattern();

    [GeneratedRegex(@"^[^\s@:]+@[^\s@:]+\.[^\s@:]+$")]
    private static partial Regex EmailPattern();

    [GeneratedRegex("^[A-Z][A-Z0-9_]{1,19}$")]
    private static partial Regex ProjectKeyPattern();
}
