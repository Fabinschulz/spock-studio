using System.Text.RegularExpressions;
using Mariliz.Application.Context;
using Mariliz.Core.Discovery;
using Mariliz.Core.Text;

namespace Mariliz.Application.Analysis;

// O caminho sem mapa: lê o texto dos arquivos de feature e de shared e acha os imports por expressão regular. Resolve só o relativo e os apelidos
// comuns (@/ e ~/); pacote do node_modules volta nulo. A relação é textual, então a classe é a mais fraca que um extrator afirma (inferred).
internal static partial class FrontendImportScanner
{
    internal static FrontendEdges Scan(FrontendLayout layout, Func<string, string?> read)
    {
        if (layout.Features.Count == 0) return FrontendEdges.None;
        var edges = new List<FrontendEdge>();
        foreach (var file in layout.Code.Where(path => !FrontendLayouts.IsTest(path)))
        {
            var origin = FrontendLayouts.FirstFolder(layout.FeaturesFolder, file);
            var inShared = FrontendLayouts.Inside(layout.SharedFolder, file);
            if (origin is null && !inShared) continue;
            if (read(file) is not { } text) continue;
            foreach (Match match in Import().Matches(text))
            {
                var specifier = match.Groups["spec"].Value;
                // O alvo vem sem extensão e pode ser a própria pasta da feature (@/features/vagas, pelo index).
                if (Resolve(layout.Source, file, specifier) is not { } target || FrontendLayouts.FirstFolder(layout.FeaturesFolder, target + "/") is not { } feature) continue;
                var from = origin ?? FrontendLayout.SharedUnit;
                if (from != feature) edges.Add(new FrontendEdge(from, feature, target, MapConfidence.Inferred, new Evidence(file, $"import {specifier}"), []));
            }
        }
        return new FrontendEdges(edges, new HashSet<(string, string)>());
    }

    private static string? Resolve(string source, string file, string specifier)
    {
        if (specifier.StartsWith("./", StringComparison.Ordinal) || specifier.StartsWith("../", StringComparison.Ordinal))
            return ProjectPath.Resolve(ProjectPath.Parent(file), specifier);
        if (specifier.StartsWith("@/", StringComparison.Ordinal) || specifier.StartsWith("~/", StringComparison.Ordinal))
            return ProjectPath.Combine(source, specifier[2..]);
        return null;
    }

    [GeneratedRegex(@"(?:\bfrom\s+|\bimport\s*\(?\s*|\brequire\s*\(\s*)['""](?<spec>[^'""\r\n]+)['""]")]
    private static partial Regex Import();
}
