using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Context;

/// <summary>
/// A medição da busca contra o gabarito que o time mantém no repositório do projeto (docs/search-intelligence/METRICAS.md §2.5). Cada pergunta é uma
/// busca pelo mesmo caminho de search_project, sem entrar no histórico de buscas. Sem gabarito válido, sem índice ou com uma busca que falha não há
/// número: nada é gravado.
/// </summary>
/// <param name="stacks">As stacks do perfil do projeto, as mesmas que search_project usa no filtro.</param>
public sealed class SearchEvalService(
    WorkspaceAuthorizer workspace, IProjectFilesFactory files, ProjectIndexSearch search, ISearchEvalStore store, IClock clock,
    Func<string, IReadOnlyList<string>> stacks, IKnowledgeRefreshStore? index = null)
{
    private readonly ConcurrentDictionary<string, byte> _running = new(StringComparer.Ordinal);

    public SearchEvalDataset Dataset(string projectId) => SearchEvalDatasetReader.Read(files.Open(workspace.RequireRoot(projectId)));

    public async Task<SearchEvalRun> RunAsync(string projectId, CancellationToken ct)
    {
        var dataset = Dataset(projectId);
        if (dataset.State == SearchEvalDatasetStates.Missing)
            throw new EngineException("SEARCH_EVALS_DATASET_MISSING", $"O projeto não tem gabarito da busca em {dataset.Path}.");
        if (dataset.State != SearchEvalDatasetStates.Valid)
            throw new EngineException("SEARCH_EVALS_DATASET_INVALID", $"O gabarito em {dataset.Path} tem {dataset.ProblemsTotal} problema(s); corrija antes de medir.");
        if (!_running.TryAdd(projectId, 0)) throw new EngineException("SEARCH_EVALS_RUNNING", "Já há uma medição em andamento neste projeto.");
        try
        {
            var started = Stopwatch.GetTimestamp();
            var generation = Generation(projectId);
            var filter = stacks(projectId);
            var questions = new List<SearchEvalQuestion>();
            foreach (var item in dataset.Cases)
            {
                var found = await search.ProbeAsync(workspace, projectId, item.Question, SearchEvalMetrics.Limit, filter, ct);
                if (!found.Indexed) throw new EngineException("SEARCH_EVALS_NOT_INDEXED", "O projeto ainda não tem índice: atualize o índice antes de medir.");
                var documents = found.Delivered.Select(hit => hit.Path).Distinct(StringComparer.Ordinal).ToList();
                questions.Add(SearchEvalMetrics.Measure(item, documents, found.Found, found.Withheld));
            }
            // Um índice que muda no meio mistura duas medições: o número não seria de nenhum dos dois.
            if (Generation(projectId) != generation)
                throw new EngineException("SEARCH_EVALS_INDEX_CHANGED", "O índice mudou durante a medição. Meça de novo.");

            var now = clock.UtcNow;
            var run = new SearchEvalRun(SearchEvalRunIds.New(now), now, projectId, dataset.Path, dataset.Hash!, dataset.ProjectName, generation,
                SearchEvalMetrics.Limit, [.. filter], Math.Round(Stopwatch.GetElapsedTime(started).TotalMilliseconds, 3),
                SearchEvalMetrics.Summarize(questions), questions);
            store.Append(run);
            foreach (var old in store.ListIds(projectId).Skip(SearchEvalMetrics.Keep)) store.Delete(projectId, old);
            return run;
        }
        finally
        {
            _running.TryRemove(projectId, out _);
        }
    }

    public IReadOnlyList<SearchEvalRun> List(string projectId)
    {
        Authorize(projectId);
        return store.List(projectId);
    }

    public SearchEvalRun Get(string projectId, string runId)
    {
        Authorize(projectId);
        if (!SearchEvalRunIds.IsValid(runId)) throw new ParamException("O id da medição não tem o formato esperado.");
        return store.Find(projectId, runId) ?? throw new EngineException("SEARCH_EVAL_RUN_NOT_FOUND", "Não há medição com esse id neste projeto.");
    }

    public int Clear(string projectId)
    {
        Authorize(projectId);
        return store.ListIds(projectId).Count(id => store.Delete(projectId, id));
    }

    private string? Generation(string projectId) => index is null ? null : ContextEngine.IndexGeneration(index.Read(projectId));

    private void Authorize(string projectId)
    {
        if (!workspace.IsAuthorized(projectId)) throw EngineErrors.ProjectNotAuthorized();
    }

    public static JsonObject DatasetJson(SearchEvalDataset dataset) => new()
    {
        ["path"] = dataset.Path,
        ["state"] = dataset.State,
        ["hash"] = dataset.Hash,
        ["projectName"] = dataset.ProjectName,
        ["questions"] = dataset.Cases.Count,
        ["cases"] = IntegrationJson.Node(dataset.Cases),
        ["problems"] = IntegrationJson.Node(dataset.Problems),
        ["problemsTotal"] = dataset.ProblemsTotal,
        ["limits"] = new JsonObject
        {
            ["questions"] = SearchEvalDatasetReader.MaxQuestions,
            ["questionLength"] = SearchEvalDatasetReader.MaxQuestion,
            ["bytes"] = SearchEvalDatasetReader.MaxBytes
        },
        ["schema"] = SearchEvalDatasetReader.Schema,
        ["types"] = IntegrationJson.Node(SearchEvalDatasetReader.Types)
    };

    /// <summary>A linha da lista: tudo menos as perguntas.</summary>
    public static JsonObject ToSummaryJson(SearchEvalRun run)
    {
        var json = ToJson(run);
        json.Remove("questions");
        return json;
    }

    public static JsonObject ToJson(SearchEvalRun run)
    {
        var json = IntegrationJson.Node(run)!.AsObject();
        json["measuredAt"] = run.MeasuredAt.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        json["ks"] = IntegrationJson.Node(SearchEvalMetrics.Ks);
        json["leakDepth"] = SearchEvalMetrics.LeakDepth;
        return json;
    }
}
