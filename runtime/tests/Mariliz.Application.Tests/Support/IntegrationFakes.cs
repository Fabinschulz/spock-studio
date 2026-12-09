using System.Text;
using System.Text.Json.Nodes;
using System.Web;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests.Support;

internal sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 11, 10, 12, 0, 0, TimeSpan.Zero);
}

internal sealed class MemoryVault : ISecretVault
{
    public Dictionary<string, string> Secrets { get; } = [];
    public bool Available { get; set; } = true;
    public void Store(string connectionId, string secret) => Secrets[connectionId] = secret;
    public bool TryRead(string connectionId, out string secret) => Secrets.TryGetValue(connectionId, out secret!);
    public void Remove(string connectionId) => Secrets.Remove(connectionId);
}

internal sealed class MemoryAudit : IAuditLog, IAuditReader
{
    private readonly List<AuditRecord> _records = [];

    public List<(string Action, string Detail)> Entries { get; } = [];

    // O harness liga ao relógio de teste; sem isso, é a hora de verdade.
    public Func<DateTimeOffset> Now { get; set; } = () => DateTimeOffset.UtcNow;

    // Como um disco que recusa gravar.
    public string? FailOnAction { get; set; }

    public void Record(string action, JsonObject detail)
    {
        if (action == FailOnAction) throw new IOException("disco recusou");
        Entries.Add((action, detail.ToJsonString()));
        _records.Add(new AuditRecord(_records.Count + 1, Now(), action, detail.DeepClone().AsObject()));
    }

    public IReadOnlyList<AuditRecord> ReadAll() => [.. _records];
}

internal sealed class FakeConnectorTransport : IConnectorTransport
{
    public List<ConnectorRequest> Requests { get; } = [];
    public Func<ConnectorRequest, ConnectorResponse> Handler { get; set; } = _ => new ConnectorResponse(404, Headers(), "{}");

    public Task<ConnectorResponse> GetAsync(ConnectorRequest request, CancellationToken ct)
    {
        Requests.Add(request);
        return Task.FromResult(Handler(request));
    }

    public static Dictionary<string, string> Headers(params (string Name, string Value)[] headers) =>
        headers.ToDictionary(h => h.Name, h => h.Value, StringComparer.OrdinalIgnoreCase);

    public static ConnectorResponse Json(JsonNode body, params (string Name, string Value)[] headers) =>
        new(200, Headers(headers), body.ToJsonString());
}

// O login do gh deste computador: lido a cada uso, nunca guardado. `Failure` é o gh ausente ou deslogado.
internal sealed class FakeCliCredentialReader : ICliCredentialReader
{
    public string Token { get; set; } = FakeGitHub.Token;
    public Exception? Failure { get; set; }
    public int Reads { get; private set; }

    public bool Supports(string provider) => provider == IntegrationProviders.GitHub;

    public Task<string> ReadAsync(string provider, CancellationToken ct)
    {
        Reads++;
        return Failure is null ? Task.FromResult(Token) : Task.FromException<string>(Failure);
    }
}

internal sealed class FakeGitHub
{
    public const string Token = "ghp_token-de-teste-0001";
    public const string Repository = "acme/app";

    public List<JsonObject> Issues { get; } = [];
    public int PageSize { get; set; } = 2;
    public Func<int, ConnectorResponse?>? FailPage { get; set; }

    public ConnectorResponse Respond(ConnectorRequest request)
    {
        Assert.Equal("api.github.com", request.Url.Host);
        if (request.Headers.GetValueOrDefault("Authorization") != "Bearer " + Token)
            return new ConnectorResponse(401, FakeConnectorTransport.Headers(), "{\"message\":\"Bad credentials\"}");

        // Como no GitHub real, dono e repositório não diferenciam maiúsculas e a resposta traz o nome canônico.
        var path = request.Url.AbsolutePath.ToLowerInvariant();
        if (path == "/user")
            return FakeConnectorTransport.Json(new JsonObject { ["login"] = "octo" }, ("x-oauth-scopes", "repo, read:org"));
        if (path == "/repos/" + Repository)
            return FakeConnectorTransport.Json(new JsonObject { ["full_name"] = Repository });
        if (path.StartsWith("/repos/" + Repository + "/pulls/", StringComparison.Ordinal) || path.StartsWith("/repos/" + Repository + "/commits/", StringComparison.Ordinal))
            return RespondPull(path, HttpUtility.ParseQueryString(request.Url.Query));
        if (path != "/repos/" + Repository + "/issues")
            return new ConnectorResponse(404, FakeConnectorTransport.Headers(), "{\"message\":\"Not Found\"}");

        var query = HttpUtility.ParseQueryString(request.Url.Query);
        var page = int.Parse(query["page"] ?? "1");
        if (FailPage?.Invoke(page) is { } failure) return failure;

        var since = query["since"] is { } text ? DateTimeOffset.Parse(text) : (DateTimeOffset?)null;
        var matching = Issues
            .Where(i => since is null || DateTimeOffset.Parse(i["updated_at"]!.GetValue<string>()) >= since)
            .OrderBy(i => DateTimeOffset.Parse(i["updated_at"]!.GetValue<string>()))
            .ToList();
        var slice = matching.Skip((page - 1) * PageSize).Take(PageSize).Select(i => i.DeepClone()).ToArray();
        var more = matching.Count > page * PageSize;
        return FakeConnectorTransport.Json(new JsonArray(slice),
            more ? [("link", $"<https://api.github.com/repositories/1/issues?page={page + 1}>; rel=\"next\"")] : []);
    }

    // O que o GitHub devolve de um pull request além da lista de issues; sem configuração, um pull request simples, sem arquivos nem checks.
    public Dictionary<int, FakePull> Pulls { get; } = [];

    public FakePull Pull(int number) => Pulls.TryGetValue(number, out var pull) ? pull : Pulls[number] = new FakePull(number);

    private ConnectorResponse RespondPull(string path, System.Collections.Specialized.NameValueCollection query)
    {
        var parts = path["/repos/".Length..].Split('/');
        // acme/app/pulls/{n}[/files|/reviews] ou acme/app/commits/{sha}/(check-runs|status)
        var number = parts[2] == "pulls" ? int.Parse(parts[3]) : Pulls.Values.Where(p => p.Sha == parts[3]).Select(p => p.Number).DefaultIfEmpty(-1).First();
        if (number < 0) return new ConnectorResponse(404, FakeConnectorTransport.Headers(), "{}");
        var pull = Pull(number);
        var kind = parts.Length > 4 ? parts[4] : "";
        if (pull.Fail?.Invoke(kind) is { } failure) return failure;
        var size = int.Parse(query["per_page"] ?? "30");
        var page = int.Parse(query["page"] ?? "1");

        switch (kind)
        {
            case "":
                return FakeConnectorTransport.Json(pull.Body());
            case "files":
                return FakeConnectorTransport.Json(new JsonArray(pull.Files.Take(size).Select(file => (JsonNode)new JsonObject
                {
                    ["filename"] = file.Path, ["status"] = file.Status, ["additions"] = file.Additions, ["deletions"] = file.Deletions,
                    ["patch"] = "@@ nao deve ser lido @@"
                }).ToArray()));
            case "reviews":
                var slice = pull.Reviews.Skip((page - 1) * size).Take(size).Select(review => (JsonNode)new JsonObject
                {
                    ["user"] = new JsonObject { ["login"] = review.Login }, ["state"] = review.State, ["submitted_at"] = review.At
                }).ToArray();
                return FakeConnectorTransport.Json(new JsonArray(slice),
                    pull.Reviews.Count > page * size ? [("link", $"<https://api.github.com/repositories/1/pulls/{number}/reviews?page={page + 1}>; rel=\"next\"")] : []);
            case "check-runs":
                if (pull.ChecksForbidden) return new ConnectorResponse(403, FakeConnectorTransport.Headers(), "{\"message\":\"Resource not accessible\"}");
                return FakeConnectorTransport.Json(new JsonObject
                {
                    ["total_count"] = pull.CheckRuns.Count,
                    ["check_runs"] = new JsonArray(pull.CheckRuns.Take(size).Select(run => (JsonNode)new JsonObject
                    {
                        ["name"] = run.Name, ["status"] = run.Status, ["conclusion"] = run.Conclusion, ["completed_at"] = run.Status == "completed" ? "2026-11-20T10:00:00Z" : null
                    }).ToArray())
                });
            case "status":
                return FakeConnectorTransport.Json(new JsonObject
                {
                    ["state"] = pull.Statuses.Count == 0 ? "pending" : pull.Statuses.Any(s => s.State is "failure" or "error") ? "failure" : pull.Statuses.Any(s => s.State == "pending") ? "pending" : "success",
                    ["total_count"] = pull.Statuses.Count,
                    ["statuses"] = new JsonArray(pull.Statuses.Select(s => (JsonNode)new JsonObject { ["context"] = s.Context, ["state"] = s.State }).ToArray())
                });
            default:
                return new ConnectorResponse(404, FakeConnectorTransport.Headers(), "{}");
        }
    }

    public static JsonObject Issue(int number, string updatedAt, bool open = true, bool pullRequest = false, string? mergedAt = null) => new()
    {
        ["number"] = number,
        ["title"] = "Item " + number,
        ["state"] = open ? "open" : "closed",
        ["state_reason"] = open ? null : "completed",
        ["assignees"] = new JsonArray(new JsonObject { ["login"] = "dev-" + number }),
        ["labels"] = new JsonArray(new JsonObject { ["name"] = "backend" }),
        ["created_at"] = "2026-10-01T09:00:00Z",
        ["updated_at"] = updatedAt,
        ["closed_at"] = open ? null : updatedAt,
        ["html_url"] = $"https://github.com/{Repository}/issues/{number}",
        ["pull_request"] = pullRequest ? new JsonObject { ["merged_at"] = mergedAt } : null
    };
}

internal sealed class FakePull(int number)
{
    public int Number { get; } = number;

    // Minúsculas e só hexadecimal: o servidor de teste compara o caminho em minúsculas.
    public string Sha { get; } = ("c0ffee" + number.ToString("D4", System.Globalization.CultureInfo.InvariantCulture)).PadRight(40, '0');
    public string Branch { get; set; } = "feature/frete";
    public string BaseBranch { get; set; } = "main";
    public string MergeableState { get; set; } = "clean";
    public bool Draft { get; set; }
    public int Additions { get; set; } = 120;
    public int Deletions { get; set; } = 30;
    public int? ChangedFiles { get; set; }
    public int ReviewComments { get; set; } = 3;
    public List<(string Path, string Status, int Additions, int Deletions)> Files { get; } = [];
    public List<(string Login, string State, string At)> Reviews { get; } = [];
    public List<string> RequestedReviewers { get; } = [];
    public List<(string Name, string Status, string? Conclusion)> CheckRuns { get; } = [];
    public List<(string Context, string State)> Statuses { get; } = [];
    public bool ChecksForbidden { get; set; }

    // Recebe o trecho pedido (files, reviews, check-runs, status ou vazio para o próprio pull request).
    public Func<string, ConnectorResponse?>? Fail { get; set; }

    public JsonObject Body() => new()
    {
        ["number"] = Number,
        ["head"] = new JsonObject { ["ref"] = Branch, ["sha"] = Sha },
        ["base"] = new JsonObject { ["ref"] = BaseBranch },
        ["mergeable_state"] = MergeableState,
        ["draft"] = Draft,
        ["additions"] = Additions,
        ["deletions"] = Deletions,
        ["changed_files"] = ChangedFiles ?? Files.Count,
        ["review_comments"] = ReviewComments,
        ["requested_reviewers"] = new JsonArray(RequestedReviewers.Select(login => (JsonNode)new JsonObject { ["login"] = login }).ToArray()),
        ["requested_teams"] = new JsonArray()
    };
}

internal sealed class FakeJira
{
    public const string Site = "https://acme.atlassian.net";
    public const string Email = "ana@example.com";
    public const string Token = "jira-token-de-teste-0001";
    public const string CloudId = "0a1b2c3d-4e5f-6a7b-8c9d-0e1f2a3b4c5d";

    public List<string> SeenJql { get; } = [];
    public List<JsonObject> Issues { get; } = [];
    public List<string> Hosts { get; } = [];
    public int TenantLookups { get; private set; }

    /// <summary>O que o site publica em /_edge/tenant_info; nulo é um site que não existe.</summary>
    public string? TenantCloudId { get; set; } = CloudId;

    public ConnectorResponse Respond(ConnectorRequest request)
    {
        var host = request.Url.Host;
        Hosts.Add(host);
        if (host == "acme.atlassian.net" && request.Url.AbsolutePath == "/_edge/tenant_info")
        {
            // O identificador é público: pedir não leva credencial.
            Assert.False(request.Headers.ContainsKey("Authorization"));
            TenantLookups++;
            return TenantCloudId is null
                ? new ConnectorResponse(404, FakeConnectorTransport.Headers(), "")
                : FakeConnectorTransport.Json(new JsonObject { ["cloudId"] = TenantCloudId });
        }

        var gateway = host == "api.atlassian.com";
        Assert.True(gateway || host == "acme.atlassian.net");
        var expected = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Email}:{Token}"));
        if (request.Headers.GetValueOrDefault("Authorization") != expected)
            return new ConnectorResponse(401, FakeConnectorTransport.Headers(), "{}");

        var path = request.Url.AbsolutePath;
        if (gateway)
        {
            var prefix = "/ex/jira/" + CloudId;
            if (!path.StartsWith(prefix + "/", StringComparison.Ordinal)) return new ConnectorResponse(404, FakeConnectorTransport.Headers(), "{}");
            path = path[prefix.Length..];
        }
        if (path == "/rest/api/3/myself") return FakeConnectorTransport.Json(new JsonObject { ["displayName"] = "Ana Souza" });
        if (path == "/rest/api/3/project/APP") return FakeConnectorTransport.Json(new JsonObject { ["key"] = "APP", ["name"] = "Aplicativo" });
        if (path != "/rest/api/3/search/jql") return new ConnectorResponse(404, FakeConnectorTransport.Headers(), "{}");

        var query = HttpUtility.ParseQueryString(request.Url.Query);
        SeenJql.Add(query["jql"] ?? "");
        var second = query["nextPageToken"] == "t2";
        var slice = second ? Issues.Skip(1) : Issues.Take(1);
        var body = new JsonObject { ["issues"] = new JsonArray(slice.Select(i => i.DeepClone()).ToArray()) };
        if (!second && Issues.Count > 1) body["nextPageToken"] = "t2";
        else body["isLast"] = true;
        return FakeConnectorTransport.Json(body);
    }

    public static JsonObject Issue(string key, string updated, string category, string status) => new()
    {
        ["key"] = key,
        ["fields"] = new JsonObject
        {
            ["summary"] = "História " + key,
            ["status"] = new JsonObject { ["name"] = status, ["statusCategory"] = new JsonObject { ["key"] = category } },
            ["issuetype"] = new JsonObject { ["name"] = "Story" },
            ["assignee"] = new JsonObject { ["displayName"] = "Bruno Lima" },
            ["labels"] = new JsonArray("mobile"),
            ["created"] = "2026-10-01T09:00:00.000-0300",
            ["updated"] = updated,
            ["resolutiondate"] = category == "done" ? updated : null,
            ["duedate"] = "2026-12-01",
            ["parent"] = new JsonObject { ["key"] = "APP-1" }
        },
        ["changelog"] = new JsonObject
        {
            ["histories"] = new JsonArray(new JsonObject
            {
                ["created"] = "2026-10-05T10:00:00.000-0300",
                ["items"] = new JsonArray(
                    new JsonObject { ["field"] = "status", ["fromString"] = "A fazer", ["toString"] = "Em andamento" },
                    new JsonObject { ["field"] = "assignee", ["fromString"] = null, ["toString"] = "Bruno Lima" })
            })
        }
    };
}

internal sealed class IntegrationHarness : IDisposable
{
    public TempProject Project { get; } = TempProject.Dotnet();
    public TempProject OtherProject { get; } = TempProject.Dotnet();
    public FakeClock Clock { get; } = new();
    public MemoryVault Vault { get; } = new();
    public MemoryAudit Audit { get; } = new();
    public FakeConnectorTransport Transport { get; } = new();
    public FakeGitHub GitHub { get; } = new();
    public FakeJira Jira { get; } = new();
    public FakeCliCredentialReader Cli { get; } = new();
    public List<TimeSpan> Delays { get; } = [];
    public List<(string RunId, int Seq, string Type, JsonObject Data)> Events { get; } = [];

    // Como uma saída do motor que fechou.
    public Exception? EmitFailure { get; set; }

    // Antes de o aviso ser guardado: deixa o teste olhar o estado naquele momento.
    public Action<string>? OnEvent { get; set; }
    public IntegrationHub Hub { get; }
    public ManagementService Management { get; }
    public WorkspaceAuthorizer Workspace { get; }
    public EngineSession Session { get; }
    public string ProjectId { get; }
    public string OtherProjectId { get; }
    public string DataDir => Project.DataDir;

    public IntegrationHarness()
    {
        Audit.Now = () => Clock.UtcNow;
        var workspace = Workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem());
        ProjectId = workspace.Authorize(Project.Root).Project!.ProjectId;
        OtherProjectId = workspace.Authorize(OtherProject.Root).Project!.ProjectId;
        Transport.Handler = request => request.Url.Host == "api.github.com" ? GitHub.Respond(request) : Jira.Respond(request);

        var client = new ConnectorClient(Transport, Clock, (wait, _) =>
        {
            Delays.Add(wait);
            return Task.CompletedTask;
        });
        var connectors = new ConnectorRegistry([new GitHubConnector(client), new JiraConnector(client, Clock)]);
        Hub = new IntegrationHub(new FileIntegrationStore(DataDir), new FileSyncedDataStore(DataDir), Vault, connectors, workspace, Clock, Audit,
            (runId, seq, type, data, _) =>
            {
                if (EmitFailure is not null) throw EmitFailure;
                OnEvent?.Invoke(type);
                lock (Events) Events.Add((runId, seq, type, data));
            }, Cli);
        Management = new ManagementService(workspace, Hub, Clock);
        Session = new EngineSession("test", integrations: Hub, management: Management);
    }

    public Task<IntegrationConnection> ConnectGitHubAsync(string name = "GitHub da equipe") =>
        Hub.Connections.CreateAsync(IntegrationProviders.GitHub, name, new Dictionary<string, string>(), FakeGitHub.Token, CancellationToken.None);

    public Task<IntegrationConnection> ConnectJiraAsync(string? accessMode = null) =>
        Hub.Connections.CreateAsync(IntegrationProviders.Jira, "Jira da equipe",
            new Dictionary<string, string> { ["site"] = FakeJira.Site + "/", ["email"] = FakeJira.Email }
                .Concat(accessMode is null ? [] : [new KeyValuePair<string, string>("accessMode", accessMode)])
                .ToDictionary(pair => pair.Key, pair => pair.Value),
            FakeJira.Token, CancellationToken.None);

    public async Task<ProjectIntegration> LinkGitHubAsync(params string[] kinds)
    {
        var connection = await ConnectGitHubAsync();
        return await Hub.Projects.LinkAsync(ProjectId, connection.Id, FakeGitHub.Repository,
            kinds.Length == 0 ? [DataKinds.Issues, DataKinds.PullRequests] : kinds, CancellationToken.None);
    }

    public Task<SyncExecution> SyncAsync(ProjectIntegration integration) =>
        Hub.Sync.RunToEndAsync(integration.ProjectId, integration.Id, CancellationToken.None);

    public JsonObject Request(string method, JsonObject parameters) =>
        Session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;

    // Para provar que a credencial não está em arquivo nenhum.
    public string EverythingOnDisk() =>
        string.Join("\n", Directory.EnumerateFiles(DataDir, "*", SearchOption.AllDirectories).Select(File.ReadAllText));

    public void Dispose()
    {
        Project.Dispose();
        OtherProject.Dispose();
    }
}
