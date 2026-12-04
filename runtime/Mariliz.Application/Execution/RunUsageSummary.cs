using System.Text.Json.Nodes;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Execution;

// Só lê o diário, e só o que ele guarda: Boot (segundo estágio), desenho de IaC com IA e revisão de código não gravam uso ali e ficam fora desta soma.
// Tokens sempre; costUsd é estimativa local (ModelPrices) a partir do modelo gravado — não é fatura do provedor.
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

                // A pergunta ao portfólio está no diário de cada projeto que cobriu; aqui cada projeto a mostra inteira, mas o total só a conta uma vez.
                tally.Add(usage);
                if (usage.SharedGroup is null || counted.Add(usage.SharedGroup)) total.Add(usage);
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
                ["runsWithoutBreakdown"] = total.RunsWithoutBreakdown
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
                    ["byModel"] = row.Tally.ByModel()
                }).ToArray()),
            ["byModel"] = total.ByModel(),
            ["costUsd"] = Math.Round(total.CostUsd, 6, MidpointRounding.AwayFromZero)
        };
    }

    private static bool InScope(RunJournal journal, DateTimeOffset? from, DateTimeOffset? to, IReadOnlyList<string> kinds) =>
        (from is null || journal.StartedAt >= from) && (to is null || journal.StartedAt <= to) && (kinds.Count == 0 || kinds.Contains(journal.Kind));
}
