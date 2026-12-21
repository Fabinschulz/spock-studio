using Mariliz.Core.Discovery;

namespace Mariliz.Application.Analysis;

/// <summary>
/// Um import de uma feature (ou da pasta shared, <see cref="FrontendLayout.SharedUnit"/>) para o arquivo de outra feature. <paramref name="TargetFile"/> é o arquivo (do mapa)
/// ou o destino já resolvido sem extensão (da leitura textual); <paramref name="Candidates"/> só existe em aresta ambiguous.
/// </summary>
internal sealed record FrontendEdge(string From, string To, string TargetFile, string Confidence, Evidence Proof, IReadOnlyList<string> Candidates);

/// <param name="Truncated">Os pares (origem, destino) cujo mapa trouxe só as arestas mais firmes: a contagem de imports deles é um mínimo.</param>
internal sealed record FrontendEdges(IReadOnlyList<FrontendEdge> Items, IReadOnlySet<(string From, string To)> Truncated)
{
    internal static readonly FrontendEdges None = new([], new HashSet<(string, string)>());
}

/// <summary>Um pacote, as arestas entre as features dele e os ciclos que o motor achou entre elas; é tudo o que <see cref="FrontendArchitecture"/> precisa.</summary>
internal sealed record FrontendObservation(FrontendLayout Layout, FrontendEdges Edges, IReadOnlyList<ArchitectureCycle> Cycles);
