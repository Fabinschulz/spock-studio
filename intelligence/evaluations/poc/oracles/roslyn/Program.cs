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
    // Uma solucao (.sln) mede todos os projetos de uma vez, com as arestas entre eles; um .csproj mede so o projeto.
    var projects = new List<Project>();
    if (csproj.EndsWith(".sln", StringComparison.OrdinalIgnoreCase)) projects.AddRange((await workspace.OpenSolutionAsync(csproj)).Projects);
    else projects.Add(await workspace.OpenProjectAsync(csproj));
    var compilations = new List<Compilation>();
    foreach (var project in projects) compilations.Add(await project.GetCompilationAsync() ?? throw new Exception("sem compilacao"));
    var errors = compilations.Sum(c => c.GetDiagnostics().Count(d => d.Severity == DiagnosticSeverity.Error));
    Console.Error.WriteLine($"erros de compilacao: {errors}");
    foreach (var group in compilations.SelectMany(c => c.GetDiagnostics()).Where(d => d.Severity == DiagnosticSeverity.Error).GroupBy(d => d.Id).OrderByDescending(g => g.Count()).Take(5))
        Console.Error.WriteLine($"  {group.Key} x{group.Count()}: {group.First().GetMessage()} ({group.First().Location.GetLineSpan().Path})");
    var root = Path.GetDirectoryName(Path.GetFullPath(csproj))!;
    string Rel(string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    var edges = new Dictionary<string, Dictionary<string, int>>();
    var files = new List<string>();
    var seen = new HashSet<string>();
    foreach (var (compilation, tree) in compilations.SelectMany(c => c.SyntaxTrees.Select(t => (c, t))))
    {
        if (!tree.FilePath.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
        var from = Rel(tree.FilePath);
        if (from.StartsWith("obj/") || from.Contains("/obj/") || from.StartsWith("bin/") || from.Contains("/bin/")) continue;
        if (!seen.Add(from)) continue;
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
                    if (to == from || to.StartsWith("obj/") || to.Contains("/obj/") || to.StartsWith("bin/") || to.Contains("/bin/")) continue;
                    if (!edges.TryGetValue(from, out var set)) edges[from] = set = new();
                    set[to] = set.GetValueOrDefault(to) + 1;
                }
            }
        }
    }
    File.WriteAllText(output, JsonSerializer.Serialize(new { files, edges }, new JsonSerializerOptions { WriteIndented = false }));
    Console.Error.WriteLine($"arquivos: {files.Count}, com saida: {edges.Count}, arestas: {edges.Values.Sum(e => e.Count)}");
}
