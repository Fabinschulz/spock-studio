namespace Mariliz.Application.Integrations;

// Onde ficam as leituras: na pasta de dados do Spock, ao lado dos anexos do ticket, por projeto e por ticket. Nunca entre projetos.
public interface IAttachmentInsightStore
{
    /// <summary>As leituras gravadas do ticket, uma por anexo e tipo. Um registro ilegível vai para quarentena e conta como vazio.</summary>
    IReadOnlyList<AttachmentInsight> Read(string projectId, string key);

    /// <summary>Troca a leitura do mesmo anexo e tipo (ou a acrescenta). Grava por arquivo temporário e troca, com trava: duas gravações simultâneas não se perdem.</summary>
    void Upsert(string projectId, string key, AttachmentInsight insight);
}
