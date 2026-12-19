using System.Text.Json.Nodes;
using Mariliz.Application.Ports;

namespace Mariliz.Application.GitIgnore;

/// <param name="Id">O id do grupo do catálogo (<see cref="GitIgnoreCatalog"/>).</param>
/// <param name="Label">Como a tela chama a stack.</param>
/// <param name="Directories">Onde o Spock a viu, a partir da raiz ("." é a raiz): mostra se é backend e frontend juntos ou em subpastas.</param>
public sealed record GitIgnoreStack(string Id, string Label, IReadOnlyList<string> Directories);

/// <summary>Descobre as stacks de um projeto só pelos arquivos que as definem (solução, package.json, go.mod...). Só lê.</summary>
public static class GitIgnoreStacks
{
    // Duas pastas abaixo da raiz cobrem backend/src/Api e packages/web; mais fundo é código, não projeto.
    private const int MaxDepth = 4;

    private static readonly (string Id, Func<string, bool> Matches)[] Markers =
    [
        (GitIgnoreCatalog.DotNet, name => name.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase)
                                        || name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".fsproj", StringComparison.OrdinalIgnoreCase)
                                        || name.EndsWith(".vbproj", StringComparison.OrdinalIgnoreCase)),
        (GitIgnoreCatalog.Node, name => name == "package.json"),
        (GitIgnoreCatalog.Python, name => name is "pyproject.toml" or "setup.py" or "Pipfile" or "setup.cfg" || (name.StartsWith("requirements", StringComparison.Ordinal) && name.EndsWith(".txt", StringComparison.Ordinal))),
        (GitIgnoreCatalog.Java, name => name is "pom.xml" or "build.gradle" or "build.gradle.kts" or "settings.gradle" or "settings.gradle.kts"),
        (GitIgnoreCatalog.Go, name => name == "go.mod"),
        (GitIgnoreCatalog.Rust, name => name == "Cargo.toml"),
        (GitIgnoreCatalog.Flutter, name => name == "pubspec.yaml"),
        (GitIgnoreCatalog.Php, name => name == "composer.json"),
        (GitIgnoreCatalog.Ruby, name => name == "Gemfile")
    ];

    private static readonly Dictionary<string, string> Labels = new(StringComparer.Ordinal)
    {
        [GitIgnoreCatalog.DotNet] = ".NET",
        [GitIgnoreCatalog.Node] = "Node e TypeScript",
        [GitIgnoreCatalog.Python] = "Python",
        [GitIgnoreCatalog.Java] = "Java e Kotlin",
        [GitIgnoreCatalog.Go] = "Go",
        [GitIgnoreCatalog.Rust] = "Rust",
        [GitIgnoreCatalog.Flutter] = "Flutter",
        [GitIgnoreCatalog.Php] = "PHP",
        [GitIgnoreCatalog.Ruby] = "Ruby"
    };

    public static string LabelOf(string id) => Labels.GetValueOrDefault(id, id);

    public static IReadOnlyList<GitIgnoreStack> Detect(IProjectFiles files)
    {
        var all = files.EnumerateFiles("", MaxDepth);
        var found = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var frameworks = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in all)
        {
            var name = path[(path.LastIndexOf('/') + 1)..];
            var directory = path.Contains('/') ? path[..path.LastIndexOf('/')] : ".";
            foreach (var (id, matches) in Markers)
            {
                if (!matches(name)) continue;
                if (!found.TryGetValue(id, out var directories)) found[id] = directories = [];
                if (!directories.Contains(directory)) directories.Add(directory);
            }
            if (name == "package.json") frameworks.UnionWith(NodeFrameworks(files.ReadText(path)));
            if (name == "turbo.json") frameworks.Add(GitIgnoreCatalog.Node);
        }

        var stacks = new List<GitIgnoreStack>();
        foreach (var group in GitIgnoreCatalog.All)
        {
            if (found.TryGetValue(group.Id, out var directories)) stacks.Add(new GitIgnoreStack(group.Id, LabelOf(group.Id), [.. directories.Order(StringComparer.Ordinal)]));
            else if (frameworks.Contains(group.Id)) stacks.Add(new GitIgnoreStack(group.Id, group.Label, ["."]));
        }
        return stacks;
    }

    /// <summary>Os grupos de framework (Next, Nuxt, SvelteKit) que as dependências de um package.json declaram.</summary>
    internal static IEnumerable<string> NodeFrameworks(string? packageJson)
    {
        if (string.IsNullOrWhiteSpace(packageJson)) yield break;
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(packageJson);
        }
        catch (System.Text.Json.JsonException)
        {
            yield break;
        }
        var declared = new HashSet<string>(StringComparer.Ordinal);
        foreach (var section in new[] { "dependencies", "devDependencies" })
            if (root?[section] is JsonObject dependencies)
                foreach (var (name, _) in dependencies) declared.Add(name);
        if (declared.Contains("next")) yield return GitIgnoreCatalog.NodeNext;
        if (declared.Contains("nuxt") || declared.Contains("nuxt3")) yield return GitIgnoreCatalog.NodeNuxt;
        if (declared.Contains("@sveltejs/kit")) yield return GitIgnoreCatalog.NodeSvelteKit;
    }
}
