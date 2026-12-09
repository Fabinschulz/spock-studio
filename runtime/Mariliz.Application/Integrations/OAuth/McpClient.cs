using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Integrations;

// O mínimo do MCP sobre HTTP para ler dados: initialize, o aviso de initialized e tools/call, com Bearer. Sem fluxo aberto com o
// servidor. Só chama as ferramentas da lista fixa de leitura: um nome vindo de fora nunca chega ao servidor, e nada daqui escreve.
public sealed class McpClient
{
    public const string ProtocolVersion = "2025-06-18";
    public const string SearchTool = "searchJiraIssuesUsingJql";
    public const string UserInfoTool = "atlassianUserInfo";
    public static readonly IReadOnlyList<string> ReadTools = [SearchTool, UserInfoTool];

    private static readonly TimeSpan DefaultRateLimitWait = TimeSpan.FromSeconds(60);

    private readonly IOAuthTransport _transport;
    private readonly OAuthProfile _profile;
    private readonly IClock _clock;

    public McpClient(IOAuthTransport transport, OAuthProfile profile, IClock clock)
    {
        if (!profile.Allows(profile.Resource)) throw new ArgumentException("O servidor MCP precisa estar na lista de hosts do perfil.", nameof(profile));
        _transport = transport;
        _profile = profile;
        _clock = clock;
    }

    /// <summary>Uma sessão por operação: abre, usa e solta. O servidor guarda o estado da sessão, e uma sessão vencida só custa abrir outra.</summary>
    public async Task<McpSession> OpenAsync(string accessToken, CancellationToken ct)
    {
        var session = new McpSession(this, accessToken);
        var reply = await session.SendAsync("initialize", new JsonObject
        {
            ["protocolVersion"] = ProtocolVersion,
            ["capabilities"] = new JsonObject(),
            ["clientInfo"] = new JsonObject { ["name"] = _profile.ClientName, ["version"] = "1" }
        }, expectReply: true, ct);
        if (reply?["result"] is not JsonObject) throw IntegrationErrors.InvalidResponse();

        await session.SendAsync("notifications/initialized", null, expectReply: false, ct);
        return session;
    }

    public sealed class McpSession
    {
        private readonly McpClient _owner;
        private readonly string _token;
        private string? _sessionId;
        private int _nextId;

        internal McpSession(McpClient owner, string token)
        {
            _owner = owner;
            _token = token;
        }

        /// <returns>O conteúdo de <c>data</c> da resposta da ferramenta, que é como o servidor embrulha o resultado.</returns>
        public async Task<JsonNode> CallToolAsync(string tool, JsonObject arguments, CancellationToken ct)
        {
            if (!ReadTools.Contains(tool, StringComparer.Ordinal)) throw new ArgumentException("Ferramenta fora da lista de leitura.", nameof(tool));

            var reply = await SendAsync("tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments }, expectReply: true, ct);
            if (reply?["result"] is not JsonObject result) throw IntegrationErrors.InvalidResponse();
            if (JsonRead.Flag(result["isError"])) throw IntegrationErrors.ToolRejected();

            var text = new StringBuilder();
            foreach (var part in ConnectorJson.Objects(result["content"]))
                if (ConnectorJson.Text(part["type"]) == "text") text.Append(ConnectorJson.Text(part["text"]));

            JsonNode? payload;
            try
            {
                payload = JsonNode.Parse(text.ToString());
            }
            catch (JsonException)
            {
                throw IntegrationErrors.InvalidResponse();
            }
            return payload is JsonObject body ? body["data"] ?? body : throw IntegrationErrors.InvalidResponse();
        }

        internal async Task<JsonNode?> SendAsync(string method, JsonObject? parameters, bool expectReply, CancellationToken ct)
        {
            var message = new JsonObject { ["jsonrpc"] = "2.0", ["method"] = method };
            if (parameters is not null) message["params"] = parameters;
            var id = expectReply ? ++_nextId : 0;
            if (expectReply) message["id"] = id;

            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Authorization"] = "Bearer " + _token,
                ["MCP-Protocol-Version"] = ProtocolVersion
            };
            if (_sessionId is not null) headers["Mcp-Session-Id"] = _sessionId;

            ConnectorResponse response;
            try
            {
                response = await _owner._transport.SendAsync(new OAuthRequest("POST", _owner._profile.Resource, message.ToJsonString(), headers), ct);
            }
            catch (ConnectorTransportException)
            {
                throw IntegrationErrors.Unavailable();
            }

            Fail(response);
            if (response.Headers.TryGetValue("mcp-session-id", out var sessionId) && IsSessionId(sessionId)) _sessionId = sessionId;
            return expectReply ? Reply(response.Body, id) : null;
        }

        private void Fail(ConnectorResponse response)
        {
            switch (response.Status)
            {
                case 401: throw IntegrationErrors.ReauthRequired();
                case 403: throw IntegrationErrors.Forbidden();
                case 429:
                    throw IntegrationErrors.RateLimited(_owner._clock.UtcNow + (RetryAfter(response) ?? DefaultRateLimitWait));
                case 404 or >= 500: throw IntegrationErrors.Unavailable();
                case < 200 or >= 300: throw IntegrationErrors.InvalidResponse();
            }
        }

        private static TimeSpan? RetryAfter(ConnectorResponse response) =>
            response.Headers.TryGetValue("retry-after", out var text)
            && long.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            && seconds is >= 0 and < 3600
                ? TimeSpan.FromSeconds(seconds)
                : null;

        // O servidor pode responder em JSON puro ou num fluxo de eventos de uma resposta só ("data: {...}"); vale a mensagem do pedido.
        private static JsonNode Reply(string body, int id)
        {
            foreach (var payload in Payloads(body))
            {
                JsonNode? node;
                try
                {
                    node = JsonNode.Parse(payload);
                }
                catch (JsonException)
                {
                    continue;
                }
                if (node is not JsonObject message || message["id"] is not { } messageId || !SameId(messageId, id)) continue;
                // Erro de protocolo (argumentos fora do esquema, método desconhecido): o texto é do servidor e não segue adiante.
                return message["error"] is not null ? throw IntegrationErrors.ToolRejected() : message;
            }
            throw IntegrationErrors.InvalidResponse();
        }

        private static IEnumerable<string> Payloads(string body)
        {
            var trimmed = body.TrimStart();
            if (trimmed.StartsWith('{') || trimmed.StartsWith('['))
            {
                yield return trimmed;
                yield break;
            }

            var data = new StringBuilder();
            foreach (var raw in body.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.StartsWith("data:", StringComparison.Ordinal))
                {
                    if (data.Length > 0) data.Append('\n');
                    data.Append(line[5..].TrimStart());
                }
                else if (line.Length == 0 && data.Length > 0)
                {
                    yield return data.ToString();
                    data.Clear();
                }
            }
            if (data.Length > 0) yield return data.ToString();
        }

        private static bool SameId(JsonNode node, int id) =>
            node is JsonValue value && (value.TryGetValue<int>(out var number) ? number == id
                : value.TryGetValue<string>(out var text) && text == id.ToString(CultureInfo.InvariantCulture));

        // O valor volta num cabeçalho de uma requisição seguinte: só caracteres imprimíveis e de tamanho razoável.
        private static bool IsSessionId(string value) => value.Length is > 0 and <= 256 && value.All(c => c is > ' ' and < (char)127);
    }
}
