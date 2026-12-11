using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Mcp;

// Um processo `spock mcp` serve uma sessão de IDE: o id de conexão é o que liga, na auditoria, tudo o que essa sessão fez. Nasce com o
// processo, não vem do modelo nem da pasta e não guarda nada do projeto. O cliente é o nome que a IDE deu de si, sem conferência.
public sealed class McpConnection
{
    public string Id { get; } = "cx-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();

    public string? Client { get; private set; }

    public void Remember(string? client)
    {
        if (client is not null) Client = client;
    }
}

// Carimba connectionId, origin e client nas linhas que o servidor MCP grava, sem sobrescrever o que a linha já diz (o Boot, por exemplo,
// já traz a própria origem). Sem a marca, uma linha é do aplicativo ou de um registro anterior a esta mudança.
public sealed class ConnectionAuditLog(IAuditLog inner, McpConnection connection) : IAuditLog
{
    public const string ConnectionIdKey = "connectionId";
    public const string McpOrigin = "mcp";

    public void Record(string action, JsonObject detail)
    {
        var stamped = (JsonObject)detail.DeepClone();
        Add(stamped, ConnectionIdKey, connection.Id);
        Add(stamped, "origin", McpOrigin);
        if (connection.Client is { } client) Add(stamped, "client", client);
        inner.Record(action, stamped);
    }

    private static void Add(JsonObject target, string key, string value)
    {
        if (!target.ContainsKey(key)) target[key] = value;
    }
}
