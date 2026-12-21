using Mariliz.Application.Context;
using Mariliz.Core.Discovery;
using L = Mariliz.Application.Analysis.ArchitectureLayers;

namespace Mariliz.Application.Analysis;

internal sealed record DotnetAnalysis(
    List<DotnetProjectNode> Nodes, List<ArchitectureFinding> Findings, List<ArchitectureAttentionPoint> Attention, List<ArchitectureCycle> Cycles);

// Regras puras sobre os projetos já lidos (<see cref="DotnetProjectReader"/>) e, quando há mapa, sobre o que o código deles faz (<see cref="DotnetObservation"/>).
// A direção entre camadas vale para a referência declarada no manifesto (confiança declared) e, com o mapa, para a dependência que o código tem sem referência direta
// (a classe da aresta mais firme). Aresta ambiguous nunca vira violação: vira ponto de atenção com os candidatos.
internal static class DotnetArchitecture
{
    private const int MaxEvidence = 3;

    // Orquestrar casos de uso e validar a entrada é papel da aplicação; banco, nuvem, web, cache e SDKs de IA são infraestrutura.
    private static readonly HashSet<string> AllowedInApplication = new(StringComparer.Ordinal) { "mediatr", "fluentvalidation", "automapper" };

    private static readonly HashSet<string> TestFrameworks = new(StringComparer.Ordinal) { "xunit", "nunit", "mstest" };

    internal static DotnetAnalysis Analyze(IReadOnlyList<DotnetProjectInfo> projects, DotnetObservation? observed)
    {
        var known = projects.ToDictionary(project => project.Path, StringComparer.Ordinal);
        var tested = projects.Where(project => project.Layer == L.Tests).SelectMany(project => project.References).ToHashSet(StringComparer.Ordinal);
        var nodes = projects.Select(project => new DotnetProjectNode(
                project.Path, project.Name, project.Layer, project.References.Where(known.ContainsKey).ToList(),
                project.Frameworks.Select(framework => framework.Id).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList(),
                project.Layer == L.Tests || tested.Contains(project.Path)))
            .ToList();

        var findings = new List<ArchitectureFinding>();
        var attention = new List<ArchitectureAttentionPoint>();
        foreach (var project in projects)
        {
            Direction(project, known, observed, findings, attention);
            if (Misplaced(project) is { } misplaced) findings.Add(misplaced);
        }

        Untested(nodes, findings);
        var cycles = (observed?.Cycles ?? []).ToList();
        findings.AddRange(cycles.Select(cycle => CycleFinding(cycle, projects)));
        return new DotnetAnalysis(nodes, findings, attention, cycles);
    }

    internal static string Label(string layer) => DotnetLayers.Label(layer);

    private static void Direction(DotnetProjectInfo project, Dictionary<string, DotnetProjectInfo> known, DotnetObservation? observed,
        List<ArchitectureFinding> findings, List<ArchitectureAttentionPoint> attention)
    {
        var declared = project.References.Where(known.ContainsKey).ToList();
        List<string> seen = observed is null ? [] : [.. observed.TargetsOf(project.Path).Where(target => !declared.Contains(target) && known.ContainsKey(target)).Order(StringComparer.Ordinal)];
        foreach (var target in declared.Concat(seen))
        {
            var to = known[target];
            if (!DotnetLayers.Violates(project.Layer, to.Layer)) continue;
            var link = observed is not null && observed.Links.TryGetValue((project.Path, target), out var found) ? found : null;
            var isDeclared = declared.Contains(target);
            var counted = link?.ByConfidence.Where(pair => ArchitectureEvidence.Counts(pair.Key)).Select(pair => pair.Key).ToList() ?? [];
            var title = $"{project.Name} ({DotnetLayers.Label(project.Layer)}) depende de {to.Name} ({DotnetLayers.Label(to.Layer)})";
            var edges = link?.Edges.Where(edge => ArchitectureEvidence.Counts(edge.Confidence)).Take(MaxEvidence).Select(ArchitectureEvidence.Of) ?? [];
            if (isDeclared || counted.Count > 0)
            {
                IEnumerable<Evidence> proof = isDeclared ? [new Evidence(project.Path, $"ProjectReference={target}"), .. edges] : edges;
                findings.Add(new ArchitectureFinding(ArchitectureFindingCodes.DependencyDirection, ArchitectureSeverities.Warning, title, [.. proof],
                    isDeclared ? MapConfidence.Declared : ArchitectureEvidence.Strongest(counted)));
            }
            else if (link is not null)
                attention.Add(AmbiguousPoint($"{project.Name} ({DotnetLayers.Label(project.Layer)}) pode depender de {to.Name} ({DotnetLayers.Label(to.Layer)}): a relação é ambígua", link));
        }
    }

    internal static ArchitectureAttentionPoint AmbiguousPoint(string title, BoundaryLink link)
    {
        var ambiguous = link.Edges.Where(edge => edge.Confidence == MapConfidence.Ambiguous).ToList();
        return new ArchitectureAttentionPoint(ArchitectureAttentionCodes.AmbiguousDependency, title,
            [.. ambiguous.Take(MaxEvidence).Select(ArchitectureEvidence.Of)],
            [.. ambiguous.SelectMany(edge => edge.Candidates).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Take(MapConfidence.MaxCandidates)]);
    }

    private static ArchitectureFinding? Misplaced(DotnetProjectInfo project)
    {
        var used = project.Frameworks.Where(framework => !TestFrameworks.Contains(framework.Id)).ToList();
        var misplaced = project.Layer switch
        {
            L.Domain => used,
            L.Application => used.Where(framework => !AllowedInApplication.Contains(framework.Id)).ToList(),
            _ => []
        };
        if (misplaced.Count == 0) return null;
        var code = project.Layer == L.Domain ? ArchitectureFindingCodes.FrameworkInDomain : ArchitectureFindingCodes.InfrastructureInApplication;
        return new ArchitectureFinding(code, ArchitectureSeverities.Warning,
            $"{project.Name} ({DotnetLayers.Label(project.Layer)}) usa {string.Join(", ", misplaced.Select(framework => framework.Name).Distinct(StringComparer.Ordinal))}",
            misplaced.SelectMany(framework => framework.Evidence).Take(6).ToList(), MapConfidence.Declared);
    }

    private static void Untested(List<DotnetProjectNode> nodes, List<ArchitectureFinding> findings)
    {
        var untested = nodes.Where(node => !node.Tested && node.Layer != L.Unknown).ToList();
        if (untested.Count > 0 && nodes.Any(node => node.Layer == L.Tests))
            findings.Add(new ArchitectureFinding(ArchitectureFindingCodes.UntestedProject, ArchitectureSeverities.Info,
                $"{untested.Count} projeto(s) sem projeto de teste que os referencie: {string.Join(", ", untested.Take(8).Select(node => node.Name))}",
                untested.Take(8).Select(node => new Evidence(node.Path)).ToList()));
        else if (nodes.Count > 0 && nodes.All(node => node.Layer != L.Tests))
            findings.Add(new ArchitectureFinding(ArchitectureFindingCodes.UntestedProject, ArchitectureSeverities.Info,
                "Nenhum projeto de teste .NET", nodes.Take(3).Select(node => new Evidence(node.Path)).ToList()));
    }

    private static ArchitectureFinding CycleFinding(ArchitectureCycle cycle, IReadOnlyList<DotnetProjectInfo> projects)
    {
        var paths = cycle.Nodes.Select(name => projects.First(project => project.Name == name).Path);
        return new ArchitectureFinding(ArchitectureFindingCodes.DependencyCycle, ArchitectureSeverities.Info,
            $"Ciclo entre {cycle.Nodes.Count} projeto(s): {string.Join(" → ", [.. cycle.Example, cycle.Example[0]])}", [.. paths.Take(6).Select(path => new Evidence(path))]);
    }
}
