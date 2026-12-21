using Mariliz.Application.Context;

namespace Mariliz.Application.Analysis;

/// <summary>
/// O que o índice respondeu para a análise: o grafo de módulos (um por projeto .NET e por pacote) e, para cada pacote de frontend com features, o grafo das pastas
/// de feature. <paramref name="Folders"/> é indexado pela raiz do pacote; pacote que o motor não respondeu fica de fora e a análise dele cai na leitura textual.
/// </summary>
internal sealed record ArchitectureMapView(BoundaryMap Modules, IReadOnlyDictionary<string, BoundaryMap> Folders)
{
    internal int? GraphRevision => Modules.GraphRevision;
}
