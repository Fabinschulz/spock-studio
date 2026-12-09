namespace Mariliz.Application.Integrations;

/// <param name="ClientName">O nome que o servidor mostra na tela de consentimento.</param>
/// <param name="Resource">O recurso protegido (para o Jira, o servidor MCP).</param>
/// <param name="Hosts">Lista fechada: só estes hosts recebem chamadas, e todo endereço vindo dos metadados é conferido contra ela.</param>
public sealed record OAuthProfile(string ClientName, Uri Resource, IReadOnlyList<string> Scopes, IReadOnlyList<string> Hosts)
{
    public bool Allows(Uri url) =>
        url.IsAbsoluteUri
        && url.Scheme == Uri.UriSchemeHttps
        && url.IsDefaultPort
        && url.UserInfo.Length == 0
        && Hosts.Contains(url.Host, StringComparer.OrdinalIgnoreCase);
}

// Escopos só de leitura mais offline_access (o token de renovação) e read:me (o nome da conta). Escrita fica fora até a decisão
// BP-14; o cloudId vem do endereço do site, e não de read:account.
public static class AtlassianOAuth
{
    public static readonly OAuthProfile Profile = new(
        "Spock Studio",
        new Uri("https://mcp.atlassian.com/v2/mcp"),
        ["read:jira:agent-interface", "search:jira:agent-interface", "read:me", "offline_access"],
        ["mcp.atlassian.com", "auth.atlassian.com"]);
}
