namespace Mariliz.Application.Analysis;

// Fica na pasta de dados do Spock, não no projeto: o agente que escreve o plano não pode aprovar os próprios passos.
public interface IModernizationApprovalStore
{
    IReadOnlyList<ModernizationApproval> List(string projectId);

    // Guarda a última decisão de cada passo.
    void Save(string projectId, ModernizationApproval approval);
}
