using System.Text.Json;
using Microsoft.Build.Locator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.MSBuild;

MSBuildLocator.RegisterDefaults();
await Run(args[0], args[1]);

static async Task Run(string csproj, string output)
{
    using var workspace = MSBuildWorkspace.Create();
    workspace.WorkspaceFailed += (_, e) => Console.Error.WriteLine("ws: " + e.Diagnostic.Message);
    var project = await workspace.OpenProjectAsync(csproj);
    var compilation = await project.GetCompilationAsync() ?? throw new Exception("sem compilacao");
    var errors = compilation.GetDiagnostics().Count(d => d.Severity == DiagnosticSeverity.Error);
    Console.Error.WriteLine($"erros de compilacao: {errors}");
    var root = Path.GetDirectoryName(Path.GetFullPath(csproj))!;
    string Rel(string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    var edges = new Dictionary<string, Dictionary<string, int>>();
    var files = new List<string>();
    foreach (var tree in compilation.SyntaxTrees)
    {
        if (!tree.FilePath.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
        var from = Rel(tree.FilePath);
        if (from.StartsWith("obj/") || from.StartsWith("bin/")) continue;
        files.Add(from);
        var model = compilation.GetSemanticModel(tree);
        var node = await tree.GetRootAsync();
        foreach (var id in node.DescendantNodes().OfType<SimpleNameSyntax>())
        {
            var info = model.GetSymbolInfo(id);
            var symbols = info.Symbol is not null ? new[] { info.Symbol } : info.CandidateSymbols.ToArray();
            foreach (var symbol in symbols)
            {
                if (symbol is INamespaceSymbol) continue;
                var target = symbol is IMethodSymbol { ReducedFrom: { } reduced } ? reduced : symbol;
                foreach (var location in target.OriginalDefinition.Locations)
                {
                    if (!location.IsInSource || location.SourceTree is null) continue;
                    var to = Rel(location.SourceTree.FilePath);
                    if (to == from || to.StartsWith("obj/") || to.StartsWith("bin/")) continue;
                    if (!edges.TryGetValue(from, out var set)) edges[from] = set = new();
                    set[to] = set.GetValueOrDefault(to) + 1;
                }
            }
        }
    }
    File.WriteAllText(output, JsonSerializer.Serialize(new { files, edges }, new JsonSerializerOptions { WriteIndented = false }));
    Console.Error.WriteLine($"arquivos: {files.Count}, com saida: {edges.Count}, arestas: {edges.Values.Sum(e => e.Count)}");
}
