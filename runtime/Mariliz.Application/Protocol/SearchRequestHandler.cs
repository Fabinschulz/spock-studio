using System.Text.Json.Nodes;
using Mariliz.Application.Context;

namespace Mariliz.Application.Protocol;

internal sealed class SearchRequestHandler(SearchExecutionReader executions) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Search;

    public Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => Task.FromResult(method switch
    {
        ProtocolMethods.SearchExecutionsList => new JsonObject
        {
            ["executions"] = new JsonArray(executions.List(p.Str("projectId"), p.OptionalInt("limit"))
                .Select(record => (JsonNode)SearchExecutionReader.ToSummaryJson(record)).ToArray())
        },
        ProtocolMethods.SearchExecutionsGet => new JsonObject
        {
            ["execution"] = SearchExecutionReader.ToJson(executions.Get(p.Str("projectId"), p.Str("executionId")))
        },
        ProtocolMethods.SearchExecutionsSummary => new JsonObject { ["summary"] = executions.Summary(p.Str("projectId"), Offset(p)) },
        ProtocolMethods.SearchExecutionsClear => new JsonObject { ["removed"] = executions.Clear(p.Str("projectId")) },
        ProtocolMethods.SearchPreferencesGet => SearchExecutionReader.PreferencesJson(executions.Preferences(p.Str("projectId"))),
        ProtocolMethods.SearchPreferencesSet => SearchExecutionReader.PreferencesJson(
            executions.SetPreferences(p.Str("projectId"), p.OptionalFlag("keepQueryText") ?? throw new ParamException("'keepQueryText' é obrigatório."))),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    });

    // O fuso pode ser negativo, e OptionalInt só aceita a partir de -1.
    private static int Offset(RequestParams p)
    {
        if (p.Values?["utcOffsetMinutes"] is not { } node) return 0;
        return node is JsonValue value && value.TryGetValue<int>(out var minutes)
            ? minutes
            : throw new ParamException("'utcOffsetMinutes' precisa ser um inteiro.");
    }
}
