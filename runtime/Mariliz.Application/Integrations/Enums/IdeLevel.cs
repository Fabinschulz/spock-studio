namespace Mariliz.Application.Integrations;

// Quanto de uma fonte sai do Spock para a IDE. Cada nível inclui o anterior. Critérios de aceite não têm nível próprio: o Jira não
// tem campo padrão para eles, e quem os escreve na descrição os entrega com ela, no nível Full.
public enum IdeLevel
{
    /// <summary>Nada da fonte chega à IDE: nem números, nem datas, nem que ela existe.</summary>
    None,

    /// <summary>Números, estados e datas calculados pelo motor. Nenhum título, descrição ou nome de item.</summary>
    Summary,

    /// <summary>Mais, do item que a IDE pedir pelo id: título, tipo, situação, prioridade, rótulos, prazo, marcos e bloqueios. Sem descrição.</summary>
    Items,

    /// <summary>Mais a descrição do item, como texto de terceiros, marcada como não confiável.</summary>
    Full
}
