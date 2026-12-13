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
public sealed partial class JiraConnector(ConnectorClient client, IClock clock, McpClient? mcp = null, IAttachmentTransport? attachments = null, IConnectorWriteTransport? writes = null)
    : IOAuthConnector, IWorkItemDetailConnector, IAttachmentConnector, IIssuePublisher
{
    public const int PageSize = 100;

    // O servidor MCP devolve cada issue na visão completa, com histórico e descrição: páginas menores mantêm a resposta num tamanho
    // que se lê sem pressa. O tamanho real em projeto grande ainda não foi medido (desenho, «Ainda não verificado»).
    public const int OAuthPageSize = 50;
    public const string SiteSetting = "site";
    public const string EmailSetting = "email";

    /// <summary>Opcional: o campo personalizado (customfield_NNNNN) onde o site escreve os critérios de aceite. Sem ele, valem os da descrição.</summary>
    public const string AcceptanceFieldSetting = "acceptanceCriteriaField";

    /// <summary>
    /// Ausente (ou `classic`) é o token clássico, chamado no próprio site; `scoped` é o token com escopos, chamado pelo gateway;
    /// `oauth` é o login com a conta, que fala com o servidor MCP da Atlassian e leva um Bearer no lugar do segredo.
    /// </summary>
    public const string AccessModeSetting = "accessMode";
    public const string ScopedMode = "scoped";
    public const string ClassicMode = "classic";
    public const string OAuthMode = "oauth";
    public static readonly string[] RequiredScopes = ["read:jira-work", "read:jira-user"];

    /// <summary>Só para publicar o resultado de uma avaliação (comentar, criar defeito, anexar imagem). Ler não precisa dele.</summary>
    public static readonly string[] PublishScopes = ["write:jira-work"];

    // O servidor MCP entrega um conjunto fixo de campos por visão e descarta o resto sem erro: resolutiondate e duedate não chegam.
    // statuscategorychangedate e o histórico chegam, e deles sai a data de fechamento.
    private static readonly string[] OAuthFields =
    [
        "summary", "status", "issuetype", "assignee", "labels", "created", "updated", "statuscategorychangedate",
        "parent", "issuelinks", "fixVersions", "description", "priority", "changelog", "comment", "subtasks", "components", "attachment"
    ];

    public OAuthProfile OAuthProfile => AtlassianOAuth.Profile;

    private const string GatewayRoot = "https://api.atlassian.com/ex/jira/";
    private readonly ConcurrentDictionary<string, string> _cloudIds = new(StringComparer.Ordinal);

    private const string Fields = "summary,status,issuetype,assignee,labels,created,updated,resolutiondate,duedate,parent,issuelinks,fixVersions,description,priority," + JiraTicketReader.SearchFields;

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
            "o clássico tem o alcance inteiro da sua conta. Para o Spock publicar o resultado de uma avaliação (comentar e abrir defeitos), " +
            "inclua também write:jira-work; sem ele o Spock só lê.",
            RequiredScopes,
            PublishScopes),
        OAuth: new ConnectorOAuth(
            "Entrar com a conta Atlassian",
            "Você entra pelo navegador, na página da Atlassian, e escolhe o que o Spock pode ler. O Spock guarda uma autorização " +
            "renovável, não a sua senha, e só lê. Dá para revogá-la a qualquer momento em id.atlassian.com, em «Aplicativos " +
            "conectados», ou aqui, em «Desconectar».",
            [new ConnectorField(SiteSetting, "Endereço do site", "Por exemplo https://sua-empresa.atlassian.net.")],
            AtlassianOAuth.Profile.Scopes,
            [
                "O prazo (data de vencimento) das tarefas não chega por este acesso.",
                "A data de conclusão é aproximada: vem da última mudança de categoria do status."
            ]));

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

        var criteriaField = (settings.GetValueOrDefault(AcceptanceFieldSetting) ?? "").Trim();
        if (criteriaField.Length > 0)
        {
            if (!CustomFieldPattern().IsMatch(criteriaField))
                throw IntegrationErrors.SettingsInvalid("O campo dos critérios de aceite tem a forma customfield_10200.");
            normalized[AcceptanceFieldSetting] = criteriaField;
        }
        return normalized;
    }

    public IReadOnlyDictionary<string, string> NormalizeOAuthSettings(IReadOnlyDictionary<string, string> settings)
    {
        var site = (settings.GetValueOrDefault(SiteSetting) ?? "").Trim().TrimEnd('/').ToLowerInvariant();
        if (!SitePattern().IsMatch(site))
            throw IntegrationErrors.SettingsInvalid("O endereço do site precisa ser https://<nome>.atlassian.net.");
        return new Dictionary<string, string> { [SiteSetting] = site, [AccessModeSetting] = OAuthMode };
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
        if (IsOAuth(access.Settings)) return await ProbeOAuthAsync(access, ct);

        var myself = await GetJsonAsync(access, "/rest/api/3/myself", ct);
        return new ConnectionProbe(ConnectorJson.RequiredText(myself["displayName"]), []);
    }

    public async Task<ResourceProbe> ProbeResourceAsync(ConnectorAccess access, string resource, CancellationToken ct)
    {
        if (IsOAuth(access.Settings)) return await ProbeOAuthResourceAsync(access, resource, ct);

        var project = await GetJsonAsync(access, "/rest/api/3/project/" + NormalizeResource(resource), ct);
        return new ResourceProbe(NormalizeResource(ConnectorJson.RequiredText(project["key"])), ConnectorJson.RequiredText(project["name"]));
    }

    public async Task<SyncPage> FetchPageAsync(ConnectorAccess access, DataScope scope, SyncCursor cursor, CancellationToken ct)
    {
        if (!scope.DataKinds.Contains(DataKinds.Issues)) return new SyncPage([], null);
        if (IsOAuth(access.Settings)) return await FetchOAuthPageAsync(access, scope, cursor, ct);

        var query = $"/rest/api/3/search/jql?jql={Uri.EscapeDataString(Jql(scope, cursor))}&fields={FieldsFor(access)}&expand=changelog&maxResults={PageSize}";
        if (cursor.Page is not null) query += "&nextPageToken=" + Uri.EscapeDataString(cursor.Page);

        var result = await GetJsonAsync(access, query, ct);
        if (result["issues"] is not JsonArray issues) throw IntegrationErrors.InvalidResponse();

        var site = access.Settings[SiteSetting];
        var items = issues.OfType<JsonObject>().Select(issue => ToWorkItem(issue, site, acceptanceField: AcceptanceField(access))).ToList();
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

    // Chamada a ferramenta do servidor MCP, que lê com o Bearer que veio no segredo. A renovação do acesso é de quem monta o
    // ConnectorAccess (ConnectionService); aqui um 401 já quer dizer que a sessão se perdeu.
    private async Task<ConnectionProbe> ProbeOAuthAsync(ConnectorAccess access, CancellationToken ct)
    {
        var session = await OpenOAuthAsync(access, ct);
        var user = await session.CallToolAsync(McpClient.UserInfoTool, new JsonObject(), ct);
        _ = ConnectorJson.RequiredText(user["accountId"]);

        // O servidor só informa o identificador da conta, sem o nome: o cartão mostra o site. Os escopos concedidos ficam na sessão,
        // não aqui; quem guarda a conexão os preenche.
        return new ConnectionProbe($"Conta Atlassian em {SiteHost(access)}", []);
    }

    // A ferramenta de busca é o único caminho de leitura de projeto: um projeto que não existe, ou que a conta não alcança, vira
    // recusa da consulta. O nome vem do primeiro item; num projeto sem itens o nome é a própria chave.
    private async Task<ResourceProbe> ProbeOAuthResourceAsync(ConnectorAccess access, string resource, CancellationToken ct)
    {
        var key = NormalizeResource(resource);
        var session = await OpenOAuthAsync(access, ct);
        JsonNode data;
        try
        {
            data = await session.CallToolAsync(McpClient.SearchTool, SearchArguments(access, $"project = \"{key}\"", 1, null), ct);
        }
        catch (EngineException ex) when (ex.Code == IntegrationErrors.ToolRejectedCode)
        {
            throw IntegrationErrors.ResourceNotFound();
        }

        if (data["issues"] is not JsonArray issues) throw IntegrationErrors.InvalidResponse();
        var name = ConnectorJson.Objects(issues).Select(issue => ConnectorJson.Text(issue["fields"]?["project"]?["name"])).FirstOrDefault(n => n is not null);
        return new ResourceProbe(key, name ?? key);
    }

    private async Task<SyncPage> FetchOAuthPageAsync(ConnectorAccess access, DataScope scope, SyncCursor cursor, CancellationToken ct)
    {
        var session = await OpenOAuthAsync(access, ct);
        var data = await session.CallToolAsync(McpClient.SearchTool, SearchArguments(access, Jql(scope, cursor), OAuthPageSize, cursor.Page), ct);
        if (data["issues"] is not JsonArray issues) throw IntegrationErrors.InvalidResponse();

        var site = access.Settings[SiteSetting];
        var items = issues.OfType<JsonObject>().Select(issue => ToWorkItem(issue, site, oauth: true, acceptanceField: AcceptanceField(access))).ToList();
        var next = ConnectorJson.Flag(data["isLast"]) ? null : ConnectorJson.Text(data["nextPageToken"]);
        return new SyncPage(items, next);
    }

    private async Task<McpClient.McpSession> OpenOAuthAsync(ConnectorAccess access, CancellationToken ct)
    {
        if (mcp is null) throw IntegrationErrors.SettingsInvalid("Entrar com a conta do provedor não está disponível nesta versão.");
        if (access.Secret.Length == 0) throw IntegrationErrors.ReauthRequired();
        return await mcp.OpenAsync(access.Secret, ct);
    }

    // O servidor MCP aceita o endereço do site no lugar do identificador da nuvem, o que dispensa o escopo de leitura de contas.
    private static JsonObject SearchArguments(ConnectorAccess access, string jql, int maxResults, string? page)
    {
        var arguments = new JsonObject
        {
            ["cloudId"] = SiteHost(access),
            ["jql"] = jql,
            ["maxResults"] = maxResults,
            ["view"] = "full",
            ["fields"] = new JsonArray(OAuthFields.Concat(AcceptanceField(access) is { } extra ? [extra] : []).Select(field => (JsonNode?)JsonValue.Create(field)).ToArray())
        };
        if (page is not null) arguments["nextPageToken"] = page;
        return arguments;
    }

    private static string SiteHost(ConnectorAccess access)
    {
        var site = access.Settings.GetValueOrDefault(SiteSetting) ?? "";
        if (!SitePattern().IsMatch(site)) throw IntegrationErrors.SettingsInvalid("O endereço do site precisa ser https://<nome>.atlassian.net.");
        return site["https://".Length..];
    }

    private static bool IsOAuth(IReadOnlyDictionary<string, string> settings) =>
        settings.GetValueOrDefault(AccessModeSetting) == OAuthMode;

    private static WorkItem ToWorkItem(JsonObject issue, string site, bool oauth = false, string? acceptanceField = null)
    {
        var key = ConnectorJson.RequiredText(issue["key"]);
        var fields = issue["fields"] as JsonObject ?? throw IntegrationErrors.InvalidResponse();
        var status = fields["status"] as JsonObject;
        var assignee = ConnectorJson.Text(fields["assignee"]?["displayName"]);
        var category = ConnectorJson.Text(status?["statusCategory"]?["key"]) switch
        {
            "done" => StatusCategories.Done,
            "indeterminate" => StatusCategories.InProgress,
            _ => StatusCategories.Todo
        };
        var transitions = Transitions(issue);

        return new WorkItem(
            Kind: DataKinds.Issues,
            ExternalId: key,
            Title: ConnectorJson.Text(fields["summary"]) ?? "",
            Type: ConnectorJson.Text(fields["issuetype"]?["name"]) ?? "",
            Status: ConnectorJson.Text(status?["name"]) ?? "",
            StatusCategory: category,
            Assignees: assignee is null ? [] : [assignee],
            Labels: fields["labels"] is JsonArray labels ? labels.Select(ConnectorJson.Text).OfType<string>().ToList() : [],
            CreatedAt: ConnectorJson.RequiredDate(fields["created"]),
            UpdatedAt: ConnectorJson.RequiredDate(fields["updated"]),
            ClosedAt: oauth ? OAuthClosedAt(fields, category, transitions) : ConnectorJson.Date(fields["resolutiondate"]),
            // O servidor MCP não entrega o prazo do item: pelo login ele fica vazio, e o desenho manda a tela dizer isso.
            DueDate: oauth ? null : ConnectorJson.Day(fields["duedate"]),
            Parent: ConnectorJson.Text(fields["parent"]?["key"]),
            Url: $"{site}/browse/{key}",
            Transitions: transitions,
            BlockedBy: BlockedBy(fields),
            Milestones: Milestones(fields),
            Description: WorkItemText.Clip(AtlassianDocument.ToText(fields["description"])),
            Priority: ConnectorJson.Text(fields["priority"]?["name"]),
            Detail: JiraTicketReader.FromFields(fields, acceptanceField, oauth));
    }

    // resolutiondate não chega pelo MCP. statuscategorychangedate é a hora em que o item entrou na categoria atual e, num item concluído,
    // coincidiu ao segundo com a última transição de status em todos os casos medidos; sem o campo, vale a última transição.
    private static DateTimeOffset? OAuthClosedAt(JsonObject fields, string category, List<WorkItemTransition> transitions)
    {
        if (category != StatusCategories.Done) return null;
        return ConnectorJson.Date(fields["statuscategorychangedate"]) ?? (transitions.Count > 0 ? transitions[^1].At : null);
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

    [GeneratedRegex(@"^customfield_[0-9]{3,9}$")]
    private static partial Regex CustomFieldPattern();

    [GeneratedRegex(@"^https://[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.atlassian\.net$")]
    private static partial Regex SitePattern();

    [GeneratedRegex(@"^[^\s@:]+@[^\s@:]+\.[^\s@:]+$")]
    private static partial Regex EmailPattern();

    [GeneratedRegex("^[A-Z][A-Z0-9_]{1,19}$")]
    private static partial Regex ProjectKeyPattern();
}
