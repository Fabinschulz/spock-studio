using Mariliz.Application.Context;

namespace Mariliz.Application.Analysis;

/// <summary>
/// O que o código dos projetos .NET faz de verdade, lido do mapa do índice: <paramref name="Links"/> são as ligações entre projetos (pelo caminho do <c>.csproj</c>, que é o
/// manifesto que nomeia o módulo) com a classe e a evidência de cada aresta, e <paramref name="Cycles"/> os ciclos que o motor achou entre eles.
/// </summary>
internal sealed record DotnetObservation(IReadOnlyDictionary<(string From, string To), BoundaryLink> Links, IReadOnlyList<ArchitectureCycle> Cycles)
{
    internal static DotnetObservation From(BoundaryMap modules, IReadOnlyList<DotnetProjectInfo> projects)
    {
        var byManifest = projects.ToDictionary(project => project.Path, StringComparer.Ordinal);
        var path = modules.Units.Where(unit => unit.Manifest is not null && byManifest.ContainsKey(unit.Manifest)).ToDictionary(unit => unit.Id, unit => unit.Manifest!, StringComparer.Ordinal);
        var links = modules.Links.Where(link => path.ContainsKey(link.Source) && path.ContainsKey(link.Target))
            .ToDictionary(link => (path[link.Source], path[link.Target]));
        // Um ciclo só é de projetos quando todo nó dele é um projeto: o mesmo grafo traz os pacotes do frontend, que são da outra análise.
        var cycles = modules.Cycles.Components.Where(component => component.Nodes.All(path.ContainsKey))
            .Select(component => new ArchitectureCycle(ArchitectureCycleScopes.DotnetProjects, [.. component.Nodes.Select(node => byManifest[path[node]].Name)], [.. component.Example.Select(node => byManifest[path[node]].Name)]))
            .ToList();
        return new DotnetObservation(links, cycles);
    }

    internal IEnumerable<string> TargetsOf(string project) => Links.Keys.Where(pair => pair.From == project).Select(pair => pair.To);
}
