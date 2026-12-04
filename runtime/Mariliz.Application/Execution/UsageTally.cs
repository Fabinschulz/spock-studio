using System.Text.Json.Nodes;
using Mariliz.Application.Models;

namespace Mariliz.Application.Execution;

// Soma de uso de modelo de um recorte. Tokens, custo estimado, duração e falhas (telemetria mínima).
internal sealed class UsageTally
{
    private readonly Dictionary<(string? Provider, string? Model), ModelTally> _models = [];

    public int Runs { get; private set; }
    public int Calls { get; private set; }
    public int InputTokens { get; private set; }
    public int OutputTokens { get; private set; }
    public int RunsWithoutBreakdown { get; private set; }
    public int SharedRuns { get; private set; }
    public double CostUsd { get; private set; }
    public long DurationMs { get; private set; }
    public int FailedRuns { get; private set; }

    public long Tokens => (long)InputTokens + OutputTokens;

    public void Add(JournalModelUsage usage, bool failed = false)
    {
        Runs++;
        Calls += usage.Calls;
        InputTokens += usage.InputTokens;
        OutputTokens += usage.OutputTokens;
        DurationMs += Math.Max(0, usage.DurationMs);
        if (failed) FailedRuns++;
        if (usage.SharedGroup is not null) SharedRuns++;

        // Diário de antes das linhas: o uso é real, mas o modelo não foi gravado. Vai para um grupo próprio, sem chute de preço.
        if (usage.Lines.Count == 0)
        {
            RunsWithoutBreakdown++;
            Model(null, null).Add(usage.Calls, usage.InputTokens, usage.OutputTokens, purpose: null, costUsd: 0, durationMs: usage.DurationMs);
            return;
        }

        foreach (var line in usage.Lines)
        {
            var cost = ModelPrices.EstimateUsd(line.Model, line.InputTokens, line.OutputTokens);
            CostUsd += cost;
            Model(line.Provider, line.Model).Add(line.Calls, line.InputTokens, line.OutputTokens, line.Purpose, cost, line.DurationMs);
        }
    }

    // Do que mais gastou ao que menos gastou; o grupo sem modelo gravado fica por último.
    public JsonArray ByModel() => new(_models
        .OrderBy(entry => entry.Key.Model is null)
        .ThenByDescending(entry => entry.Value.Tokens)
        .ThenBy(entry => entry.Key.Provider, StringComparer.Ordinal)
        .ThenBy(entry => entry.Key.Model, StringComparer.Ordinal)
        .Select(entry => (JsonNode)new JsonObject
        {
            ["provider"] = entry.Key.Provider,
            ["model"] = entry.Key.Model,
            ["purposes"] = new JsonArray(entry.Value.Purposes.Order(StringComparer.Ordinal).Select(purpose => (JsonNode)JsonValue.Create(purpose)!).ToArray()),
            ["calls"] = entry.Value.Calls,
            ["inputTokens"] = entry.Value.InputTokens,
            ["outputTokens"] = entry.Value.OutputTokens,
            ["costUsd"] = entry.Value.CostUsd,
            ["durationMs"] = entry.Value.DurationMs
        }).ToArray());

    private ModelTally Model(string? provider, string? model)
    {
        if (!_models.TryGetValue((provider, model), out var tally)) _models[(provider, model)] = tally = new ModelTally();
        return tally;
    }

    private sealed class ModelTally
    {
        public HashSet<string> Purposes { get; } = new(StringComparer.Ordinal);
        public int Calls { get; private set; }
        public int InputTokens { get; private set; }
        public int OutputTokens { get; private set; }
        public double CostUsd { get; private set; }
        public long DurationMs { get; private set; }

        public long Tokens => (long)InputTokens + OutputTokens;

        public void Add(int calls, int inputTokens, int outputTokens, string? purpose, double costUsd, long durationMs)
        {
            Calls += calls;
            InputTokens += inputTokens;
            OutputTokens += outputTokens;
            CostUsd = Math.Round(CostUsd + costUsd, 6, MidpointRounding.AwayFromZero);
            DurationMs += Math.Max(0, durationMs);
            if (purpose is not null) Purposes.Add(purpose);
        }
    }
}
