using System.Text.Json;
using Mariliz.Application.Context;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure;

// Um arquivo por busca em <dados>/projects/<id>/search-executions, no mesmo desenho das entregas de contexto: vários processos gravam aqui (o
// aplicativo, o servidor MCP de cada IDE, o hook), cada um o próprio arquivo. A preferência do projeto fica na mesma pasta, com outro nome.
public sealed class FileSearchExecutionStore(string dataRoot) : ISearchExecutionStore
{
    private const string Pattern = SearchExecutionIds.Prefix + "*.json";
    private const string PreferencesFile = "preferences.json";

    public void Append(SearchExecutionRecord record)
    {
        if (!SearchExecutionIds.IsValid(record.Id)) throw new InvalidOperationException("Id de busca inválido.");
        AtomicFile.Write(PathOf(record.ProjectId, record.Id), JsonSerializer.Serialize(record, IntegrationJson.Options));
    }

    public IReadOnlyList<SearchExecutionRecord> List(string projectId, int? limit = null)
    {
        var records = new List<SearchExecutionRecord>();
        foreach (var id in ListIds(projectId))
        {
            if (limit is { } max && records.Count >= max) break;
            if (Read(projectId, id) is { } record) records.Add(record);
        }
        return records;
    }

    public SearchExecutionRecord? Find(string projectId, string executionId) =>
        SearchExecutionIds.IsValid(executionId) ? Read(projectId, executionId) : null;

    public IReadOnlyList<string> ListIds(string projectId)
    {
        var folder = FolderOf(projectId);
        if (!Directory.Exists(folder)) return [];
        return [.. Directory.EnumerateFiles(folder, Pattern).Select(file => Path.GetFileNameWithoutExtension(file)).Where(SearchExecutionIds.IsValid)
            .OrderDescending(StringComparer.Ordinal)];
    }

    public IReadOnlyList<string> Projects()
    {
        var projects = Path.Combine(dataRoot, "projects");
        if (!Directory.Exists(projects)) return [];
        return [.. Directory.EnumerateDirectories(projects).Select(folder => Path.GetFileName(folder)).Where(Ids.IsProjectId)
            .Where(id => Directory.Exists(FolderOf(id))).Order(StringComparer.Ordinal)];
    }

    public bool Delete(string projectId, string executionId)
    {
        if (!SearchExecutionIds.IsValid(executionId)) return false;
        var path = PathOf(projectId, executionId);
        if (!File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }

    // Sem arquivo, ou com um arquivo que não se lê, vale o padrão: a preferência nunca impede a busca.
    public SearchExecutionPreferences ReadPreferences(string projectId)
    {
        try
        {
            return AtomicFile.ReadJson<SearchExecutionPreferences>(Path.Combine(FolderOf(projectId), PreferencesFile), IntegrationJson.Options) ?? new();
        }
        catch (IOException)
        {
            return new();
        }
    }

    public void WritePreferences(string projectId, SearchExecutionPreferences preferences) =>
        AtomicFile.Write(Path.Combine(FolderOf(projectId), PreferencesFile), JsonSerializer.Serialize(preferences, IntegrationJson.Options));

    // Um arquivo travado por quem ainda o grava não esconde os outros: a busca volta na próxima leitura.
    private SearchExecutionRecord? Read(string projectId, string id)
    {
        try
        {
            return AtomicFile.ReadJson<SearchExecutionRecord>(PathOf(projectId, id), IntegrationJson.Options,
                record => record.Id == id && record.ProjectId == projectId && record.Results is not null && record.Stacks is not null
                    && record.Origin is not null && record.Outcome is not null);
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
        return Path.Combine(dataRoot, "projects", projectId, "search-executions");
    }

    private string PathOf(string projectId, string id) => Path.Combine(FolderOf(projectId), id + ".json");
}
