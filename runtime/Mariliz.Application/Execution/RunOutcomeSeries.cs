using System.Globalization;
using System.Text.Json.Nodes;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Execution;

// Só lê o diário: quantas execuções terminaram de cada jeito por dia (ou por semana, quando o recorte é longo). Conta e não interpreta:
// nenhuma taxa, média ou nota sai daqui. Terminada é só concluída, concluída com ressalvas ou com falha; em andamento, esperando a pessoa,
// precisando de intervenção, cancelada ou interrompida por uma queda não é resultado e nunca entra na conta.
public sealed class RunOutcomeSeries(IRunStore store)
{
    // Mais baldes que isso não cabem num gráfico legível; o recorte mais longo vira semanas e, passando disso, perde as mais antigas.
    public const int MaxBuckets = 60;

    // De UTC-14 a UTC+14: o que existe de fuso.
    public const int MaxOffsetMinutes = 14 * 60;

    private static readonly string[] Outcomes = [RunStates.Completed, RunStates.CompletedWithLimitations, RunStates.Failed];

    /// <param name="offsetMinutes">O fuso de quem lê, em minutos a leste de UTC: é por ele que o início da execução cai num dia, o mesmo que a pessoa vê na lista.
    /// Um deslocamento só vale para o recorte inteiro; numa troca de horário de verão no meio dele, uma execução perto da meia-noite pode cair no dia vizinho.</param>
    public JsonObject Summarize(IReadOnlyList<AuthorizedProject> projects, DateTimeOffset? from, DateTimeOffset? to, IReadOnlyList<string> kinds, int offsetMinutes)
    {
        if (offsetMinutes is < -MaxOffsetMinutes or > MaxOffsetMinutes) throw new ParamException("'utcOffsetMinutes' vai de -840 a 840.");
        var offset = TimeSpan.FromMinutes(offsetMinutes);

        var finished = new List<(DateOnly Day, string State)>();
        foreach (var project in projects)
        {
            foreach (var journal in store.ListJournals(project.ProjectId))
            {
                if (!Outcomes.Contains(journal.State) || !InScope(journal, from, to, kinds)) continue;
                finished.Add((DateOnly.FromDateTime(journal.StartedAt.ToOffset(offset).DateTime), journal.State));
            }
        }

        var buckets = new List<JsonNode>();
        var granularity = "day";
        var outside = 0;
        if (finished.Count > 0)
        {
            var first = finished.Min(entry => entry.Day);
            var last = finished.Max(entry => entry.Day);
            var weekly = last.DayNumber - first.DayNumber + 1 > MaxBuckets;
            granularity = weekly ? "week" : "day";
            var step = weekly ? 7 : 1;
            var start = Start(first, weekly);
            var end = Start(last, weekly);
            var oldest = start;
            if ((end.DayNumber - start.DayNumber) / step + 1 > MaxBuckets) oldest = end.AddDays(-step * (MaxBuckets - 1));

            outside = finished.Count(entry => Start(entry.Day, weekly) < oldest);
            var byBucket = finished
                .Where(entry => Start(entry.Day, weekly) >= oldest)
                .GroupBy(entry => Start(entry.Day, weekly))
                .ToDictionary(group => group.Key, group => group.ToList());
            // Denso, do primeiro ao último dia com resultado: um dia sem execução aparece com zeros, e o eixo do tempo não encolhe.
            for (var day = oldest; day <= end; day = day.AddDays(step))
            {
                var entries = byBucket.GetValueOrDefault(day) ?? [];
                buckets.Add(new JsonObject
                {
                    ["start"] = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    ["completed"] = entries.Count(entry => entry.State == RunStates.Completed),
                    ["completedWithLimitations"] = entries.Count(entry => entry.State == RunStates.CompletedWithLimitations),
                    ["failed"] = entries.Count(entry => entry.State == RunStates.Failed)
                });
            }
        }

        return new JsonObject
        {
            ["granularity"] = granularity,
            ["utcOffsetMinutes"] = offsetMinutes,
            ["totals"] = new JsonObject
            {
                ["finished"] = finished.Count,
                ["completed"] = finished.Count(entry => entry.State == RunStates.Completed),
                ["completedWithLimitations"] = finished.Count(entry => entry.State == RunStates.CompletedWithLimitations),
                ["failed"] = finished.Count(entry => entry.State == RunStates.Failed)
            },
            ["buckets"] = new JsonArray(buckets.ToArray()),
            // Terminadas do recorte que ficaram em semanas mais antigas que o teto de baldes: contam nos totais, não nos baldes.
            ["outsideBuckets"] = outside
        };
    }

    // A semana começa na segunda-feira.
    private static DateOnly Start(DateOnly day, bool weekly) => weekly ? day.AddDays(-(((int)day.DayOfWeek + 6) % 7)) : day;

    private static bool InScope(RunJournal journal, DateTimeOffset? from, DateTimeOffset? to, IReadOnlyList<string> kinds) =>
        (from is null || journal.StartedAt >= from) && (to is null || journal.StartedAt <= to) && (kinds.Count == 0 || kinds.Contains(journal.Kind));
}
