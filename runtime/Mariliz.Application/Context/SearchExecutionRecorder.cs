using System.Text.Json.Nodes;
using Mariliz.Application.Engineering;
using Mariliz.Application.Ports;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;

namespace Mariliz.Application.Context;

/// <summary>O que <see cref="ProjectIndexSearch"/> sabe de uma busca quando ela termina.</summary>
/// <param name="Runtime">Quanto do tempo foi a ida e a volta ao índice; nulo quando a busca falhou antes de responder.</param>
/// <param name="Trace">O rastro como o índice o devolveu.</param>
public sealed record SearchExecutionDraft(
    string ProjectId,
    SearchOrigin Origin,
    string Query,
    int Limit,
    IReadOnlyList<string> Stacks,
    string Outcome,
    string? Error,
    TimeSpan Duration,
    TimeSpan? Runtime,
    int Retrieved,
    int Withheld,
    IReadOnlyList<SearchExecutionResult> Results,
    JsonObject? Trace);

/// <summary>
/// Grava uma busca no registro do projeto. A consulta passa pela mesma remoção de segredos do contexto antes de ir para o disco, e o rastro perde o
/// que identifica um trecho retido. Gravar é um favor: se a pasta de dados falhar, a busca responde do mesmo jeito.
/// </summary>
public sealed class SearchExecutionRecorder(ISearchExecutionStore store, IClock clock, IKnowledgeRefreshStore? index = null)
{
    // O teto da consulta no índice (SEARCH_MAX_QUERY do Python): acima disso a busca já foi recusada.
    public const int MaxQuery = 300;
    public const int MaxClient = 80;
    public const string SecretMarker = "[segredo omitido]";

    public void Record(SearchExecutionDraft draft)
    {
        try
        {
            store.Append(Build(draft));
            SearchExecutionRetention.PruneIfNeeded(store, draft.ProjectId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // A pasta de dados não aceitou o registro agora: a busca já respondeu, e o histórico fica sem esta linha.
        }
    }

    private SearchExecutionRecord Build(SearchExecutionDraft draft)
    {
        var now = clock.UtcNow;
        var text = draft.Query.Length > MaxQuery ? draft.Query[..MaxQuery] : draft.Query;
        var redacted = SecretScanner.Redact(text, SecretMarker);
        var secret = !string.Equals(redacted, text, StringComparison.Ordinal);
        // Os termos saem da consulta: com segredo nela, ou com a guarda do texto desligada, eles também não vão para o disco.
        var keepText = store.ReadPreferences(draft.ProjectId).KeepQueryText;
        var delivered = draft.Results.Where(result => result.Delivered).ToList();
        var trace = draft.Trace is null
            ? null
            : SearchTraces.Sanitize(draft.Trace, keepTerms: keepText && !secret, delivered.Select(result => result.Position).ToHashSet(),
                delivered.Select(result => result.Path!).ToHashSet(StringComparer.Ordinal));
        var client = draft.Origin.Client is { Length: > MaxClient } name ? name[..MaxClient] : draft.Origin.Client;
        var total = draft.Duration.TotalMilliseconds;
        return new SearchExecutionRecord(
            SearchExecutionIds.New(now), now, draft.ProjectId, draft.Origin.Source, client,
            keepText ? redacted : null, secret, Hashing.Sha256(draft.Query)[..16], draft.Query.Length, SearchTraces.TermCount(draft.Trace),
            draft.Limit, [.. draft.Stacks], index is null ? null : ContextEngine.IndexGeneration(index.Read(draft.ProjectId)),
            draft.Outcome, draft.Error, Milliseconds(total),
            draft.Runtime is { } runtime ? new SearchExecutionStages(Milliseconds(runtime.TotalMilliseconds), Milliseconds(Math.Max(0, total - runtime.TotalMilliseconds))) : null,
            draft.Retrieved, delivered.Count, draft.Withheld, draft.Results, trace);
    }

    private static double Milliseconds(double value) => Math.Round(value, 3);
}

/// <summary>
/// O que do rastro do índice pode ir para o disco. Só as seções conhecidas passam; o que identifica um trecho que não foi entregue sai, e os termos
/// da consulta saem quando o texto dela não pode ser guardado.
/// </summary>
public static class SearchTraces
{
    private static readonly string[] Sections = ["strategy", "parameters", "rounds", "merge", "results", "candidateScores", "timingsMs"];
    private static readonly string[] QueryDerived = ["terms", "added", "symbolNames", "symbolStems"];
    private static readonly string[] Identity = ["chunkId", "filePath", "heading", "startLine"];

    // Um rastro de 10 resultados fica em poucos KiB; acima disto não é o formato esperado e não vale guardar.
    public const int MaxChars = 64 * 1024;
    public const int MaxScores = 200;

    public static int? TermCount(JsonObject? trace) =>
        trace?["rounds"] is JsonArray { Count: > 0 } rounds && rounds[0] is JsonObject first && first["terms"] is JsonArray terms ? terms.Count : null;

    /// <param name="deliveredPositions">As posições (a partir de 1) dos trechos que passaram na conferência.</param>
    /// <param name="deliveredPaths">Os caminhos desses trechos: um arquivo citado como quem puxou outro só fica se foi entregue.</param>
    public static JsonObject? Sanitize(JsonObject raw, bool keepTerms, IReadOnlySet<int> deliveredPositions, IReadOnlySet<string> deliveredPaths)
    {
        if (raw["rounds"] is not JsonArray || raw["results"] is not JsonArray) return null;
        var trace = new JsonObject();
        foreach (var name in Sections)
            if (raw.ContainsKey(name)) trace[name] = raw[name]?.DeepClone();

        if (!keepTerms)
        {
            foreach (var round in trace["rounds"]!.AsArray().OfType<JsonObject>())
                foreach (var name in QueryDerived) round.Remove(name);
        }

        foreach (var result in trace["results"]!.AsArray().OfType<JsonObject>())
        {
            var position = result["position"] is JsonValue value && value.TryGetValue<int>(out var number) ? number : 0;
            if (!deliveredPositions.Contains(position))
            {
                foreach (var name in Identity) result.Remove(name);
                result["withheld"] = true;
            }
            if (result["passes"] is not JsonArray passes) continue;
            foreach (var step in passes.OfType<JsonObject>())
            {
                if (!keepTerms) step.Remove("matchedTerms");
                if (step["relation"] is JsonObject relation && relation["injectedBy"] is JsonValue by
                    && !(by.TryGetValue<string>(out var seed) && deliveredPaths.Contains(seed)))
                    relation["injectedBy"] = null;
            }
        }

        if (trace["candidateScores"] is JsonArray { Count: > MaxScores } scores)
            trace["candidateScores"] = new JsonArray(scores.Take(MaxScores).Select(score => score?.DeepClone()).ToArray());
        return trace.ToJsonString().Length > MaxChars ? null : trace;
    }
}
