using Mariliz.Application.Analysis.Parity;

namespace Mariliz.Application.Ports;

// O vínculo da observação fica no motor, fora da pasta de qualquer projeto e fora do espaço de comparação, como a declaração da pessoa: refazer
// o espaço não o apaga. Ele não guarda resultado de cenário: o resultado mora na avaliação do sistema de cada lado.
public interface IParityObservationStore
{
    // Na ordem de gravação.
    IReadOnlyList<ParityObservation> List(string pairId);

    // Só acrescenta: um id que já está guardado é recusado, e nenhum vínculo anterior é tocado.
    void Add(ParityObservation observation);

    void RemoveAll(string pairId);
}
