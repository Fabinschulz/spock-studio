using System.Globalization;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Repositories;

public static class CatalogStates
{
    public const string Ok = "ok";
    /// <summary>Nenhuma conexão do GitHub nem login do <c>gh</c>: a pessoa informa o endereço.</summary>
    public const string NotConnected = "not_connected";
    /// <summary>A credencial existe, mas o GitHub a recusou (revogada, vencida).</summary>
    public const string Unauthorized = "unauthorized";
}

public sealed record GitHubRepository(string FullName, bool Private, string? DefaultBranch, string? Description, DateTimeOffset? PushedAt, string Url);

/// <param name="Source"><c>connection</c> (conexão do Spock), <c>cli</c> (login do gh) ou <c>none</c>.</param>
/// <param name="Truncated">Há mais repositórios do que o Spock listou: use a busca por nome ou o endereço.</param>
public sealed record GitHubCatalogResult(string State, string Source, IReadOnlyList<GitHubRepository> Repositories, bool Truncated, string? Reason);

/// <summary>Quem entrega ao catálogo a credencial do GitHub que a pessoa já autorizou. Nulo se não há nenhuma.</summary>
public interface IGitHubAccessSource
{
    Task<(ConnectorAccess Access, string Source)?> AcquireAsync(CancellationToken ct);

    /// <summary>Todas as credenciais disponíveis, na ordem de preferência, sem repetir o mesmo token. Para quem pode precisar de outra se a primeira for negada.</summary>
    Task<IReadOnlyList<(ConnectorAccess Access, string Source)>> AcquireAllAsync(CancellationToken ct);
}

/// <summary>
/// A credencial vem, na ordem, de uma conexão do GitHub já feita no Spock (token no cofre) ou do login do <c>gh</c>. Em nenhum caso
/// a pessoa digita um token aqui, e nada é gravado.
/// </summary>
public sealed class GitHubAccessSource(ConnectionService connections, ICliCredentialReader? cli) : IGitHubAccessSource
{
    public async Task<(ConnectorAccess Access, string Source)?> AcquireAsync(CancellationToken ct)
    {
        foreach (var connection in connections.List().Where(item => item.Provider == IntegrationProviders.GitHub && item.Status == Integrations.ConnectionStatus.Connected))
        {
            try
            {
                return (await connections.AccessForAsync(connection, ct), "connection");
            }
            catch (EngineException)
            {
                // Esta conexão não entrega credencial agora (cofre bloqueado, gh sem login): tenta a próxima fonte.
            }
        }

        if (cli?.Supports(IntegrationProviders.GitHub) != true) return null;
        try
        {
            return (new ConnectorAccess(new Dictionary<string, string>(), await cli.ReadAsync(IntegrationProviders.GitHub, ct)), "cli");
        }
        catch (EngineException)
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<(ConnectorAccess Access, string Source)>> AcquireAllAsync(CancellationToken ct)
    {
        var granted = new List<(ConnectorAccess Access, string Source)>();
        foreach (var connection in connections.List().Where(item => item.Provider == IntegrationProviders.GitHub && item.Status == Integrations.ConnectionStatus.Connected))
        {
            try
            {
                granted.Add((await connections.AccessForAsync(connection, ct), "connection"));
            }
            catch (EngineException)
            {
                // Esta conexão não entrega credencial agora (cofre bloqueado, gh sem login): as outras fontes seguem valendo.
            }
        }

        if (cli?.Supports(IntegrationProviders.GitHub) == true)
        {
            try
            {
                granted.Add((new ConnectorAccess(new Dictionary<string, string>(), await cli.ReadAsync(IntegrationProviders.GitHub, ct)), "cli"));
            }
            catch (EngineException)
            {
            }
        }

        // Uma conexão feita a partir do gh entrega o mesmo token do próprio gh: repetir a mesma credencial não ajuda.
        return [.. granted.DistinctBy(item => item.Access.Secret)];
    }
}

/// <summary>
/// Os repositórios que a conta conectada consegue ler, para a pessoa escolher em vez de digitar. O GitHub só devolve o que o token
/// alcança, então o catálogo nunca mostra mais do que a permissão dá. Só leitura; no máximo três páginas de cem.
/// </summary>
public sealed class GitHubRepositoryCatalog(IGitHubAccessSource access, ConnectorClient client)
{
    public const int PageSize = 100;
    public const int MaxPages = 3;
    public const int MaxResults = 50;
    private const string Api = "https://api.github.com";

    public async Task<GitHubCatalogResult> ListAsync(string? query, CancellationToken ct)
    {
        if (await access.AcquireAsync(ct) is not { } acquired)
            return new GitHubCatalogResult(CatalogStates.NotConnected, "none", [], false,
                "O GitHub não está conectado. Conecte em Serviços (ou entre no GitHub CLI) para escolher da sua conta, ou informe o endereço do repositório.");

        var all = new List<GitHubRepository>();
        var truncated = false;
        try
        {
            for (var page = 1; page <= MaxPages; page++)
            {
                var url = $"{Api}/user/repos?per_page={PageSize}&sort=pushed&affiliation=owner,collaborator,organization_member&page={page.ToString(CultureInfo.InvariantCulture)}";
                var response = await client.GetAsync(Request(url, acquired.Access), ct);
                if (ConnectorJson.Parse(response) is not JsonArray entries) throw IntegrationErrors.InvalidResponse();
                all.AddRange(entries.OfType<JsonObject>().Select(ToRepository).OfType<GitHubRepository>());
                var hasNext = response.Headers.TryGetValue("link", out var link) && link.Contains("rel=\"next\"", StringComparison.Ordinal);
                if (!hasNext) break;
                if (page == MaxPages) truncated = true;
            }
        }
        catch (EngineException error) when (error.Code == IntegrationErrors.AuthFailedCode)
        {
            return new GitHubCatalogResult(CatalogStates.Unauthorized, acquired.Source, [], false, "O GitHub recusou a credencial. Reconecte a conta e tente de novo.");
        }

        var ranked = Rank(all, query);
        return new GitHubCatalogResult(CatalogStates.Ok, acquired.Source, ranked.Take(MaxResults).ToList(), truncated || ranked.Count > MaxResults, null);
    }

    /// <summary>Sem texto: os mais recentes. Com texto: só quem combina (nome, dono ou descrição), os que combinam com mais palavras primeiro.</summary>
    internal static List<GitHubRepository> Rank(IReadOnlyList<GitHubRepository> repositories, string? query)
    {
        var tokens = (query ?? "").Split([' ', '/', '-', '_', ',', '.', ':'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(token => token.Length >= 3).Select(token => token.ToLowerInvariant()).Distinct().ToList();
        if (tokens.Count == 0) return [.. repositories.OrderByDescending(repo => repo.PushedAt)];

        return repositories
            .Select(repo => (Repo: repo, Score: tokens.Count(token => repo.FullName.Contains(token, StringComparison.OrdinalIgnoreCase)) * 2
                + tokens.Count(token => repo.Description?.Contains(token, StringComparison.OrdinalIgnoreCase) == true)))
            .Where(pair => pair.Score > 0)
            .OrderByDescending(pair => pair.Score).ThenByDescending(pair => pair.Repo.PushedAt)
            .Select(pair => pair.Repo)
            .ToList();
    }

    private static GitHubRepository? ToRepository(JsonObject entry)
    {
        var name = ConnectorJson.Text(entry["full_name"]);
        var web = ConnectorJson.Text(entry["html_url"]);
        // Repositório desativado não aceita clone; e o formato precisa ser o que o resto do Spock aceita.
        if (name is null || web is null || ConnectorJson.Flag(entry["disabled"])) return null;
        if (!RepositoryRemoteParser.TryParse(name, out _, out _)) return null;
        return new GitHubRepository(name, ConnectorJson.Flag(entry["private"]), ConnectorJson.Text(entry["default_branch"]),
            ConnectorJson.Text(entry["description"]), ConnectorJson.Date(entry["pushed_at"]), web);
    }

    private static ConnectorRequest Request(string url, ConnectorAccess connection) => new(new Uri(url), new Dictionary<string, string>
    {
        ["Authorization"] = "Bearer " + connection.Secret,
        ["Accept"] = "application/vnd.github+json",
        ["X-GitHub-Api-Version"] = GitHubConnector.ApiVersion,
        ["User-Agent"] = "Mariliz-Studio"
    });
}
