namespace Mariliz.Application.Integrations;

/// <summary>Quem recebe a notícia de uma leitura gravada: o ciclo da tarefa a registra como artefato (tipo e hash, nunca o conteúdo).</summary>
public interface IInsightArtifactSink
{
    void Registered(string projectId, string key, AttachmentInsight insight);
}
