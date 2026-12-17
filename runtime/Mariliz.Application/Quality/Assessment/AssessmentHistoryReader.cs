namespace Mariliz.Application.Quality.Assessment;

// A projeção do histórico de avaliações, sozinha: a tela e o servidor MCP leem o mesmo resultado sem montar o serviço que executa.
public static class AssessmentHistoryReader
{
    public static AssessmentHistory Read(string projectId, IReadOnlyList<AssessmentRecord> records, IAssessmentArtifacts artifacts)
    {
        var items = new List<AssessmentHistoryItem>();
        var totals = new List<ScenarioResult>();
        var trend = new List<TrendPoint>();
        foreach (var record in records)
        {
            var execution = artifacts.FindExecution(projectId, record.Id);
            if (execution is { State: not ExecutionStates.Running }) totals.AddRange(execution.Scenarios);
            var verdict = execution is null ? null : VerdictRules.Decide(execution, artifacts.FindPlan(projectId, record.Id));
            var rate = execution is null || verdict is null ? null : PassRate.Of(execution.Totals).Rate;
            // Só a execução que chegou ao fim entra na série: a cancelada, a interrompida e a que não rodou têm resultado parcial ou nenhum.
            if (execution is { State: ExecutionStates.Finished, FinishedAt: { } finished } && verdict is not null)
                trend.Add(new TrendPoint(record.Id, finished, execution.Totals, rate, verdict.Code));
            items.Add(new AssessmentHistoryItem(record.Id, record.CreatedAt, record.State, record.Environment.Kind, record.Environment.BaseUrl, execution?.State,
                execution?.FinishedAt, execution?.Totals, artifacts.FindReport(projectId, record.Id) is not null, verdict?.Code, rate));
        }
        var counts = new AssessmentHistoryCounts(items.Count, items.Count(item => item.State == AssessmentStates.Open), items.Count(item => item.State == AssessmentStates.Cancelled),
            items.Count(item => item.ExecutionState is not null and not ExecutionStates.Running), ExecutionTotals.Of(totals));
        return new AssessmentHistory(counts, items, [.. trend.OrderBy(point => point.FinishedAt)], AssessmentExecutionService.TrendMinimum, PassRate.Formula);
    }
}
