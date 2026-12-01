namespace Mariliz.Application.Integrations;

// Quanto de uma fonte sai do Spock para a IDE. Cada nível inclui o anterior. Os próximos (títulos e estados dos itens, depois
// descrição e critérios) só entram junto com o código que os entrega, para a política nunca prometer o que nada lê.
public enum IdeLevel
{
    /// <summary>Nada da fonte chega à IDE: nem números, nem datas, nem que ela existe.</summary>
    None,

    /// <summary>Números, estados e datas calculados pelo motor. Nenhum título, descrição ou nome de item.</summary>
    Summary
}
