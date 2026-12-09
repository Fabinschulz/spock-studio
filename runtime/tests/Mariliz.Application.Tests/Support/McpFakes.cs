using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Tests.Support;

// O servidor MCP da Atlassian no que o conector usa. Os formatos vêm da prova feita contra o servidor real: o resultado da
// ferramenta é um texto JSON embrulhado em {"data": ...}, o changelog vem no nível do item, e resolutiondate/duedate não existem.
internal sealed class FakeAtlassianMcp : IOAuthTransport
{
    public const string AccessToken = "access-token-de-teste";
    public const string Site = "https://acme.atlassian.net";
    public const string SiteHost = "acme.atlassian.net";
    public const string SessionId = "sessao-mcp-0001";

    public List<OAuthRequest> Requests { get; } = [];
    public List<JsonObject> SearchCalls { get; } = [];
    public List<JsonObject> Bodies { get; } = [];

    public List<JsonObject> Issues { get; } = [];

    /// <summary>Quais Bearer o servidor aceita: por padrão só o fixo; os testes que passam pelo servidor de autorização aceitam os que ele emite.</summary>
    public Func<string, bool> AcceptsToken { get; set; } = token => token == AccessToken;

    public bool EventStream { get; set; }
    public bool Unreachable { get; set; }
    public int? FailWith { get; set; }
    public string? RetryAfter { get; set; }
    public bool ToolFails { get; set; }
    public bool ProtocolError { get; set; }
    public int WrongReplyId { get; set; }
    public string SessionHeader { get; set; } = SessionId;
    public string ProjectName { get; set; } = "Aplicativo";
    public int PageSize { get; set; } = 2;

    public Task<ConnectorResponse> SendAsync(OAuthRequest request, CancellationToken ct)
    {
        Requests.Add(request);
        if (Unreachable) throw new ConnectorTransportException("HttpRequestException");
        if (FailWith is { } status) return Task.FromResult(Reply(status, ""));

        var headers = request.Headers ?? new Dictionary<string, string>();
        var bearer = headers.GetValueOrDefault("Authorization") ?? "";
        if (!bearer.StartsWith("Bearer ", StringComparison.Ordinal) || !AcceptsToken(bearer["Bearer ".Length..])) return Task.FromResult(Reply(401, ""));

        var body = JsonNode.Parse(request.JsonBody!)!.AsObject();
        Bodies.Add(body);
        var method = body["method"]!.GetValue<string>();
        var id = body["id"];
        if (method != "initialize" && headers.GetValueOrDefault("Mcp-Session-Id") != SessionId) return Task.FromResult(Reply(404, ""));

        return Task.FromResult(method switch
        {
            "initialize" => Rpc(id, new JsonObject { ["protocolVersion"] = "2025-06-18", ["capabilities"] = new JsonObject() }, session: true),
            "notifications/initialized" => Reply(202, ""),
            "tools/call" => Tool(id, body["params"]!.AsObject()),
            _ => Reply(400, "")
        });
    }

    private ConnectorResponse Tool(JsonNode? id, JsonObject call)
    {
        var tool = call["name"]!.GetValue<string>();
        var arguments = call["arguments"]!.AsObject();
        if (ProtocolError) return Wrap(id, new JsonObject { ["error"] = new JsonObject { ["code"] = -32602, ["message"] = "TEXTO-DO-SERVIDOR-QUE-NAO-PODE-SAIR" } });
        if (ToolFails) return Text(id, "MCP error -32602: TEXTO-DO-SERVIDOR-QUE-NAO-PODE-SAIR", isError: true);

        if (tool == "atlassianUserInfo")
            return Data(id, new JsonObject { ["accountId"] = "712020:conta-de-teste" });

        if (tool != "searchJiraIssuesUsingJql") return Text(id, "unknown tool", isError: true);

        SearchCalls.Add((JsonObject)arguments.DeepClone());
        var skip = int.TryParse(arguments["nextPageToken"]?.GetValue<string>()?.Replace("pagina-", ""), out var start) ? start : 0;
        var max = Math.Min(arguments["maxResults"]!.GetValue<int>(), PageSize);
        var page = Issues.Skip(skip).Take(max).Select(issue => issue.DeepClone()).ToArray();
        foreach (var issue in page) issue["fields"]!["project"] = new JsonObject { ["key"] = "APP", ["name"] = ProjectName };

        var last = skip + page.Length >= Issues.Count;
        var data = new JsonObject { ["issues"] = new JsonArray(page), ["isLast"] = last, ["appliedContentFormat"] = "markdown" };
        if (!last) data["nextPageToken"] = "pagina-" + (skip + page.Length);
        return Data(id, data);
    }

    private ConnectorResponse Data(JsonNode? id, JsonNode data) =>
        Text(id, new JsonObject { ["data"] = data }.ToJsonString(), isError: false);

    private ConnectorResponse Text(JsonNode? id, string text, bool isError) =>
        Rpc(id, new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
            ["isError"] = isError
        });

    private ConnectorResponse Rpc(JsonNode? id, JsonObject result, bool session = false) =>
        Wrap(id, new JsonObject { ["result"] = result }, session);

    private ConnectorResponse Wrap(JsonNode? id, JsonObject message, bool session = false)
    {
        message["jsonrpc"] = "2.0";
        message["id"] = WrongReplyId != 0 ? WrongReplyId : id!.DeepClone();
        var json = message.ToJsonString();
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (session) headers["Mcp-Session-Id"] = SessionHeader;
        if (EventStream)
        {
            headers["content-type"] = "text/event-stream";
            return new ConnectorResponse(200, headers, $"event: message\r\ndata: {json}\r\n\r\n");
        }
        headers["content-type"] = "application/json";
        return new ConnectorResponse(200, headers, json);
    }

    private ConnectorResponse Reply(int status, string body)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (RetryAfter is not null) headers["retry-after"] = RetryAfter;
        return new ConnectorResponse(status, headers, body);
    }

    // ---- itens, no formato que o servidor devolve ----

    public static JsonObject Issue(
        string key, string statusName, string category, string updated, string? statusCategoryChanged = null,
        IEnumerable<(string At, string From, string To)>? history = null)
    {
        var fields = new JsonObject
        {
            ["summary"] = "Título de " + key,
            ["issuetype"] = new JsonObject { ["id"] = "10001", ["name"] = "Task", ["hierarchyLevel"] = 0 },
            ["created"] = "2026-11-01T09:00:00.000-0300",
            ["updated"] = updated,
            ["description"] = "Texto em **Markdown**\n\n- um\n- dois",
            ["priority"] = new JsonObject { ["name"] = "High", ["id"] = "2" },
            ["labels"] = new JsonArray("backend"),
            ["fixVersions"] = new JsonArray(),
            ["issuelinks"] = new JsonArray(),
            ["assignee"] = new JsonObject { ["accountId"] = "a-1", ["displayName"] = "Ana Souza" },
            ["status"] = new JsonObject
            {
                ["name"] = statusName, ["id"] = "3", ["statusCategory"] = new JsonObject { ["key"] = category, ["name"] = statusName }
            }
        };
        if (statusCategoryChanged is not null) fields["statuscategorychangedate"] = statusCategoryChanged;

        var histories = new JsonArray(
            (history ?? []).Select(h => (JsonNode?)new JsonObject
            {
                ["author"] = new JsonObject { ["accountId"] = "a-1", ["displayName"] = "Ana Souza" },
                ["created"] = h.At,
                ["items"] = new JsonArray(new JsonObject { ["field"] = "status", ["fromString"] = h.From, ["toString"] = h.To })
            }).ToArray());

        return new JsonObject
        {
            ["id"] = "1" + key[^1],
            ["key"] = key,
            ["changelog"] = new JsonObject { ["total"] = histories.Count, ["histories"] = histories },
            ["fields"] = fields
        };
    }
}
