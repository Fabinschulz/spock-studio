using Mariliz.Application.Context;
using Mariliz.Core.Discovery;

namespace Mariliz.Application.Analysis;

// A evidência de uma aresta do índice como o relatório a mostra: o arquivo de origem e, no detalhe, o que ele alcança, a classe e as linhas.
internal static class ArchitectureEvidence
{
    // Na ordem do mais firme ao mais fraco: o achado sustentado por mais de uma classe de aresta leva a mais firme.
    private static readonly string[] Firmness = [MapConfidence.Declared, "resolved", "approved", MapConfidence.Extracted, MapConfidence.Inferred];

    internal static Evidence Of(BoundaryEdge edge) =>
        new(edge.Source, $"{edge.Kind} {edge.Target} ({edge.Confidence}{Lines(edge.Evidence)})");

    internal static bool Counts(string confidence) => confidence is not (MapConfidence.Ambiguous or MapConfidence.Broken);

    // Entre as classes que afirmam a ligação, a mais firme; nulo quando só há ambígua ou quebrada.
    internal static string? Strongest(IEnumerable<string> classes)
    {
        var present = classes.ToHashSet(StringComparer.Ordinal);
        return Firmness.FirstOrDefault(present.Contains);
    }

    private static string Lines(BoundaryEvidence? span) =>
        span is null ? "" : span.StartLine == span.EndLine ? $", linha {span.StartLine}" : $", linhas {span.StartLine} a {span.EndLine}";
}
