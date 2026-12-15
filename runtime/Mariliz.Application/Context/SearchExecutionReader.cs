using System.Globalization;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Context;

/// <summary>
/// A leitura do registro de buscas, para a área Busca da tela Conhecimento: a lista, uma busca com o rastro e os números do que está guardado.
/// Todo número daqui é "das buscas guardadas" (<see cref="SearchExecutionRetention.Keep"/> por projeto), nunca de toda a história do projeto.
/// </summary>
public sealed class SearchExecutionReader(WorkspaceAuthorizer workspace, ISearchExecutionStore store)
{
    public const int DefaultLimit = 20;
    // Tudo o que a retenção guarda, num pedido só: a tela filtra e pagina por cima da lista inteira.
    public const int MaxLimit = SearchExecutionRetention.Keep;

    // De UTC-14 a UTC+14: o que existe de fuso.
    public const int MaxOffsetMinutes = 14 * 60;

    public IReadOnlyList<SearchExecutionRecord> List(string projectId, int? limit)
    {
        Authorize(projectId);
        var count = limit ?? DefaultLimit;
        if (count is < 1 or > MaxLimit) throw new ParamException($"'limit' vai de 1 a {MaxLimit}.");
        return store.List(projectId, count);
    }

    public SearchExecutionRecord Get(string projectId, string executionId)
    {
        Authorize(projectId);
        if (!SearchExecutionIds.IsValid(executionId)) throw new ParamException("O id da busca não tem o formato esperado.");
        return store.Find(projectId, executionId) ?? throw new EngineException("SEARCH_EXECUTION_NOT_FOUND", "Não há busca com esse id neste projeto.");
    }

    /// <param name="offsetMinutes">O fuso de quem lê, em minutos a leste de UTC: é por ele que as buscas se agrupam por dia.</param>
    public JsonObject Summary(string projectId, int offsetMinutes)
    {
        Authorize(projectId);
        if (offsetMinutes is < -MaxOffsetMinutes or > MaxOffsetMinutes) throw new ParamException("'utcOffsetMinutes' vai de -840 a 840.");
        var records = store.List(projectId);
        var searched = records.Where(record => SearchOutcomes.Searched(record.Outcome)).ToList();
        var offset = TimeSpan.FromMinutes(offsetMinutes);
        return new JsonObject
        {
            ["executions"] = records.Count,
            ["retention"] = SearchExecutionRetention.Keep,
            ["since"] = records.Count == 0 ? null : Stamp(records[^1].ExecutedAt),
            ["until"] = records.Count == 0 ? null : Stamp(records[0].ExecutedAt),
            ["outcomes"] = new JsonObject
            {
                [SearchOutcomes.Delivered] = Count(records, SearchOutcomes.Delivered),
                [SearchOutcomes.Empty] = Count(records, SearchOutcomes.Empty),
                [SearchOutcomes.Withheld] = Count(records, SearchOutcomes.Withheld),
                [SearchOutcomes.NotIndexed] = Count(records, SearchOutcomes.NotIndexed),
                [SearchOutcomes.Failed] = Count(records, SearchOutcomes.Failed)
            },
            ["origins"] = new JsonArray(records.GroupBy(record => record.Origin, StringComparer.Ordinal)
                .OrderByDescending(group => group.Count()).ThenBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => (JsonNode)new JsonObject { ["origin"] = group.Key, ["executions"] = group.Count() }).ToArray()),
            // Sem resultado: houve busca num índice e nenhum trecho chegou a quem pediu. A falha e o projeto sem índice ficam de fora da conta.
            ["noResult"] = new JsonObject
            {
                ["executions"] = searched.Count(record => record.Outcome != SearchOutcomes.Delivered),
                ["searched"] = searched.Count
            },
            ["durationMs"] = Durations(searched),
            ["chunks"] = new JsonObject
            {
                ["retrieved"] = searched.Sum(record => record.Retrieved),
                ["delivered"] = searched.Sum(record => record.Delivered),
                ["withheld"] = searched.Sum(record => record.Withheld)
            },
            ["days"] = new JsonArray(records.GroupBy(record => record.ExecutedAt.ToOffset(offset).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group =>
                {
                    var ran = group.Where(record => SearchOutcomes.Searched(record.Outcome)).ToList();
                    return (JsonNode)new JsonObject
                    {
                        ["day"] = group.Key,
                        ["executions"] = group.Count(),
                        ["noResult"] = ran.Count(record => record.Outcome != SearchOutcomes.Delivered),
                        ["failed"] = group.Count(record => record.Outcome == SearchOutcomes.Failed),
                        ["durationMs"] = Durations(ran)
                    };
                }).ToArray())
        };
    }

    public int Clear(string projectId)
    {
        Authorize(projectId);
        return store.ListIds(projectId).Count(id => store.Delete(projectId, id));
    }

    public SearchExecutionPreferences Preferences(string projectId)
    {
        Authorize(projectId);
        return store.ReadPreferences(projectId);
    }

    public SearchExecutionPreferences SetPreferences(string projectId, bool keepQueryText)
    {
        Authorize(projectId);
        var preferences = new SearchExecutionPreferences(keepQueryText);
        store.WritePreferences(projectId, preferences);
        return preferences;
    }

    private void Authorize(string projectId)
    {
        if (!workspace.IsAuthorized(projectId)) throw EngineErrors.ProjectNotAuthorized();
    }

    private static int Count(IReadOnlyList<SearchExecutionRecord> records, string outcome) => records.Count(record => record.Outcome == outcome);

    // Mediana: o valor do meio, ou a média dos dois do meio. Percentil 95: o menor valor que tem ao menos 95% da amostra até ele.
    private static JsonObject? Durations(IReadOnlyList<SearchExecutionRecord> records)
    {
        if (records.Count == 0) return null;
        var sorted = records.Select(record => record.DurationMs).Order().ToList();
        var middle = sorted.Count / 2;
        var median = sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
        var p95 = sorted[(int)Math.Ceiling(0.95 * sorted.Count) - 1];
        return new JsonObject { ["median"] = Math.Round(median, 3), ["p95"] = Math.Round(p95, 3), ["samples"] = sorted.Count };
    }

    public static JsonObject PreferencesJson(SearchExecutionPreferences preferences) => new() { ["keepQueryText"] = preferences.KeepQueryText };

    /// <summary>A linha da lista: tudo menos o rastro e os trechos.</summary>
    public static JsonObject ToSummaryJson(SearchExecutionRecord record) => new()
    {
        ["id"] = record.Id,
        ["executedAt"] = Stamp(record.ExecutedAt),
        ["origin"] = record.Origin,
        ["client"] = record.Client,
        ["query"] = record.Query,
        ["queryRedacted"] = record.QueryRedacted,
        ["queryHash"] = record.QueryHash,
        ["queryLength"] = record.QueryLength,
        ["termCount"] = record.TermCount,
        ["limit"] = record.Limit,
        ["stacks"] = new JsonArray(record.Stacks.Select(stack => (JsonNode)JsonValue.Create(stack)!).ToArray()),
        ["indexGeneration"] = record.IndexGeneration,
        ["outcome"] = record.Outcome,
        ["error"] = record.Error,
        ["durationMs"] = record.DurationMs,
        ["stages"] = record.Stages is null ? null : new JsonObject { ["runtimeMs"] = record.Stages.RuntimeMs, ["verificationMs"] = record.Stages.VerificationMs },
        ["retrieved"] = record.Retrieved,
        ["delivered"] = record.Delivered,
        ["withheld"] = record.Withheld
    };

    public static JsonObject ToJson(SearchExecutionRecord record)
    {
        var json = ToSummaryJson(record);
        json["results"] = new JsonArray(record.Results.Select(result => (JsonNode)new JsonObject
        {
            ["position"] = result.Position,
            ["kind"] = KindName(result.Kind),
            ["delivered"] = result.Delivered,
            ["path"] = result.Path,
            ["startLine"] = result.StartLine,
            ["heading"] = result.Heading,
            ["stale"] = result.Stale,
            ["staleVia"] = result.StaleVia
        }).ToArray());
        json["trace"] = record.Trace?.DeepClone();
        return json;
    }

    private static string KindName(IndexedHitKind kind)
    {
        var name = kind.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    private static string Stamp(DateTimeOffset value) => value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
}
