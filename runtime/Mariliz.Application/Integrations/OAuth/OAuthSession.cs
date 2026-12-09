using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mariliz.Application.Integrations;

// O que o cofre guarda de uma conexão por login. Os tokens nunca saem do motor: nem log, nem evento, nem auditoria, nem mensagem de erro.
public sealed record OAuthSession(string ClientId, string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt, IReadOnlyList<string> Scopes)
{
    private const int FormatVersion = 1;

    /// <summary>Sem o token de renovação, quando o acesso vence só resta entrar de novo.</summary>
    public bool CanRefresh => RefreshToken.Length > 0;

    public string Serialize() =>
        new JsonObject
        {
            ["v"] = FormatVersion,
            ["clientId"] = ClientId,
            ["accessToken"] = AccessToken,
            ["refreshToken"] = RefreshToken,
            ["expiresAt"] = ExpiresAt.ToString("O", CultureInfo.InvariantCulture),
            ["scopes"] = new JsonArray(Scopes.Select(scope => (JsonNode?)JsonValue.Create(scope)).ToArray())
        }.ToJsonString();

    // Texto que não é desta versão, ou que está incompleto, vale como ausente: a conexão pede para entrar de novo.
    public static bool TryParse(string text, [NotNullWhen(true)] out OAuthSession? session)
    {
        session = null;
        try
        {
            if (JsonNode.Parse(text) is not JsonObject node || node["v"]?.GetValue<int>() != FormatVersion) return false;
            var clientId = ConnectorJson.Text(node["clientId"]);
            var access = ConnectorJson.Text(node["accessToken"]);
            if (clientId is null || access is null || ConnectorJson.Date(node["expiresAt"]) is not { } expiresAt) return false;

            var scopes = node["scopes"] is JsonArray array ? array.Select(ConnectorJson.Text).OfType<string>().ToList() : [];
            session = new OAuthSession(clientId, access, node["refreshToken"]?.GetValue<string>() ?? "", expiresAt, scopes);
            return true;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return false;
        }
    }

    // O ToString de um record imprime todos os campos; aqui sairiam os tokens.
    public override string ToString() => $"OAuthSession {{ ClientId = {ClientId}, ExpiresAt = {ExpiresAt:O}, tokens omitidos }}";
}
