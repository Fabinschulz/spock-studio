using System.Text.Json;
using Mariliz.Application.Context;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure;

// Uma medição do gabarito por arquivo, na pasta de dados do projeto: ao lado do histórico de buscas, nunca no repositório.
public sealed class FileSearchEvalStore(string dataRoot) : ISearchEvalStore
{
    private const string Pattern = SearchEvalRunIds.Prefix + "*.json";

    public void Append(SearchEvalRun run)
    {
        if (!SearchEvalRunIds.IsValid(run.Id)) throw new InvalidOperationException("Id de medição inválido.");
        AtomicFile.Write(PathOf(run.ProjectId, run.Id), JsonSerializer.Serialize(run, IntegrationJson.Options));
    }

    public IReadOnlyList<SearchEvalRun> List(string projectId) => [.. ListIds(projectId).Select(id => Read(projectId, id)).OfType<SearchEvalRun>()];

    public SearchEvalRun? Find(string projectId, string runId) => SearchEvalRunIds.IsValid(runId) ? Read(projectId, runId) : null;

    public IReadOnlyList<string> ListIds(string projectId)
    {
        var folder = FolderOf(projectId);
        if (!Directory.Exists(folder)) return [];
        return [.. Directory.EnumerateFiles(folder, Pattern).Select(file => Path.GetFileNameWithoutExtension(file)).Where(SearchEvalRunIds.IsValid)
            .OrderDescending(StringComparer.Ordinal)];
    }

    public bool Delete(string projectId, string runId)
    {
        if (!SearchEvalRunIds.IsValid(runId)) return false;
        var path = PathOf(projectId, runId);
        if (!File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }

    // Um arquivo que não se lê não esconde os outros.
    private SearchEvalRun? Read(string projectId, string id)
    {
        try
        {
            return AtomicFile.ReadJson<SearchEvalRun>(PathOf(projectId, id), IntegrationJson.Options,
                run => run.Id == id && run.ProjectId == projectId && run.Summary?.At is not null && run.Questions is not null && run.Stacks is not null
                    && run.DatasetHash is not null && run.Questions.All(question => question.Expect is not null && question.Documents is not null
                        && question.At is not null && question.Leaks is not null));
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
        return Path.Combine(dataRoot, "projects", projectId, "search-evals");
    }

    private string PathOf(string projectId, string id) => Path.Combine(FolderOf(projectId), id + ".json");
}
