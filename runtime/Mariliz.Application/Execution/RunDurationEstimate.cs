using System.Text.Json.Nodes;

namespace Mariliz.Application.Execution;

// Tempo típico de execuções parecidas (mesmo projeto e mesmo tipo), nunca previsão de término de uma execução. Só lê os diários já
// carregados e não grava nada. Abaixo do mínimo de amostras devolve só a contagem: um número com poucas execuções enganaria.
public static class RunDurationEstimate
{
    public const int MinSamples = 5;
    public const int MaxSamples = 30;

    public const string Ok = "ok";
    public const string Insufficient = "insufficient";

    // Um grupo por projeto e tipo com ao menos uma amostra válida, na ordem de projeto e tipo para a resposta ser estável.
    public static JsonArray Summarize(IEnumerable<(string ProjectId, RunJournal Journal)> journals) =>
        new(journals
            .Where(entry => IsSample(entry.Journal))
            .GroupBy(entry => (entry.ProjectId, entry.Journal.Kind))
            .OrderBy(group => group.Key.ProjectId, StringComparer.Ordinal)
            .ThenBy(group => group.Key.Kind, StringComparer.Ordinal)
            .Select(group => Group(group.Key.ProjectId, group.Key.Kind, group))
            .ToArray());

    // Terminou e entregou; o relógio não anda para trás; ninguém esperou pessoa aprovar (essa espera não é tempo de trabalho).
    // Falha, cancelada e recuperada ficam de fora: terminam cedo ou por motivo alheio ao trabalho.
    internal static bool IsSample(RunJournal journal) =>
        journal.State is RunStates.Completed or RunStates.CompletedWithLimitations
        && journal.FinishedAt is { } finished
        && finished >= journal.StartedAt
        && journal.ApprovedAt is null;

    private static JsonNode Group(string projectId, string kind, IEnumerable<(string ProjectId, RunJournal Journal)> samples)
    {
        var durations = samples
            .Select(entry => entry.Journal)
            .OrderByDescending(journal => journal.StartedAt)
            .ThenByDescending(journal => journal.RunId, StringComparer.Ordinal)
            .Take(MaxSamples)
            .Select(journal => (long)(journal.FinishedAt!.Value - journal.StartedAt).TotalMilliseconds)
            .Order()
            .ToArray();

        var group = new JsonObject
        {
            ["projectId"] = projectId,
            ["kind"] = kind,
            ["samples"] = durations.Length,
            ["status"] = durations.Length >= MinSamples ? Ok : Insufficient
        };
        if (durations.Length < MinSamples) return group;

        group["medianMs"] = NearestRank(durations, 50);
        group["p25Ms"] = NearestRank(durations, 25);
        group["p75Ms"] = NearestRank(durations, 75);
        return group;
    }

    // Nearest-rank sobre a lista ordenada: o valor de uma execução real, sem interpolar nem fazer média.
    internal static long NearestRank(IReadOnlyList<long> sorted, int percentile)
    {
        var rank = (int)Math.Ceiling(percentile / 100.0 * sorted.Count);
        return sorted[Math.Clamp(rank, 1, sorted.Count) - 1];
    }
}
