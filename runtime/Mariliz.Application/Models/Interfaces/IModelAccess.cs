namespace Mariliz.Application.Models;

public interface IModelAccess
{
    bool Configured { get; }

    // O endereço só existe em 127.0.0.1. O teto vem da finalidade, configurado pela pessoa, não de quem abre a execução.
    ModelGrant Open(string executionId, string purpose);

    // Fechar duas vezes devolve o mesmo total.
    ModelUsage Close(string executionId);

    // Fonte da verdade sobre o que o modelo viu.
    IReadOnlyList<ModelCallRecord> Calls(string executionId);
}
