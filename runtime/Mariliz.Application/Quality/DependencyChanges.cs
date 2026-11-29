using System.Text.RegularExpressions;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Quality;

/// <param name="Exact">A versão é a que o projeto instala, não um piso: pin exato (<c>==</c>, <c>=</c>, versão sem prefixo, <c>go.mod</c>). Com <c>^</c> ou <c>~</c> o gerenciador pode instalar outra.</param>
public sealed record DeclaredDependency(PackageVersion Package, string Path, int Line, string Excerpt, bool Exact);

/// <summary>
/// As dependências que a alteração acrescentou ou mudou, lidas só das linhas adicionadas dos arquivos de manifesto: package.json,
/// *.csproj e *.props (PackageReference e PackageVersion), requirements*.txt e pyproject.toml (só <c>==</c>), go.mod e Cargo.toml.
/// Lê a versão declarada, não a resolvida: arquivo de bloqueio, Maven e Gradle não entram nesta primeira entrega. Nada aqui sai do
/// computador; a lista só vai a uma base de vulnerabilidades se a pessoa pedir a consulta.
/// </summary>
public static partial class DependencyChanges
{
    // Chaves do package.json e do Cargo.toml que têm cara de "nome": "1.2.3" sem ser dependência.
    private static readonly HashSet<string> NotPackages = new(StringComparer.OrdinalIgnoreCase)
    {
        "version", "rust-version", "node", "npm", "pnpm", "yarn", "bun", "vscode", "edition", "resolver"
    };

    public static IReadOnlyList<DeclaredDependency> Extract(ChangeSet changes)
    {
        var found = new List<DeclaredDependency>();
        foreach (var file in changes.Files.Where(file => file.Status != FileStatuses.Deleted && file.SkippedReason is null))
        {
            var name = System.IO.Path.GetFileName(file.Path);
            // Uma linha reescrita (a vírgula que sobrou, a ordem que mudou) aparece como removida e adicionada com o mesmo pacote e versão: não mudou.
            var unchanged = file.RemovedLines.Select(line => Parse(name, line.Text)).Where(item => item is not null).Select(item => item!.Value.Package).ToHashSet();
            foreach (var line in file.AddedLines.Where(line => line.NewNumber is not null))
            {
                var dependency = Parse(name, line.Text);
                if (dependency is null || unchanged.Contains(dependency.Value.Package)) continue;
                var (package, exact) = dependency.Value;
                found.Add(new DeclaredDependency(package, file.Path, line.NewNumber!.Value, ChangeDetectors.Excerpt(line.Text), exact));
            }
        }
        return [.. found.DistinctBy(item => (item.Package, item.Path, item.Line))];
    }

    private static (PackageVersion Package, bool Exact)? Parse(string fileName, string text)
    {
        if (fileName == "package.json") return Npm(text);
        if (fileName.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".props", StringComparison.OrdinalIgnoreCase)) return NuGet(text);
        if (fileName.StartsWith("requirements", StringComparison.OrdinalIgnoreCase) && fileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) return Pip(text, quoted: false);
        if (fileName == "pyproject.toml") return Pip(text, quoted: true);
        if (fileName == "go.mod") return Go(text);
        if (fileName == "Cargo.toml") return Cargo(text);
        return null;
    }

    private static (PackageVersion, bool)? Npm(string text)
    {
        var match = NpmLine().Match(text);
        if (!match.Success || NotPackages.Contains(match.Groups["name"].Value)) return null;
        var spec = match.Groups["spec"].Value;
        var version = Regex.Match(spec, @"^(?<prefix>[\^~]?)v?(?<v>\d+\.\d+(?:\.\d+)?(?:[-+][0-9A-Za-z.\-]+)?)$");
        if (!version.Success) return null;
        return (new PackageVersion("npm", match.Groups["name"].Value, version.Groups["v"].Value), version.Groups["prefix"].Length == 0);
    }

    private static (PackageVersion, bool)? NuGet(string text)
    {
        var element = NuGetElement().Match(text);
        if (!element.Success) return null;
        var attributes = element.Groups["attributes"].Value;
        var name = Regex.Match(attributes, @"\b(?:Include|Update)\s*=\s*""(?<n>[^""$]+)""");
        var version = Regex.Match(attributes, @"\bVersion(?:Override)?\s*=\s*""(?<v>\d+(?:\.\d+){1,3}(?:[-+][0-9A-Za-z.\-]+)?)""");
        return name.Success && version.Success ? (new PackageVersion("NuGet", name.Groups["n"].Value, version.Groups["v"].Value), true) : null;
    }

    private static (PackageVersion, bool)? Pip(string text, bool quoted)
    {
        var match = (quoted ? PipQuoted() : PipPlain()).Match(text);
        return match.Success ? (new PackageVersion("PyPI", match.Groups["name"].Value, match.Groups["v"].Value), true) : null;
    }

    private static (PackageVersion, bool)? Go(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.StartsWith("replace", StringComparison.Ordinal) || trimmed.StartsWith("exclude", StringComparison.Ordinal) || trimmed.StartsWith("retract", StringComparison.Ordinal)) return null;
        var match = GoLine().Match(text);
        // O OSV guarda as versões de Go sem o "v" inicial.
        return match.Success ? (new PackageVersion("Go", match.Groups["name"].Value, match.Groups["v"].Value), true) : null;
    }

    private static (PackageVersion, bool)? Cargo(string text)
    {
        var match = CargoLine().Match(text);
        if (!match.Success || NotPackages.Contains(match.Groups["name"].Value)) return null;
        var spec = match.Groups["spec"].Value;
        var exact = spec.StartsWith('=');
        var version = spec.TrimStart('=', '^', '~', ' ');
        return Regex.IsMatch(version, @"^\d+\.\d+(\.\d+)?([-+][0-9A-Za-z.\-]+)?$") ? (new PackageVersion("crates.io", match.Groups["name"].Value, version), exact) : null;
    }

    [GeneratedRegex(@"^\s*""(?<name>@?[A-Za-z0-9][A-Za-z0-9._\-]*(?:/[A-Za-z0-9._\-]+)?)""\s*:\s*""(?<spec>[^""]+)""\s*,?\s*$")]
    private static partial Regex NpmLine();

    [GeneratedRegex(@"<Package(?:Reference|Version)\b(?<attributes>[^>]*)>?")]
    private static partial Regex NuGetElement();

    [GeneratedRegex(@"^\s*(?<name>[A-Za-z0-9][A-Za-z0-9._\-]*)(?:\[[^\]]*\])?\s*==\s*(?<v>\d[0-9A-Za-z.\-+]*)")]
    private static partial Regex PipPlain();

    [GeneratedRegex(@"""(?<name>[A-Za-z0-9][A-Za-z0-9._\-]*)(?:\[[^\]]*\])?\s*==\s*(?<v>\d[0-9A-Za-z.\-+]*)""")]
    private static partial Regex PipQuoted();

    [GeneratedRegex(@"^\s*(?:require\s+)?(?<name>[A-Za-z0-9][A-Za-z0-9.\-]*\.[A-Za-z]{2,}/[A-Za-z0-9._\-/~]+)\s+v(?<v>\d[0-9A-Za-z.\-+]*)")]
    private static partial Regex GoLine();

    [GeneratedRegex(@"^\s*(?<name>[A-Za-z0-9_\-]+)\s*=\s*(?:""(?<spec>[=^~]?\s*\d[^""]*)""|\{[^}]*\bversion\s*=\s*""(?<spec>[=^~]?\s*\d[^""]*)"")")]
    private static partial Regex CargoLine();
}
