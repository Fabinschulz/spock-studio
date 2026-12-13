using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Core.Text;

namespace Mariliz.Application.Pipeline;

/// <summary>
/// Liga as leituras dos anexos à tarefa do ciclo que tem a mesma chave: o artefato <c>attachment_insight</c> leva um hash do conjunto de leituras do
/// ticket e as contagens, nunca o texto, a imagem nem a leitura. Um artefato por tipo vale por passo (o novo substitui o anterior), então o hash cobre
/// todas as leituras prontas do ticket, e não só a última. Sem tarefa aberta para a chave, nada é registrado (a leitura continua guardada com o
/// ticket). Não mexe nos passos.
/// </summary>
public sealed class PipelineInsightArtifacts(IPipelineStore store, IAttachmentInsightStore insights, PipelineAttachments attachments) : IInsightArtifactSink
{
    public void Registered(string projectId, string key, AttachmentInsight insight)
    {
        PipelineTask? task;
        try
        {
            task = store.List(projectId).FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase)
                || item.Keys.Contains(key, StringComparer.OrdinalIgnoreCase));
        }
        catch (EngineException)
        {
            return;
        }
        if (task is null) return;

        var ready = insights.Read(projectId, key).Where(item => item.Status == InsightStatuses.Ready).ToList();
        if (ready.Count == 0) return;
        var hash = Hashing.Sha256(string.Join('|', ready.Select(AttachmentInsightService.ArtifactHash).Order(StringComparer.Ordinal)));
        var facts = new Dictionary<string, string>
        {
            ["readings"] = ready.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["text"] = ready.Count(item => item.Kind == InsightKinds.Text).ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["vision"] = ready.Count(item => item.Kind == InsightKinds.Vision).ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
        try
        {
            attachments.Attach(projectId, task.TaskId, AuxiliaryArtifactKinds.AttachmentInsight, hash, $"insights-{hash[..12]}", facts, PipelineActors.Engine);
        }
        catch (EngineException)
        {
            // O registro no ciclo é um extra: a leitura já está gravada, e um passo dispensado ou um limite do ciclo não a desfaz.
        }
    }
}
