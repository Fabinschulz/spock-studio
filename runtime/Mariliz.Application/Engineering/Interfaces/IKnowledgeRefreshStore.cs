namespace Mariliz.Application.Engineering;

public interface IKnowledgeRefreshStore
{
    // Nulo quando o projeto nunca foi atualizado ou o índice dele não existe mais: nos dois casos vale atualizar de novo.
    KnowledgeRefreshState? Read(string projectId);

    void Write(string projectId, KnowledgeRefreshState state);
}
