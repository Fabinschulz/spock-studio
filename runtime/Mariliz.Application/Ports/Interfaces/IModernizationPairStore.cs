using Mariliz.Application.Analysis.Parity;

namespace Mariliz.Application.Ports;

// Os pares ficam num lugar só, fora da pasta de qualquer projeto: um par é de dois projetos e não é conhecimento de nenhum deles.
public interface IModernizationPairStore
{
    IReadOnlyList<ModernizationPair> List();

    void Save(ModernizationPair pair);

    bool Remove(string pairId);
}
