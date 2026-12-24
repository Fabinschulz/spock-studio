using Mariliz.Application.Analysis.Parity;

namespace Mariliz.Application.Ports;

// As declarações ficam fora do espaço de comparação do par: o espaço é refeito do zero quando a revisão do grafo de um lado muda, e a decisão
// da pessoa não pode ir junto. Também ficam fora da pasta de qualquer projeto, como o par.
public interface IParityDeclarationStore
{
    // Na ordem de gravação.
    IReadOnlyList<ParityDeclaration> List(string pairId);

    // Só acrescenta: um id que já está guardado é recusado, e nenhuma declaração anterior é tocada.
    void Add(ParityDeclaration declaration);

    void RemoveAll(string pairId);
}
