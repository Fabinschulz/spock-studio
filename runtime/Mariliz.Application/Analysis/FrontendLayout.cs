using System.Text.Json;
using Mariliz.Core.Discovery;
using Mariliz.Core.Text;

namespace Mariliz.Application.Analysis;

/// <summary>
/// Um pacote de frontend React ou Next e a estrutura app/features/shared dele, como os arquivos e o manifesto mostram: nada aqui depende do conteúdo do código.
/// <paramref name="Code"/> são os arquivos de código abaixo de <paramref name="Source"/>, os de teste inclusive.
/// </summary>
internal sealed record FrontendLayout(
    string Root, string Source, string Manifest, IReadOnlyList<string> Code, IReadOnlyList<string> Folders, IReadOnlyList<string> Features, string FeaturesFolder,
    string SharedFolder, string? LintConfig, bool LayerLint)
{
    internal const string SharedUnit = "@shared";

    internal string RootLabel => Root.Length == 0 ? "." : Root;
}

internal static class FrontendLayouts
{
    internal const string Features = "features";
    internal const string SharedFolder = "shared";

    private static readonly string[] CodeExtensions = [".ts", ".tsx", ".js", ".jsx", ".mjs"];
    private static readonly string[] LintConfigs = ["eslint.config.js", "eslint.config.mjs", "eslint.config.cjs", "eslint.config.ts", ".eslintrc", ".eslintrc.json", ".eslintrc.js", ".eslintrc.cjs"];
    private static readonly string[] LayerRules = ["no-restricted-imports", "no-restricted-paths", "boundaries"];

    internal static List<FrontendLayout> Find(IReadOnlyList<string> all, Func<string, string?> read)
    {
        var layouts = new List<FrontendLayout>();
        foreach (var manifest in all.Where(path => Path.GetFileName(path) == "package.json").Order(StringComparer.Ordinal))
        {
            if (!UsesReact(read(manifest))) continue;
            var root = ProjectPath.Parent(manifest);
            var srcFolder = ProjectPath.Combine(root, "src");
            var source = all.Any(path => Inside(srcFolder, path)) ? srcFolder : root;
            var code = all.Where(path => Inside(source, path) && IsCode(path)).ToList();
            if (code.Count == 0) continue;

            var featuresFolder = ProjectPath.Combine(source, Features);
            var lintConfig = LintConfigs.Select(name => ProjectPath.Combine(root, name)).FirstOrDefault(all.Contains);
            layouts.Add(new FrontendLayout(
                root, source, manifest, code,
                Distinct(code.Select(path => FirstFolder(source, path))), Distinct(code.Select(path => FirstFolder(featuresFolder, path))), featuresFolder,
                ProjectPath.Combine(source, SharedFolder), lintConfig,
                lintConfig is not null && read(lintConfig) is { } lint && LayerRules.Any(rule => lint.Contains(rule, StringComparison.Ordinal))));
        }
        return layouts;
    }

    private static List<string> Distinct(IEnumerable<string?> folders) => folders.OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

    private static bool UsesReact(string? manifest)
    {
        if (manifest is null) return false;
        try
        {
            using var document = JsonDocument.Parse(manifest);
            return new[] { "dependencies", "devDependencies", "peerDependencies" }.Any(section =>
                document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(section, out var dependencies) && dependencies.ValueKind == JsonValueKind.Object
                && (dependencies.TryGetProperty("react", out _) || dependencies.TryGetProperty("next", out _)));
        }
        catch (JsonException)
        {
            return false;
        }
    }

    // A primeira pasta abaixo de folder ("src/features/vagas/x.ts" em "src/features" dá "vagas"); arquivo solto na pasta dá nulo.
    internal static string? FirstFolder(string folder, string path)
    {
        if (!Inside(folder, path)) return null;
        var rest = folder.Length == 0 ? path : path[(folder.Length + 1)..];
        var slash = rest.IndexOf('/');
        return slash < 0 ? null : rest[..slash];
    }

    internal static bool Inside(string folder, string path) => folder.Length == 0 || path.StartsWith(folder + "/", StringComparison.Ordinal);

    internal static bool IsCode(string path) =>
        CodeExtensions.Any(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) && !path.EndsWith(".d.ts", StringComparison.OrdinalIgnoreCase);

    internal static bool IsTest(string path)
    {
        var name = Path.GetFileName(path);
        return name.Contains(".test.", StringComparison.OrdinalIgnoreCase) || name.Contains(".spec.", StringComparison.OrdinalIgnoreCase);
    }

    internal static string WithoutExtension(string path) =>
        CodeExtensions.FirstOrDefault(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) is { } found ? path[..^found.Length] : path;
}
