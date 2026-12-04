using System.Text.Json.Nodes;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Execution;

// Só lê o diário: Boot (segundo estágio), IaC com IA e revisão de código fora desta soma.
// Tokens, custo estimado, duração das chamadas e execuções com erro (telemetria mínima).
public sealed class RunUsageSummary(IRunStore store)
{
    // Quem escolhe os projetos é o chamador (autorizados, como em run.list). O período filtra pelo início da execução, nos dois extremos incluídos.
    public JsonObject Summarize(IReadOnlyList<AuthorizedProject> projects, DateTimeOffset? from, DateTimeOffset? to, IReadOnlyList<string> kinds)
    {
        var total = new UsageTally();
        var rows = new List<(AuthorizedProject Project, UsageTally Tally)>();
        var counted = new HashSet<string>(StringComparer.Ordinal);

        foreach (var project in projects)
        {
            var tally = new UsageTally();
            foreach (var journal in store.ListJournals(project.ProjectId))
            {
                if (journal.ModelUsage is not { Calls: > 0 } usage || !InScope(journal, from, to, kinds)) continue;

                var failed = IsFailed(journal);
                // A pergunta ao portfólio está no diário de cada projeto que cobriu; aqui cada projeto a mostra inteira, mas o total só a conta uma vez.
                tally.Add(usage, failed);
                if (usage.SharedGroup is null || counted.Add(usage.SharedGroup)) total.Add(usage, failed);
            }

            if (tally.Runs > 0) rows.Add((project, tally));
        }

        return new JsonObject
        {
            ["totals"] = new JsonObject
            {
                ["runs"] = total.Runs,
                ["calls"] = total.Calls,
                ["inputTokens"] = total.InputTokens,
                ["outputTokens"] = total.OutputTokens,
                ["runsWithoutBreakdown"] = total.RunsWithoutBreakdown,
                ["durationMs"] = total.DurationMs,
                ["failedRuns"] = total.FailedRuns
            },
            ["byProject"] = new JsonArray(rows
                .OrderByDescending(row => row.Tally.Tokens)
                .ThenBy(row => row.Project.DisplayName, StringComparer.Ordinal)
                .ThenBy(row => row.Project.ProjectId, StringComparer.Ordinal)
                .Select(row => (JsonNode)new JsonObject
                {
                    ["projectId"] = row.Project.ProjectId,
                    ["projectName"] = row.Project.DisplayName,
                    ["runs"] = row.Tally.Runs,
                    ["sharedRuns"] = row.Tally.SharedRuns,
                    ["calls"] = row.Tally.Calls,
                    ["inputTokens"] = row.Tally.InputTokens,
                    ["outputTokens"] = row.Tally.OutputTokens,
                    ["durationMs"] = row.Tally.DurationMs,
                    ["failedRuns"] = row.Tally.FailedRuns,
                    ["byModel"] = row.Tally.ByModel()
                }).ToArray()),
            ["byModel"] = total.ByModel(),
            ["costUsd"] = Math.Round(total.CostUsd, 6, MidpointRounding.AwayFromZero)
        };
    }

    private static bool IsFailed(RunJournal journal) =>
        journal.Error is { Length: > 0 } || string.Equals(journal.State, RunStates.Failed, StringComparison.Ordinal);

    private static bool InScope(RunJournal journal, DateTimeOffset? from, DateTimeOffset? to, IReadOnlyList<string> kinds) =>
        (from is null || journal.StartedAt >= from) && (to is null || journal.StartedAt <= to) && (kinds.Count == 0 || kinds.Contains(journal.Kind));
}
