using System.Text.Json;
using Mariliz.Application.Discovery;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Analysis;

/// <summary>Um pacote que um manifesto declara; <paramref name="Version"/> é o texto declarado (faixa ou versão), nulo quando o manifesto não diz.</summary>
internal sealed record DeclaredDependency(string Ecosystem, string Name, string? Version, string Manifest);

/// <param name="Unreadable">Manifestos que não puderam ser interpretados: os pacotes deles não entram.</param>
internal sealed record DeclaredDependencies(IReadOnlyList<DeclaredDependency> Items, int Unreadable);

/// <summary>
/// Os pacotes de fora que o projeto declara em <c>.csproj</c> (NuGet) e <c>package.json</c> (npm). Pacote do próprio repositório (workspace) não é
/// dependência externa e sai.
/// </summary>
internal static class ExternalDependencies
{
    public const string Nuget = "nuget";
    public const string Npm = "npm";

    private static readonly string[] LocalProtocols = ["workspace:", "file:", "link:", "portal:"];

    public static DeclaredDependencies Read(IProjectFiles files, IReadOnlyList<string> all, Func<string, string?> read)
    {
        var central = new DotnetDetector.CentralVersions(files, all);
        var found = new List<DeclaredDependency>();
        var unreadable = 0;
        foreach (var csproj in all.Where(path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal))
        {
            if (DotnetDetector.Read(files, csproj, central, []) is { } project)
                found.AddRange(project.Packages.Select(package => new DeclaredDependency(Nuget, package.Key, package.Value is { Length: > 0 } version ? version : null, csproj)));
            else
                unreadable++;
        }

        var own = new HashSet<string>(StringComparer.Ordinal);
        var declared = new List<DeclaredDependency>();
        foreach (var manifest in all.Where(path => path == "package.json" || path.EndsWith("/package.json", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            if (read(manifest) is not { } text) continue;
            try
            {
                using var document = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    unreadable++;
                    continue;
                }
                if (root.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String) own.Add(name.GetString()!);
                declared.AddRange(NodeDetector.CollectDependencies(root)
                    .Where(item => !LocalProtocols.Any(protocol => item.Value.StartsWith(protocol, StringComparison.Ordinal)))
                    .Select(item => new DeclaredDependency(Npm, item.Key, item.Value.Length > 0 ? item.Value : null, manifest)));
            }
            catch (JsonException)
            {
                unreadable++;
            }
        }
        found.AddRange(declared.Where(item => !own.Contains(item.Name)));
        return new DeclaredDependencies(found, unreadable);
    }
}
