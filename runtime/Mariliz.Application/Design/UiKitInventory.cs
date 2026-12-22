using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Design;

/// <summary>
/// O que o kit instalado no projeto exporta, lido das declarações de tipo do pacote: uma lista escrita no Spock envelheceria a cada versão.
/// Só nomes de componente entram; o conteúdo dos arquivos nunca é tratado como instrução.
/// </summary>
/// <param name="Version">A versão do pacote instalado.</param>
/// <param name="Components">Os componentes exportados, sem ícones, em ordem alfabética.</param>
public sealed partial record UiKitInventory(string Version, IReadOnlyList<string> Components)
{
    private const int MaxFiles = 60;
    private const int MaxCharacters = 2_000_000;

    private static readonly string[] CommonDirectories = ["", "frontend", "web", "client", "app"];
    private static readonly string[] NotComponents = ["Props", "Options", "Mode", "Palette", "Icon", "Type", "Labels", "Items"];

    public bool Has(string component) => Components.Contains(component, StringComparer.Ordinal);

    /// <param name="near">Arquivos do projeto cujas pastas também são procuradas (um monorepo instala o kit junto do frontend).</param>
    public static UiKitInventory? Read(IProjectFiles files, IEnumerable<string>? near = null)
    {
        foreach (var directory in Directories(near))
        {
            var package = $"{directory}node_modules/{DesignSystemChoices.KitPackage}";
            if (files.ReadText($"{package}/package.json") is not { } manifest) continue;
            if (Manifest(manifest) is not (var version, var types)) continue;
            var names = new SortedSet<string>(StringComparer.Ordinal);
            var visited = new HashSet<string>(StringComparer.Ordinal);
            Collect(files, $"{package}/{types}", names, visited);
            if (names.Count > 0) return new(version, [.. names]);
        }
        return null;
    }

    private static IEnumerable<string> Directories(IEnumerable<string>? near)
    {
        var directories = new List<string>();
        foreach (var path in near ?? [])
        {
            var segments = path.Replace('\\', '/').Split('/');
            for (var length = segments.Length - 1; length > 0; length--)
                if (segments[length - 1] is not "src" && !segments.Take(length).Contains("src"))
                    directories.Add(string.Join('/', segments.Take(length)) + "/");
        }
        directories.AddRange(CommonDirectories.Select(item => item.Length == 0 ? "" : item + "/"));
        return directories.Distinct(StringComparer.Ordinal);
    }

    private static (string Version, string Types)? Manifest(string text)
    {
        try
        {
            if (JsonNode.Parse(text) is not JsonObject manifest) return null;
            var types = String((manifest["exports"] as JsonObject)?["."] is JsonObject entry ? entry["types"] : null) ?? String(manifest["types"]) ?? "dist/index.d.ts";
            return (String(manifest["version"]) ?? "", types.TrimStart('.', '/'));
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            return null;
        }

        static string? String(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var content) ? content : null;
    }

    private static void Collect(IProjectFiles files, string path, SortedSet<string> names, HashSet<string> visited)
    {
        if (visited.Count >= MaxFiles || !visited.Add(path) || files.ReadText(path) is not { Length: <= MaxCharacters } text) return;

        foreach (Match match in Declared().Matches(text)) Add(match.Groups[1].Value, names);
        foreach (Match match in ExportList().Matches(text))
            foreach (var item in match.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (item.StartsWith("type ", StringComparison.Ordinal)) continue;
                var parts = item.Split(" as ", StringSplitOptions.TrimEntries);
                Add(parts[^1], names);
            }
        var folder = path[..path.LastIndexOf('/')];
        foreach (Match match in ExportAll().Matches(text))
        {
            var target = Combine(folder, match.Groups[1].Value);
            var stem = target.EndsWith(".js", StringComparison.Ordinal) ? target[..^3] : target;
            var next = files.FileExists(stem + ".d.ts") ? stem + ".d.ts" : stem + "/index.d.ts";
            Collect(files, next, names, visited);
        }
    }

    private static string Combine(string folder, string relative)
    {
        var parts = new List<string>(folder.Split('/'));
        foreach (var segment in relative.Split('/'))
        {
            if (segment is "." or "") continue;
            if (segment == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
            else parts.Add(segment);
        }
        return string.Join('/', parts);
    }

    private static void Add(string name, SortedSet<string> names)
    {
        if (name.Length > 1 && char.IsAsciiLetterUpper(name[0]) && name.Any(char.IsAsciiLetterLower) && name.All(char.IsAsciiLetterOrDigit)
            && !NotComponents.Any(suffix => name.EndsWith(suffix, StringComparison.Ordinal)))
            names.Add(name);
    }

    [GeneratedRegex(@"^export\s+(?:declare\s+)?(?:default\s+)?(?:const|function|class)\s+(\w+)", RegexOptions.Multiline)]
    private static partial Regex Declared();

    // "export type { ... }" fica de fora: a palavra "type" entre "export" e a chave não casa.
    [GeneratedRegex(@"^export\s*\{([^}]*)\}", RegexOptions.Multiline)]
    private static partial Regex ExportList();

    [GeneratedRegex(@"^export\s+\*\s+from\s+['""](\.[^'""]*)['""]", RegexOptions.Multiline)]
    private static partial Regex ExportAll();
}
