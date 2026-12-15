using System.Text.Json;
using Mariliz.Application.Context;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure;

// Um arquivo por entrega em <dados>/projects/<id>/context-deliveries. Vários processos gravam aqui (o aplicativo, o servidor MCP de cada IDE,
// o hook de sessão): cada um escreve o próprio arquivo e ninguém reescreve o de outro, então não há disputa por um arquivo só.
public sealed class FileContextDeliveryStore(string dataRoot) : IContextDeliveryStore
{
    private const string Pattern = ContextDeliveryIds.Prefix + "*.json";

    public void Append(ContextDeliveryRecord record)
    {
        if (!ContextDeliveryIds.IsValid(record.Id)) throw new InvalidOperationException("Id de entrega de contexto inválido.");
        AtomicFile.Write(PathOf(record.ProjectId, record.Id), JsonSerializer.Serialize(record, IntegrationJson.Options));
    }

    public IReadOnlyList<ContextDeliveryRecord> List(string projectId, int? limit = null)
    {
        var records = new List<ContextDeliveryRecord>();
        foreach (var id in ListIds(projectId))
        {
            if (limit is { } max && records.Count >= max) break;
            if (Read(projectId, id) is { } record) records.Add(record);
        }
        return records;
    }

    public ContextDeliveryRecord? Find(string projectId, string deliveryId) =>
        ContextDeliveryIds.IsValid(deliveryId) ? Read(projectId, deliveryId) : null;

    public IReadOnlyList<string> ListIds(string projectId)
    {
        var folder = FolderOf(projectId);
        if (!Directory.Exists(folder)) return [];
        return [.. Directory.EnumerateFiles(folder, Pattern).Select(file => Path.GetFileNameWithoutExtension(file)).Where(ContextDeliveryIds.IsValid)
            .OrderDescending(StringComparer.Ordinal)];
    }

    public IReadOnlyList<string> Projects()
    {
        var projects = Path.Combine(dataRoot, "projects");
        if (!Directory.Exists(projects)) return [];
        return [.. Directory.EnumerateDirectories(projects).Select(folder => Path.GetFileName(folder)).Where(Ids.IsProjectId)
            .Where(id => Directory.Exists(FolderOf(id))).Order(StringComparer.Ordinal)];
    }

    public bool Delete(string projectId, string deliveryId)
    {
        if (!ContextDeliveryIds.IsValid(deliveryId)) return false;
        var path = PathOf(projectId, deliveryId);
        if (!File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }

    // Um arquivo travado por quem ainda o grava não esconde os outros: a entrega volta na próxima leitura.
    private ContextDeliveryRecord? Read(string projectId, string id)
    {
        try
        {
            return AtomicFile.ReadJson<ContextDeliveryRecord>(PathOf(projectId, id), IntegrationJson.Options,
                record => record.Id == id && record.ProjectId == projectId && record.Sources is not null && record.Destination is not null);
        }
        catch (IOException)
        {
            return null;
        }
    }

    private string FolderOf(string projectId)
    {
        // O id vira nome de pasta: só o formato exato de um id de projeto passa.
        if (!Ids.IsProjectId(projectId)) throw new InvalidOperationException("Id de projeto inválido.");
        return Path.Combine(dataRoot, "projects", projectId, "context-deliveries");
    }

    private string PathOf(string projectId, string id) => Path.Combine(FolderOf(projectId), id + ".json");
}
