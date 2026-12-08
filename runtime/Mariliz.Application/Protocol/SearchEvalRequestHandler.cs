using System.Text.Json.Nodes;
using Mariliz.Application.Context;

namespace Mariliz.Application.Protocol;

internal sealed class SearchEvalRequestHandler(SearchEvalService evals) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.SearchEvals;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.SearchEvalsDataset => new JsonObject { ["dataset"] = SearchEvalService.DatasetJson(evals.Dataset(p.Str("projectId"))) },
        ProtocolMethods.SearchEvalsRun => new JsonObject { ["run"] = SearchEvalService.ToJson(await evals.RunAsync(p.Str("projectId"), ct)) },
        ProtocolMethods.SearchEvalsRunsList => new JsonObject
        {
            ["runs"] = new JsonArray(evals.List(p.Str("projectId")).Select(run => (JsonNode)SearchEvalService.ToSummaryJson(run)).ToArray()),
            ["retention"] = SearchEvalMetrics.Keep
        },
        ProtocolMethods.SearchEvalsRunsGet => new JsonObject { ["run"] = SearchEvalService.ToJson(evals.Get(p.Str("projectId"), p.Str("runId"))) },
        ProtocolMethods.SearchEvalsClear => new JsonObject { ["removed"] = evals.Clear(p.Str("projectId")) },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };
}
