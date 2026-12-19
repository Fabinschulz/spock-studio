using Mariliz.Application.Security;

namespace Mariliz.Application.GitIgnore;

/// <param name="Path">O arquivo, ou a pasta inteira (com barra no fim) quando é saída de build ou dependência: uma linha só para as milhares de dentro.</param>
/// <param name="Rule">A regra do .gitignore que o protegeria.</param>
/// <param name="Kind">Ver <see cref="GitIgnoreKinds"/>.</param>
/// <param name="Files">Quantos arquivos há sob o caminho.</param>
public sealed record GitIgnoreTracked(string Path, string Rule, string Kind, int Files);

/// <summary>
/// Acha, numa lista de caminhos versionados (ou alterados), o que nasce da máquina e não devia estar no repositório. Nome de pasta
/// sozinho engana (um <c>bin/</c> de scripts, um <c>dist/</c> publicado de propósito), então as pastas comuns só valem quando a pasta-pai
/// tem o arquivo da stack que as gera (um .csproj ao lado de <c>bin/</c>, um package.json ao lado de <c>dist/</c>).
/// </summary>
public static class GeneratedFiles
{
    private static readonly string[] Always =
    [
        "node_modules", "__pycache__", ".venv", ".vs", ".next", ".nuxt", ".svelte-kit", ".turbo", ".vite", ".parcel-cache", ".gradle",
        ".dart_tool", ".pytest_cache", ".mypy_cache", ".ruff_cache", ".tox", "TestResults"
    ];

    // Pasta -> as stacks cujo arquivo, ao lado dela, prova que ela é saída de build.
    private static readonly Dictionary<string, string[]> NextToProject = new(StringComparer.Ordinal)
    {
        ["bin"] = [GitIgnoreCatalog.DotNet],
        ["obj"] = [GitIgnoreCatalog.DotNet],
        ["dist"] = [GitIgnoreCatalog.Node, GitIgnoreCatalog.Python],
        ["build"] = [GitIgnoreCatalog.Node, GitIgnoreCatalog.Java, GitIgnoreCatalog.Flutter, GitIgnoreCatalog.Python],
        ["coverage"] = [GitIgnoreCatalog.Node, GitIgnoreCatalog.DotNet],
        ["target"] = [GitIgnoreCatalog.Java, GitIgnoreCatalog.Rust]
    };

    private static readonly string[] GeneratedExtensions = [".pyc", ".pyo", ".class", ".suo", ".user"];

    /// <param name="paths">Os caminhos a conferir (relativos à raiz, com '/').</param>
    /// <param name="known">Os arquivos do projeto que provam as stacks; só é lido se um caminho tiver nome de pasta de build (quem tem mais arquivos, prova mais).</param>
    public static IReadOnlyList<GitIgnoreTracked> Find(IEnumerable<string> paths, Func<IEnumerable<string>> known, bool includeSecrets = true)
    {
        var projects = new Lazy<Dictionary<string, HashSet<string>>>(() => ProjectDirectories(known()));
        var found = new Dictionary<string, GitIgnoreTracked>(StringComparer.Ordinal);
        foreach (var path in paths)
        {
            if (Classify(path, projects, includeSecrets) is not { } item) continue;
            found[item.Path] = found.TryGetValue(item.Path, out var seen) ? seen with { Files = seen.Files + 1 } : item;
        }
        return [.. found.Values.OrderBy(item => item.Path, StringComparer.Ordinal)];
    }

    /// <summary>Quais pastas (a raiz é ".") têm, direto nelas, o arquivo de cada stack.</summary>
    private static Dictionary<string, HashSet<string>> ProjectDirectories(IEnumerable<string> known)
    {
        var result = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var path in known)
        {
            var name = path[(path.LastIndexOf('/') + 1)..];
            var directory = path.Contains('/') ? path[..path.LastIndexOf('/')] : ".";
            foreach (var stack in StacksOf(name))
            {
                if (!result.TryGetValue(directory, out var stacks)) result[directory] = stacks = new HashSet<string>(StringComparer.Ordinal);
                stacks.Add(stack);
            }
        }
        return result;
    }

    private static IEnumerable<string> StacksOf(string name)
    {
        if (name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".fsproj", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".vbproj", StringComparison.OrdinalIgnoreCase)) yield return GitIgnoreCatalog.DotNet;
        if (name == "package.json") yield return GitIgnoreCatalog.Node;
        if (name is "pom.xml" or "build.gradle" or "build.gradle.kts") yield return GitIgnoreCatalog.Java;
        if (name == "Cargo.toml") yield return GitIgnoreCatalog.Rust;
        if (name == "pubspec.yaml") yield return GitIgnoreCatalog.Flutter;
        if (name is "pyproject.toml" or "setup.py") yield return GitIgnoreCatalog.Python;
    }

    private static GitIgnoreTracked? Classify(string path, Lazy<Dictionary<string, HashSet<string>>> projects, bool includeSecrets)
    {
        var segments = path.Split('/');
        for (var index = 0; index < segments.Length - 1; index++)
        {
            var segment = segments[index];
            var parent = index == 0 ? "." : string.Join('/', segments.Take(index));
            var proven = Always.Contains(segment, StringComparer.Ordinal)
                         || NextToProject.TryGetValue(segment, out var stacks) && projects.Value.TryGetValue(parent, out var present) && stacks.Any(present.Contains);
            if (proven) return new GitIgnoreTracked(string.Join('/', segments.Take(index + 1)) + "/", segment + "/", GitIgnoreKinds.Generated, 1);
        }

        var name = segments[^1];
        if (GeneratedExtensions.FirstOrDefault(extension => name.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) is { } generated)
            return new GitIgnoreTracked(path, "*" + generated, GitIgnoreKinds.Generated, 1);
        if (includeSecrets && SensitiveFiles.Severity(path) is not null)
            return new GitIgnoreTracked(path, SecretRule(name), GitIgnoreKinds.Secret, 1);
        return null;
    }

    private static string SecretRule(string name) => name.StartsWith(".env", StringComparison.Ordinal) ? ".env" : name.Contains('.') ? "*" + name[name.LastIndexOf('.')..] : name;

    /// <summary>O comando que tira os caminhos do índice do git sem apagá-los do disco. O Spock nunca o roda sozinho.</summary>
    public static string RemoveFromIndexCommand(IEnumerable<string> paths) =>
        "git rm -r --cached -- " + string.Join(' ', paths.Select(path => path.Contains(' ') || path.Contains('\'') ? $"\"{path.Replace("\"", "\\\"")}\"" : path));
}
