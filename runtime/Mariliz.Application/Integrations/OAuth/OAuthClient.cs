using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Integrations;

// OAuth 2.1 como cliente público: PKCE no lugar de segredo. O registro devolve um client_secret mesmo pedindo autenticação "none"
// (conferido no servidor da Atlassian); ele é ignorado e nunca chega a um campo, a um log ou ao cofre.
// Toda chamada vai a um host da lista do perfil, por HTTPS, e as mensagens de erro nunca repetem texto vindo do servidor.
public sealed partial class OAuthClient(IOAuthTransport transport, IClock clock)
{
    public static readonly TimeSpan MetadataLifetime = TimeSpan.FromHours(6);

    private readonly ConcurrentDictionary<string, (OAuthServer Server, DateTimeOffset At)> _servers = new(StringComparer.Ordinal);

    public async Task<OAuthServer> DiscoverAsync(OAuthProfile profile, CancellationToken ct)
    {
        var key = profile.Resource.AbsoluteUri;
        if (_servers.TryGetValue(key, out var known) && clock.UtcNow - known.At < MetadataLifetime) return known.Server;

        var origin = profile.Resource.GetLeftPart(UriPartial.Authority);
        var resource = await GetJsonAsync(
            profile, new Uri(origin + "/.well-known/oauth-protected-resource" + profile.Resource.AbsolutePath), required: true, ct)
            ?? throw IntegrationErrors.InvalidResponse();
        if (resource["authorization_servers"] is not JsonArray { Count: > 0 } issuers
            || ConnectorJson.Text(issuers[0]) is not { } issuerText
            || !Uri.TryCreate(issuerText, UriKind.Absolute, out var issuer)
            || !profile.Allows(issuer))
            throw IntegrationErrors.InvalidResponse();

        var metadata = await ReadServerMetadataAsync(profile, issuer, ct);
        var methods = metadata["code_challenge_methods_supported"] as JsonArray;
        if (methods is null || !methods.Any(method => ConnectorJson.Text(method) == "S256")) throw IntegrationErrors.InvalidResponse();

        var server = new OAuthServer(
            Endpoint(profile, metadata, "authorization_endpoint"),
            Endpoint(profile, metadata, "token_endpoint"),
            Endpoint(profile, metadata, "registration_endpoint"),
            ConnectorJson.Text(metadata["revocation_endpoint"]) is null ? null : Endpoint(profile, metadata, "revocation_endpoint"));
        _servers[key] = (server, clock.UtcNow);
        return server;
    }

    // O servidor da Atlassian publica o documento acrescentando o caminho ao endereço do emissor; a forma do RFC 8414 (o caminho
    // depois do host) fica como segunda tentativa.
    private async Task<JsonNode> ReadServerMetadataAsync(OAuthProfile profile, Uri issuer, CancellationToken ct)
    {
        var appended = new Uri(issuer.AbsoluteUri.TrimEnd('/') + "/.well-known/oauth-authorization-server");
        var node = await GetJsonAsync(profile, appended, required: false, ct);
        if (node is null && issuer.AbsolutePath.Length > 1)
        {
            var inserted = new Uri(issuer.GetLeftPart(UriPartial.Authority) + "/.well-known/oauth-authorization-server" + issuer.AbsolutePath.TrimEnd('/'));
            node = await GetJsonAsync(profile, inserted, required: false, ct);
        }
        return node ?? throw IntegrationErrors.InvalidResponse();
    }

    private static Uri Endpoint(OAuthProfile profile, JsonNode metadata, string field) =>
        Uri.TryCreate(ConnectorJson.Text(metadata[field]), UriKind.Absolute, out var url) && profile.Allows(url)
            ? url
            : throw IntegrationErrors.InvalidResponse();

    /// <returns>O identificador do cliente. O servidor pode devolver também um segredo; ele é descartado.</returns>
    public async Task<string> RegisterAsync(OAuthProfile profile, OAuthServer server, Uri redirectUri, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["client_name"] = profile.ClientName,
            ["redirect_uris"] = new JsonArray(JsonValue.Create(redirectUri.AbsoluteUri)),
            ["grant_types"] = new JsonArray(JsonValue.Create("authorization_code"), JsonValue.Create("refresh_token")),
            ["response_types"] = new JsonArray(JsonValue.Create("code")),
            ["token_endpoint_auth_method"] = "none"
        };
        var response = await SendAsync(profile, new OAuthRequest("POST", server.RegistrationEndpoint, body.ToJsonString()), ct);
        if (response.Status is not (200 or 201)) throw IntegrationErrors.OAuthRejected();

        var clientId = ConnectorJson.Text(Parse(response)?["client_id"]);
        return clientId is not null && ClientIdPattern().IsMatch(clientId) ? clientId : throw IntegrationErrors.InvalidResponse();
    }

    public OAuthAuthorization BuildAuthorization(OAuthProfile profile, OAuthServer server, string clientId, Uri redirectUri)
    {
        var (verifier, challenge) = Pkce.NewPair();
        var state = Pkce.NewState();
        (string Name, string Value)[] query =
        [
            ("response_type", "code"), ("client_id", clientId), ("redirect_uri", redirectUri.AbsoluteUri),
            ("scope", string.Join(' ', profile.Scopes)), ("state", state), ("code_challenge", challenge),
            ("code_challenge_method", "S256"), ("resource", profile.Resource.AbsoluteUri), ("prompt", "consent")
        ];
        var url = new UriBuilder(server.AuthorizationEndpoint)
        {
            Query = string.Join('&', query.Select(pair => Uri.EscapeDataString(pair.Name) + "=" + Uri.EscapeDataString(pair.Value)))
        }.Uri;
        return new OAuthAuthorization(url, state, verifier);
    }

    public async Task<OAuthSession> ExchangeAsync(
        OAuthProfile profile, OAuthServer server, string clientId, string code, string codeVerifier, Uri redirectUri, CancellationToken ct)
    {
        var (status, node) = await TokenAsync(profile, server, new JsonObject
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = clientId,
            ["code"] = code,
            ["redirect_uri"] = redirectUri.AbsoluteUri,
            ["code_verifier"] = codeVerifier
        }, ct);
        if (status != 200) throw IntegrationErrors.AuthFailed("O provedor não aceitou o código de autorização. Tente entrar de novo.");
        return ToSession(profile, clientId, node, previousRefreshToken: "");
    }

    /// <summary>
    /// O servidor rotaciona o token de renovação: o anterior deixa de valer, e quem chama precisa gravar o novo antes de continuar.
    /// Recusa do token de renovação (revogado, vencido por inatividade ou já trocado) vira <see cref="IntegrationErrors.ReauthRequired"/>.
    /// </summary>
    public async Task<OAuthSession> RefreshAsync(OAuthProfile profile, OAuthServer server, OAuthSession session, CancellationToken ct)
    {
        var (status, node) = await TokenAsync(profile, server, new JsonObject
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = session.ClientId,
            ["refresh_token"] = session.RefreshToken
        }, ct);

        return status switch
        {
            200 => ToSession(profile, session.ClientId, node, session.RefreshToken),
            400 or 401 => throw IntegrationErrors.ReauthRequired(),
            _ => throw IntegrationErrors.Unavailable()
        };
    }

    /// <returns>Verdadeiro se o servidor confirmou. Falhar aqui nunca impede desconectar: o token só deixa de existir no computador.</returns>
    public async Task<bool> RevokeAsync(OAuthProfile profile, OAuthServer server, OAuthSession session, CancellationToken ct)
    {
        if (server.RevocationEndpoint is null || !session.CanRefresh) return false;
        var body = new JsonObject { ["token"] = session.RefreshToken, ["client_id"] = session.ClientId, ["token_type_hint"] = "refresh_token" };
        try
        {
            return (await SendAsync(profile, new OAuthRequest("POST", server.RevocationEndpoint, body.ToJsonString()), ct)).Status == 200;
        }
        catch (EngineException)
        {
            return false;
        }
    }

    private async Task<(int Status, JsonNode? Node)> TokenAsync(OAuthProfile profile, OAuthServer server, JsonObject body, CancellationToken ct)
    {
        var response = await SendAsync(profile, new OAuthRequest("POST", server.TokenEndpoint, body.ToJsonString()), ct);
        return (response.Status, Parse(response));
    }

    private OAuthSession ToSession(OAuthProfile profile, string clientId, JsonNode? node, string previousRefreshToken)
    {
        var access = ConnectorJson.Text(node?["access_token"]) ?? throw IntegrationErrors.InvalidResponse();
        // Sem token novo de renovação (servidor que não rotaciona), vale o que já se tinha.
        var refresh = ConnectorJson.Text(node?["refresh_token"]) ?? previousRefreshToken;
        var scopes = ConnectorJson.Text(node?["scope"])?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [.. profile.Scopes];
        return new OAuthSession(clientId, access, refresh, clock.UtcNow + Lifetime(node?["expires_in"]), scopes);
    }

    // Um servidor que não diz a validade ganha uma hora; um valor absurdo não prende o token por semanas nem o vence antes de usar.
    private static TimeSpan Lifetime(JsonNode? expiresIn)
    {
        long seconds = 0;
        if (expiresIn is JsonValue value && !value.TryGetValue(out seconds) && value.TryGetValue<string>(out var text))
            long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out seconds);
        if (seconds <= 0) seconds = 3600;
        return TimeSpan.FromSeconds(Math.Clamp(seconds, 60L, 2L * 24 * 3600));
    }

    private async Task<JsonNode?> GetJsonAsync(OAuthProfile profile, Uri url, bool required, CancellationToken ct)
    {
        var response = await SendAsync(profile, new OAuthRequest("GET", url), ct);
        if (response.Status == 404 && !required) return null;
        if (response.Status != 200) throw IntegrationErrors.InvalidResponse();
        return Parse(response) ?? throw IntegrationErrors.InvalidResponse();
    }

    private async Task<ConnectorResponse> SendAsync(OAuthProfile profile, OAuthRequest request, CancellationToken ct)
    {
        if (!profile.Allows(request.Url)) throw IntegrationErrors.InvalidResponse();
        ConnectorResponse response;
        try
        {
            response = await transport.SendAsync(request, ct);
        }
        catch (ConnectorTransportException)
        {
            throw IntegrationErrors.Unavailable();
        }
        return response.Status >= 500 ? throw IntegrationErrors.Unavailable() : response;
    }

    private static JsonNode? Parse(ConnectorResponse response)
    {
        try
        {
            return JsonNode.Parse(response.Body);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9._~-]{8,128}$")]
    private static partial Regex ClientIdPattern();
}
