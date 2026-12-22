using Mariliz.Application.Context;

namespace Mariliz.Application.Analysis;

// O caminho com mapa: as ligações entre as pastas de feature (e shared) que o índice afirma ou marca ambiguous, com a classe e as linhas de cada aresta. Não lê arquivo nenhum.
internal static class FrontendMapEdges
{
    internal static FrontendEdges From(BoundaryMap folders, FrontendLayout layout)
    {
        var edges = new List<FrontendEdge>();
        var truncated = new HashSet<(string, string)>();
        foreach (var link in folders.Links)
        {
            if (link.Target == layout.SharedFolder || link.Source == link.Target) continue;
            var from = link.Source == layout.SharedFolder ? FrontendLayout.SharedUnit : link.Source;
            if (link.Omitted > 0) truncated.Add((from, link.Target));
            edges.AddRange(link.Edges.Select(edge => new FrontendEdge(from, link.Target, edge.Target, edge.Confidence, ArchitectureEvidence.Of(edge), edge.Candidates)));
        }
        return new FrontendEdges(edges, truncated);
    }
}
