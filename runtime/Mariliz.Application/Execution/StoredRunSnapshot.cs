using System.Text.Json.Nodes;
using Mariliz.Application.Workflows;

namespace Mariliz.Application.Execution;

// O retrato de uma execução que o motor atual não tem em memória (o app foi reiniciado): sai só do que ficou em disco, o
// diário e o histórico de eventos. O resultado completo só existe enquanto a execução está na memória.
internal static class StoredRunSnapshot
{
    private const int DefaultEvents = 100;

    public static JsonObject Of(RunJournal journal, IReadOnlyList<JsonObject> stored, int? sinceSeq)
    {
        var events = stored
            .Where(e => e["seq"] is JsonValue seq && seq.TryGetValue<int>(out _))
            .OrderBy(e => e["seq"]!.GetValue<int>())
            .ToList();
        var lastSeq = events.Count == 0 ? -1 : events[^1]["seq"]!.GetValue<int>();
        var firstSeq = events.Count == 0 ? 0 : events[0]["seq"]!.GetValue<int>();
        var shown = sinceSeq is { } since
            ? events.Where(e => e["seq"]!.GetValue<int>() > since)
            : events.TakeLast(DefaultEvents);

        return new JsonObject
        {
            ["runId"] = journal.RunId,
            ["projectId"] = journal.ProjectId,
            ["kind"] = journal.Kind,
            ["state"] = StateOf(journal),
            ["lastSeq"] = lastSeq,
            ["firstSeq"] = firstSeq,
            ["events"] = new JsonArray(shown.Select(e => (JsonNode)e.DeepClone()).ToArray()),
            ["result"] = journal.Kind == WorkflowService.Kind ? ResultOf(journal, events) : null
        };
    }

    // Nenhum processo toca a execução: uma que ficou "andando" no diário não vai mais terminar sozinha, e a tela que a acompanhasse esperaria para sempre.
    private static string StateOf(RunJournal journal) =>
        journal.State is RunStates.Running or RunStates.Validating ? RunStates.RequiresIntervention : journal.State;

    // Resumo, texto dos trechos e impacto não são gravados em disco; o que o diário e os eventos sabem entra (inclusive as dependências do impacto), e a tela diz o resto.
    private static JsonObject ResultOf(RunJournal journal, IReadOnlyList<JsonObject> events)
    {
        var evidence = Evidence(events);
        var result = new JsonObject
        {
            ["kind"] = WorkflowService.Kind,
            ["summary"] = "",
            ["evidence"] = evidence,
            ["limitations"] = new JsonArray()
        };
        // O diário vem do disco: o grafo passa de novo pela conferência, contra as evidências que os eventos guardaram.
        if (Workflows.WorkflowResult.TryDependencyGraph(journal.DependencyGraph, Workflows.WorkflowResult.CitedPaths(evidence), out var graph))
            result["dependencyGraph"] = graph;
        if (!string.IsNullOrWhiteSpace(journal.Error))
            result["error"] = new JsonObject { ["code"] = journal.Error, ["message"] = FailureText(journal.Error) };
        if (journal.Actions.Count > 0) result["actions"] = ActionGovernance.ForResult(journal.Actions);
        if (journal.ModelUsage is { } usage)
            result["usage"] = new JsonObject { ["modelCalls"] = usage.Calls, ["inputTokens"] = usage.InputTokens, ["outputTokens"] = usage.OutputTokens };
        return result;
    }

    private static JsonArray Evidence(IReadOnlyList<JsonObject> events)
    {
        var evidence = new JsonArray();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var evt in events)
        {
            if (evt["type"]?.GetValue<string>() != "context.retrieved" || evt["data"] is not JsonObject data) continue;
            if (!Workflows.WorkflowResult.TryEvidence(data, out var item) || !seen.Add(item["chunkId"]!.GetValue<string>())) continue;
            item["excerpt"] = "";
            evidence.Add(item);
        }
        return evidence;
    }

    // O diário guarda só o código; a mensagem completa também não ficou em disco.
    private static string FailureText(string code) => code switch
    {
        Workflows.WorkflowRecovery.EngineRestarted => "O motor foi reiniciado enquanto a execução estava em andamento.",
        _ => "A execução falhou. O detalhe não ficou guardado depois de o app ser reiniciado."
    };
}
