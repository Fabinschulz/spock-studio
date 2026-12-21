using Mariliz.Application.Context;
using Mariliz.Application.Ports;
using Mariliz.Core.Discovery;

namespace Mariliz.Application.Analysis;

// Junta as análises por plataforma no relatório e diz de onde ele veio. É pura: o mapa já foi lido (ou não) e o disco é só leitura.
internal static class ArchitectureReportComposer
{
    internal static ArchitectureReport Compose(string projectId, IProjectFiles files, ArchitectureInputs inputs, DateTimeOffset analyzedAt, ArchitectureMapRead read)
    {
        var view = read.View;
        var projects = DotnetProjectReader.Read(files, inputs.All);
        var dotnet = DotnetArchitecture.Analyze(projects, view is null || projects.Count == 0 ? null : DotnetObservation.From(view.Modules, projects));

        var limitations = new List<string>();
        var layouts = FrontendLayouts.Find(inputs.All, inputs.Read);
        var observations = layouts.Select(layout => Observe(layout, view, inputs.Read, limitations)).ToList();
        var frontend = FrontendArchitecture.Analyze(observations);
        var packageCycles = view is null ? [] : PackageCycles(view.Modules, layouts);

        var findings = dotnet.Findings.Concat(frontend.Findings).Concat(packageCycles.Select(cycle => PackageCycleFinding(cycle, layouts))).Concat(CodeSize.LargeFiles(inputs.All, inputs.Read))
            .OrderBy(finding => finding.Severity == ArchitectureSeverities.Warning ? 0 : 1)
            .ToList();
        var cycles = dotnet.Cycles.Concat(observations.SelectMany(observation => observation.Cycles)).Concat(packageCycles).ToList();
        var attention = dotnet.Attention.Concat(frontend.Attention).ToList();
        return new ArchitectureReport(projectId, analyzedAt, dotnet.Nodes, frontend.Modules, findings, OwnImplementations.Detect(inputs.All, dotnet.Nodes),
            Provenance(read, view, cycles, attention, limitations));
    }

    private static FrontendObservation Observe(FrontendLayout layout, ArchitectureMapView? view, Func<string, string?> read, List<string> limitations)
    {
        if (layout.Features.Count == 0) return new FrontendObservation(layout, FrontendEdges.None, []);
        if (view is not null && view.Folders.TryGetValue(layout.Root, out var folders))
            return new FrontendObservation(layout, FrontendMapEdges.From(folders, layout), FeatureCycles(folders, layout));
        if (view is not null) limitations.Add($"O mapa não respondeu para o frontend {layout.RootLabel}: os imports entre as features dele vêm da leitura textual, sem confiança nem ciclos.");
        return new FrontendObservation(layout, FrontendImportScanner.Scan(layout, read), []);
    }

    private static List<ArchitectureCycle> FeatureCycles(BoundaryMap folders, FrontendLayout layout)
    {
        string Name(string node) => node == layout.SharedFolder ? "shared" : node;
        return [.. folders.Cycles.Components.Select(component =>
            new ArchitectureCycle(ArchitectureCycleScopes.Features, [.. component.Nodes.Select(Name)], [.. component.Example.Select(Name)]))];
    }

    // Um ciclo é de pacotes quando todo nó dele é o módulo de um pacote React; os de projetos .NET são da outra análise.
    private static List<ArchitectureCycle> PackageCycles(BoundaryMap modules, IReadOnlyList<FrontendLayout> layouts)
    {
        var names = modules.Units.Where(unit => unit.Manifest is not null)
            .Join(layouts, unit => unit.Manifest, layout => layout.Manifest, (unit, layout) => (unit.Id, layout.RootLabel), StringComparer.Ordinal)
            .ToDictionary(pair => pair.Id, pair => pair.RootLabel, StringComparer.Ordinal);
        return [.. modules.Cycles.Components.Where(component => component.Nodes.All(names.ContainsKey))
            .Select(component => new ArchitectureCycle(ArchitectureCycleScopes.FrontendPackages, [.. component.Nodes.Select(node => names[node])], [.. component.Example.Select(node => names[node])]))];
    }

    private static ArchitectureFinding PackageCycleFinding(ArchitectureCycle cycle, IReadOnlyList<FrontendLayout> layouts) =>
        new(ArchitectureFindingCodes.DependencyCycle, ArchitectureSeverities.Info,
            $"Ciclo entre {cycle.Nodes.Count} pacote(s) de frontend: {string.Join(" → ", [.. cycle.Example, cycle.Example[0]])}",
            [.. layouts.Where(layout => cycle.Nodes.Contains(layout.RootLabel)).Take(6).Select(layout => new Evidence(layout.Manifest))]);

    private static ArchitectureProvenance Provenance(ArchitectureMapRead read, ArchitectureMapView? view, List<ArchitectureCycle> cycles,
        List<ArchitectureAttentionPoint> attention, List<string> limitations)
    {
        if (view is null)
            return new ArchitectureProvenance(ArchitectureSources.Fallback, read.FallbackReason, null, cycles, attention,
                [new ReachBlindSpot(ArchitectureBlindSpotKinds.NoMap, read.FallbackReason ?? ArchitectureFallbackReasons.NoMap, null)],
                [.. limitations, .. ArchitectureLimitations.Always, ArchitectureLimitations.NoMapEdges]);
        var maps = view.Folders.Values.Prepend(view.Modules).ToList();
        return new ArchitectureProvenance(ArchitectureSources.Index, null, view.GraphRevision, cycles, attention,
            [.. maps.SelectMany(map => map.BlindSpots).Distinct()],
            [.. maps.SelectMany(map => map.Limitations).Concat(limitations).Concat(ArchitectureLimitations.Always).Distinct(StringComparer.Ordinal)]);
    }
}
