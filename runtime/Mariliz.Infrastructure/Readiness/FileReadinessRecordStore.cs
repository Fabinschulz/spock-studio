using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Application.Readiness;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure.Readiness;

/// <summary>
/// Um arquivo pequeno por tarefa (<c>projects/&lt;id&gt;/readiness/&lt;CHAVE&gt;/record.json</c>) com o que a prontidão sabe de fora das rodadas: onde está a spec e o que já
/// foi dito ao ticket. Não guarda histórico: se for apagado, a tela mostra "ainda não registrado" e a próxima gravação o recria.
/// </summary>
public sealed partial class FileReadinessRecordStore(string dataRoot) : IReadinessRecordStore
{
    private static readonly ConcurrentDictionary<string, object> Gates = new(StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9_.-]{0,63}\z")]
    private static partial Regex KeyPattern();

    public ReadinessRecord Read(string projectId, string taskKey) =>
        AtomicFile.ReadJson<ReadinessRecord>(PathOf(projectId, taskKey), IntegrationJson.Options, record => record.Comments is not null) ?? ReadinessRecord.Empty;

    public void Update(string projectId, string taskKey, Func<ReadinessRecord, ReadinessRecord> change)
    {
        var path = PathOf(projectId, taskKey);
        lock (Gates.GetOrAdd(Path.GetFullPath(path), _ => new object()))
            AtomicFile.Write(path, JsonSerializer.Serialize(change(Read(projectId, taskKey)), IntegrationJson.Options));
    }

    private string PathOf(string projectId, string taskKey)
    {
        if (!Ids.IsProjectId(projectId)) throw new InvalidOperationException("Id de projeto inválido.");
        if (!KeyPattern().IsMatch(taskKey)) throw new InvalidOperationException("Chave de tarefa inválida.");
        return Path.Combine(dataRoot, "projects", projectId, "readiness", taskKey.ToUpperInvariant(), "record.json");
    }
}
