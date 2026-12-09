using System.Text.Json.Nodes;
using System.Web;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Tests.Support;

// O servidor de autorização da Atlassian, no que o motor usa: metadados, registro de cliente, PKCE, troca do código, token de
// renovação rotativo e revogação. Os formatos vêm de uma prova feita contra o servidor real.
internal sealed class FakeOAuthServer : IOAuthTransport
{
    public const string Issuer = "https://auth.atlassian.com/ISSUER123";
    public const string ClientId = "client-id-de-teste-0001";

    public List<OAuthRequest> Requests { get; } = [];

    public string AuthorizationServer { get; set; } = Issuer;
    public bool Rfc8414Only { get; set; }
    public bool OfferPkce { get; set; } = true;
    public bool RefuseRegistration { get; set; }
    public bool Unreachable { get; set; }
    public int TokenStatus { get; set; } = 200;
    public TimeSpan RefreshDelay { get; set; } = TimeSpan.Zero;
    public TimeSpan ExpiresIn { get; set; } = TimeSpan.FromHours(8);
    public Func<JsonObject, JsonObject>? ChangeMetadata { get; set; }

    public string? RegisteredRedirect { get; private set; }
    public JsonObject? RegistrationBody { get; private set; }
    public string CurrentRefresh { get; set; } = "refresh-0";
    public int RefreshCalls { get; private set; }
    public int ExchangeCalls { get; private set; }
    public int RevokeCalls { get; private set; }
    public int MetadataCalls { get; private set; }

    private string? _challenge;
    private string? _code;
    private int _tokens;

    private readonly Func<DateTimeOffset> _now;

    public FakeOAuthServer(Func<DateTimeOffset>? now = null) => _now = now ?? (() => DateTimeOffset.UtcNow);

    /// <summary>O que o servidor faria ao a pessoa aprovar: guarda o desafio PKCE e devolve o código.</summary>
    public string IssueCode(Uri authorizationUrl)
    {
        _challenge = HttpUtility.ParseQueryString(authorizationUrl.Query)["code_challenge"];
        return _code = "code-" + Guid.NewGuid().ToString("N")[..8];
    }

    public async Task<ConnectorResponse> SendAsync(OAuthRequest request, CancellationToken ct)
    {
        Requests.Add(request);
        if (Unreachable) throw new ConnectorTransportException("HttpRequestException");

        var url = request.Url.AbsoluteUri;
        var body = request.JsonBody is null ? null : JsonNode.Parse(request.JsonBody)!.AsObject();

        if (request.Method == "GET" && url == "https://mcp.atlassian.com/.well-known/oauth-protected-resource/v2/mcp")
            return Ok(new JsonObject
            {
                ["resource"] = "https://mcp.atlassian.com/v2/mcp",
                ["authorization_servers"] = new JsonArray(JsonValue.Create(AuthorizationServer))
            });

        if (request.Method == "GET" && url.EndsWith("oauth-authorization-server", StringComparison.Ordinal) && !Rfc8414Only
            && url == Issuer + "/.well-known/oauth-authorization-server")
            return Metadata();
        if (request.Method == "GET" && Rfc8414Only && url == "https://auth.atlassian.com/.well-known/oauth-authorization-server/ISSUER123")
            return Metadata();
        if (request.Method == "GET" && url.Contains(".well-known/oauth-authorization-server", StringComparison.Ordinal))
            return Json(404, new JsonObject());

        if (request.Method == "POST" && url == Issuer + "/dcr/register")
        {
            if (RefuseRegistration) return Json(400, new JsonObject { ["error"] = "invalid_redirect_uri" });
            RegistrationBody = body;
            RegisteredRedirect = body!["redirect_uris"]![0]!.GetValue<string>();
            return Json(201, new JsonObject
            {
                ["client_id"] = ClientId,
                ["client_secret"] = "SEGREDO-QUE-NAO-PODE-APARECER-0001",
                ["client_secret_expires_at"] = 0,
                ["token_endpoint_auth_method"] = "none"
            });
        }

        if (request.Method == "POST" && url == "https://auth.atlassian.com/oauth/token") return await Token(body!);

        if (request.Method == "POST" && url == "https://auth.atlassian.com/oauth/revoke")
        {
            RevokeCalls++;
            return Json(200, new JsonObject());
        }

        return Json(404, new JsonObject { ["error"] = "not_found" });
    }

    private async Task<ConnectorResponse> Token(JsonObject body)
    {
        if (TokenStatus != 200) return Json(TokenStatus, new JsonObject { ["error"] = TokenStatus == 400 ? "invalid_grant" : "server_error" });

        switch (body["grant_type"]?.GetValue<string>())
        {
            case "authorization_code":
                ExchangeCalls++;
                var verifier = body["code_verifier"]?.GetValue<string>() ?? "";
                if (body["code"]?.GetValue<string>() != _code || _challenge != Challenge(verifier)
                    || body["redirect_uri"]?.GetValue<string>() != RegisteredRedirect || body["client_id"]?.GetValue<string>() != ClientId
                    || body.ContainsKey("client_secret"))
                    return Json(400, new JsonObject { ["error"] = "invalid_grant" });
                _code = null;
                return Ok(Issue());

            case "refresh_token":
                RefreshCalls++;
                if (RefreshDelay > TimeSpan.Zero) await Task.Delay(RefreshDelay);
                if (body["refresh_token"]?.GetValue<string>() != CurrentRefresh || body["client_id"]?.GetValue<string>() != ClientId)
                    return Json(400, new JsonObject { ["error"] = "invalid_grant" });
                return Ok(Issue());

            default:
                return Json(400, new JsonObject { ["error"] = "unsupported_grant_type" });
        }
    }

    private JsonObject Issue()
    {
        _tokens++;
        CurrentRefresh = "refresh-" + _tokens;
        return new JsonObject
        {
            ["access_token"] = "access-" + _tokens,
            ["refresh_token"] = CurrentRefresh,
            ["expires_in"] = (long)ExpiresIn.TotalSeconds,
            ["scope"] = "offline_access read:jira:agent-interface read:me search:jira:agent-interface",
            ["token_type"] = "Bearer"
        };
    }

    private ConnectorResponse Metadata()
    {
        MetadataCalls++;
        var node = new JsonObject
        {
            ["issuer"] = Issuer,
            ["authorization_endpoint"] = "https://auth.atlassian.com/authorize",
            ["token_endpoint"] = "https://auth.atlassian.com/oauth/token",
            ["registration_endpoint"] = Issuer + "/dcr/register",
            ["revocation_endpoint"] = "https://auth.atlassian.com/oauth/revoke",
            ["code_challenge_methods_supported"] = new JsonArray(JsonValue.Create(OfferPkce ? "S256" : "plain")),
            ["token_endpoint_auth_methods_supported"] = new JsonArray(JsonValue.Create("none"))
        };
        return Ok(ChangeMetadata?.Invoke(node) ?? node);
    }

    private static string Challenge(string verifier) =>
        Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(verifier)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static ConnectorResponse Ok(JsonNode body) => Json(200, body);

    private static ConnectorResponse Json(int status, JsonNode body) =>
        new(status, FakeConnectorTransport.Headers(("content-type", "application/json")), body.ToJsonString());
}

internal sealed class FakeCallbackHost : IOAuthCallbackHost
{
    public FakeCallbackListener Listener { get; } = new();
    public int Opened { get; private set; }

    public IOAuthCallbackListener Open()
    {
        Opened++;
        return Listener;
    }
}

internal sealed class FakeCallbackListener : IOAuthCallbackListener
{
    public Uri RedirectUri { get; } = new("http://127.0.0.1:53682/callback");
    public Func<string, IReadOnlyDictionary<string, string>>? Reply { get; set; }
    public Exception? Failure { get; set; }
    public bool Disposed { get; private set; }

    public Task<IReadOnlyDictionary<string, string>> WaitAsync(string expectedState, TimeSpan timeout, CancellationToken ct) =>
        Failure is not null ? Task.FromException<IReadOnlyDictionary<string, string>>(Failure) : Task.FromResult(Reply!(expectedState));

    public void Dispose() => Disposed = true;
}
