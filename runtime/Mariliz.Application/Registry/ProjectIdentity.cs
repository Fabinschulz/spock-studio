using System.Text.Json;
using System.Text.RegularExpressions;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Registry;

/// <param name="Names">Nomes próprios do projeto: o nome, a pasta, os pacotes, os namespaces, o remoto e as fontes vinculadas.</param>
/// <param name="ItemKeyPrefixes">Prefixos das chaves de item das fontes vinculadas (a parte "APP" de "APP-123").</param>
public sealed record ProjectIdentity(IReadOnlyList<string> Names, IReadOnlyList<string> ItemKeyPrefixes);

/// <summary>
/// O que identifica um projeto, lido dos arquivos dele e das fontes vinculadas, sem modelo. Serve à conferência da promoção
/// (plano do Project Brain, seção 4.9): um texto geral não pode carregar o nome do projeto de origem.
/// </summary>
public sealed partial class ProjectIdentityReader(WorkspaceAuthorizer workspace, IProjectFilesFactory files, ExternalKnowledge? external = null)
{
    private const int MinName = 3;

    // Nomes que aparecem em qualquer projeto: barrá-los recusaria texto geral sem proteger nada.
    private static readonly HashSet<string> Generic = new(StringComparer.OrdinalIgnoreCase)
    {
        "src", "app", "api", "web", "core", "main", "test", "tests", "lib", "libs", "service", "services", "backend", "frontend", "client",
        "server", "common", "shared", "utils", "util", "docs", "demo", "sample", "project", "package", "default", "master", "origin"
    };

    // O remoto de um host público não identifica ninguém; só o dono e o repositório.
    private static readonly HashSet<string> PublicHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "github.com", "gitlab.com", "bitbucket.org", "dev.azure.com", "ssh.dev.azure.com"
    };

    public ProjectIdentity Read(string projectId)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var prefixes = new HashSet<string>(StringComparer.Ordinal);
        if (!workspace.TryGetRoot(projectId, out var root)) return new ProjectIdentity([], []);

        Add(names, workspace.DisplayNameOf(projectId));
        Add(names, Path.GetFileName(root));
        var project = files.Open(root);

        foreach (var path in project.EnumerateFiles("", 3).Where(path => path.Count(c => c == '/') <= 2))
        {
            var name = path[(path.LastIndexOf('/') + 1)..];
            if (name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".sln", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase))
            {
                var stem = name[..name.LastIndexOf('.')];
                Add(names, stem);
                // "Acme.Orders.Application": o primeiro segmento é o nome da empresa ou do produto.
                Add(names, stem.Split('.')[0]);
                if (name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
                    foreach (var match in CsprojName().Matches(project.ReadText(path) ?? "").Select(match => match.Groups["value"].Value))
                    {
                        Add(names, match);
                        Add(names, match.Split('.')[0]);
                    }
            }
            else if (name.Equals("package.json", StringComparison.OrdinalIgnoreCase) && path.Count(c => c == '/') <= 1)
                AddPackage(names, project.ReadText(path));
        }

        var rootFiles = project.EnumerateFiles("", 1).Where(path => !path.Contains('/')).ToList();
        Add(names, ProjectNameReader.Read(rootFiles, project.ReadText));
        AddRemote(names, project.ReadText(".git/config"));

        foreach (var source in external?.Sources(projectId) ?? [])
            foreach (var part in source.ResourceName.Split(['/', ' ', '·', ','], StringSplitOptions.RemoveEmptyEntries))
                Add(names, part);
        foreach (var document in external?.Documents(projectId) ?? [])
        {
            var key = KeyPrefix().Match(Path.GetFileNameWithoutExtension(document.Path));
            if (key.Success) prefixes.Add(key.Groups["prefix"].Value);
        }

        return new ProjectIdentity([.. names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase)], [.. prefixes.Order(StringComparer.Ordinal)]);
    }

    private static void Add(HashSet<string> names, string? raw)
    {
        var name = raw?.Trim().Trim('@', '/', '.');
        if (string.IsNullOrEmpty(name) || name.Length < MinName || Generic.Contains(name) || name.All(char.IsDigit)) return;
        names.Add(name);
    }

    private static void AddPackage(HashSet<string> names, string? json)
    {
        if (json is null) return;
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("name", out var name)
                || name.ValueKind != JsonValueKind.String) return;
            // "@acme/orders-web": o escopo e o nome valem.
            foreach (var part in (name.GetString() ?? "").Split('/')) Add(names, part);
        }
        catch (JsonException)
        {
            // package.json quebrado não dá nome: os outros sinais ainda valem.
        }
    }

    // O endereço pode trazer usuário e senha: só o host, o dono e o repositório são guardados.
    private static void AddRemote(HashSet<string> names, string? config)
    {
        if (config is null) return;
        foreach (Match line in RemoteUrl().Matches(config))
        {
            var url = line.Groups["url"].Value.Trim();
            var scp = ScpRemote().Match(url);
            string host, path;
            if (scp.Success)
            {
                host = scp.Groups["host"].Value;
                path = scp.Groups["path"].Value;
            }
            else if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                host = uri.Host;
                path = uri.AbsolutePath;
            }
            else continue;

            if (!PublicHosts.Contains(host)) Add(names, host);
            foreach (var part in path.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries))
                Add(names, part.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? part[..^4] : part);
        }
    }

    [GeneratedRegex(@"<(?:RootNamespace|AssemblyName|PackageId)>\s*(?<value>[^<$]+?)\s*</", RegexOptions.IgnoreCase)]
    private static partial Regex CsprojName();

    [GeneratedRegex(@"^\s*url\s*=\s*(?<url>.+)$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex RemoteUrl();

    [GeneratedRegex(@"^(?:[^@/\s]+@)?(?<host>[^:/\s]+):(?<path>(?!//)[^\s]+)$")]
    private static partial Regex ScpRemote();

    [GeneratedRegex(@"^(?<prefix>[A-Z][A-Z0-9]{1,9})-\d+")]
    private static partial Regex KeyPrefix();
}
