using Mariliz.Application.Context;
using Mariliz.Core.Discovery;

namespace Mariliz.Application.Analysis;

internal sealed record FrontendAnalysis(List<FrontendModule> Modules, List<ArchitectureFinding> Findings, List<ArchitectureAttentionPoint> Attention);

// React e Next pela estrutura app/features/shared (REF-R1): uma feature usa outra só pela fronteira pública (o index, service, form ou domain dela), nunca pelo
// interior; e shared não importa feature. Regras puras sobre as arestas já lidas (do mapa do índice ou da leitura textual): aresta ambiguous nunca vira violação.
internal static class FrontendArchitecture
{
    private const int MaxEvidence = 3;
    private static readonly HashSet<string> PublicBoundaries = new(StringComparer.Ordinal) { "index", "service", "form", "domain" };

    internal static FrontendAnalysis Analyze(IReadOnlyList<FrontendObservation> observations)
    {
        var modules = new List<FrontendModule>();
        var findings = new List<ArchitectureFinding>();
        var attention = new List<ArchitectureAttentionPoint>();
        foreach (var observation in observations)
        {
            var layout = observation.Layout;
            var counted = observation.Edges.Items.Where(edge => ArchitectureEvidence.Counts(edge.Confidence)).ToList();
            var dependencies = counted.Where(edge => edge.From != FrontendLayout.SharedUnit).Select(edge => $"{edge.From} → {edge.To}").Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            modules.Add(new FrontendModule(layout.RootLabel, layout.Source.Length == 0 ? "." : layout.Source, layout.Folders, layout.Features, dependencies, layout.LayerLint));
            if (layout.Features.Count == 0) continue;

            findings.AddRange(Crossings(layout, counted, observation.Edges.Truncated));
            findings.AddRange(FromShared(counted, observation.Edges.Truncated));
            attention.AddRange(Ambiguous(observation.Edges.Items));
            if (!layout.LayerLint)
                findings.Add(new ArchitectureFinding(ArchitectureFindingCodes.NoLayerLint, ArchitectureSeverities.Info,
                    $"{(layout.Root.Length == 0 ? "O frontend" : layout.Root)} tem features, mas nenhuma regra de lint impede import entre elas",
                    [new Evidence(layout.LintConfig ?? layout.Manifest)]));
            findings.AddRange(Cycles(observation.Cycles));
            if (Untested(layout) is { } untested) findings.Add(untested);
        }
        return new FrontendAnalysis(modules, findings, attention);
    }

    private static IEnumerable<ArchitectureFinding> Crossings(FrontendLayout layout, List<FrontendEdge> counted, IReadOnlySet<(string From, string To)> truncated) =>
        counted.Where(edge => edge.From != FrontendLayout.SharedUnit && !IsPublic(layout, edge.TargetFile))
            .GroupBy(edge => (edge.From, edge.To))
            .OrderBy(group => group.Key.From, StringComparer.Ordinal).ThenBy(group => group.Key.To, StringComparer.Ordinal)
            .Select(group => new ArchitectureFinding(ArchitectureFindingCodes.FeatureCrossImport, ArchitectureSeverities.Warning,
                $"A feature {group.Key.From} importa o interior da feature {group.Key.To} ({Count(group.Count(), truncated.Contains(group.Key))})",
                [.. group.Take(MaxEvidence).Select(edge => edge.Proof)], ArchitectureEvidence.Strongest(group.Select(edge => edge.Confidence))));

    private static IEnumerable<ArchitectureFinding> FromShared(List<FrontendEdge> counted, IReadOnlySet<(string From, string To)> truncated) =>
        counted.Where(edge => edge.From == FrontendLayout.SharedUnit)
            .GroupBy(edge => edge.To)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new ArchitectureFinding(ArchitectureFindingCodes.SharedImportsFeature, ArchitectureSeverities.Warning,
                $"shared importa a feature {group.Key} ({Count(group.Count(), truncated.Contains((FrontendLayout.SharedUnit, group.Key)))})",
                [.. group.Take(MaxEvidence).Select(edge => edge.Proof)], ArchitectureEvidence.Strongest(group.Select(edge => edge.Confidence))));

    // A relação que o índice não afirma não é violação: fica como ponto de atenção, com o que o nome pode ser.
    private static IEnumerable<ArchitectureAttentionPoint> Ambiguous(IReadOnlyList<FrontendEdge> edges) =>
        edges.Where(edge => edge.Confidence == MapConfidence.Ambiguous)
            .GroupBy(edge => (edge.From, edge.To))
            .OrderBy(group => group.Key.From, StringComparer.Ordinal).ThenBy(group => group.Key.To, StringComparer.Ordinal)
            .Select(group => new ArchitectureAttentionPoint(ArchitectureAttentionCodes.AmbiguousDependency,
                $"{(group.Key.From == FrontendLayout.SharedUnit ? "shared" : $"A feature {group.Key.From}")} pode importar a feature {group.Key.To}: a relação é ambígua",
                [.. group.Take(MaxEvidence).Select(edge => edge.Proof)],
                [.. group.SelectMany(edge => edge.Candidates).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Take(MapConfidence.MaxCandidates)]));

    private static IEnumerable<ArchitectureFinding> Cycles(IReadOnlyList<ArchitectureCycle> cycles) =>
        cycles.Select(cycle => new ArchitectureFinding(ArchitectureFindingCodes.DependencyCycle, ArchitectureSeverities.Info,
            $"Ciclo entre {cycle.Nodes.Count} feature(s): {string.Join(" → ", [.. cycle.Example, cycle.Example[0]])}", []));

    private static ArchitectureFinding? Untested(FrontendLayout layout)
    {
        var untested = layout.Features.Where(feature => !layout.Code.Any(path => FrontendLayouts.Inside(ProjectPath(layout, feature), path) && FrontendLayouts.IsTest(path))).ToList();
        return untested.Count == 0 ? null : new ArchitectureFinding(ArchitectureFindingCodes.UntestedFeature, ArchitectureSeverities.Info,
            $"{untested.Count} feature(s) sem arquivo de teste na própria pasta: {string.Join(", ", untested.Take(8))}",
            untested.Take(8).Select(feature => new Evidence(ProjectPath(layout, feature))).ToList());
    }

    private static string ProjectPath(FrontendLayout layout, string feature) => Mariliz.Core.Text.ProjectPath.Combine(layout.FeaturesFolder, feature);

    // O destino é a fronteira pública da feature quando é a própria pasta dela (o index) ou um arquivo index, service, form ou domain; o resto é o interior.
    internal static bool IsPublic(FrontendLayout layout, string target)
    {
        var relative = FrontendLayouts.Inside(layout.FeaturesFolder, target) ? target[(layout.FeaturesFolder.Length + 1)..] : target;
        var parts = FrontendLayouts.WithoutExtension(relative).Split('/');
        return parts.Length == 1 || PublicBoundaries.Contains(parts[^1]);
    }

    private static string Count(int imports, bool atLeast) => $"{(atLeast ? "ao menos " : "")}{(imports == 1 ? "1 import" : $"{imports} imports")}";
}
