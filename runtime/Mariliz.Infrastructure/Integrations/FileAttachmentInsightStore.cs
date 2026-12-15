using System.Text.Json;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;

namespace Mariliz.Infrastructure.Integrations;

// <dados do Spock>/attachments/<projeto>/<CHAVE>/insights.json, ao lado dos anexos do ticket: uma pasta por projeto e por ticket, então uma leitura
// nunca atravessa projetos. Uma gravação por vez dentro do processo; entre processos (o app e o motor de uma IDE) a troca do arquivo é atômica.
public sealed class FileAttachmentInsightStore(string dataRoot) : IAttachmentInsightStore
{
    public const string FileName = "insights.json";

    private static readonly object Gate = new();
    private readonly FileAttachmentStorage _folders = new(dataRoot);

    private sealed record InsightFile(List<AttachmentInsight> Insights);

    public IReadOnlyList<AttachmentInsight> Read(string projectId, string key)
    {
        lock (Gate) return Load(projectId, key);
    }

    public void Upsert(string projectId, string key, AttachmentInsight insight)
    {
        lock (Gate)
        {
            var all = Load(projectId, key).Where(item => !(item.AttachmentId == insight.AttachmentId && item.Kind == insight.Kind)).ToList();
            all.Add(insight);
            AtomicFile.Write(Path(projectId, key), JsonSerializer.Serialize(new InsightFile(all), IntegrationJson.Options));
        }
    }

    // O arquivo ao lado dos anexos pode ser editado à mão: uma leitura de outro projeto ou de outra chave não vale aqui.
    private List<AttachmentInsight> Load(string projectId, string key)
    {
        var file = AtomicFile.ReadJson<InsightFile>(Path(projectId, key), IntegrationJson.Options, document => document.Insights is not null);
        return file is null
            ? []
            : file.Insights.Where(item => item.ProjectId == projectId && string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private string Path(string projectId, string key) => System.IO.Path.Combine(_folders.Folder(projectId, key), FileName);
}
