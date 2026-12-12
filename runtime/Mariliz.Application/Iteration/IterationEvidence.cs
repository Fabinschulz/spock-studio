using Mariliz.Application.Execution;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Planning;
using Mariliz.Application.Quality.Delivery;

namespace Mariliz.Application.Iteration;

/// <param name="Evaluation">A avaliação final lida agora; nula quando a tarefa não tem revisão ou o motor não a leu (a nota diz por quê).</param>
public sealed record IterationFacts(DeliveryEvaluation? Evaluation, string? Note, IterationPlanFacts Plan);

/// <summary>Lê o que a análise precisa: a avaliação final da entrega (EP-6) e o plano que a tarefa seguia (EP-3). Só lê.</summary>
public interface IIterationEvidence
{
    /// <param name="explicitPlan">Passos do plano informados por quem pediu; valem mais que o plano do EP-3.</param>
    Task<IterationFacts> ReadAsync(PipelineTask task, IReadOnlyList<DeliveryPlanStep>? explicitPlan, CancellationToken ct);
}

/// <summary>
/// A avaliação é a do EP-6, calculada agora sobre a revisão que o ciclo registrou para a tarefa, e o plano conferível sai do EP-3: um passo por item da
/// seleção, com os arquivos que o texto do item cita e que existem no projeto (observados), nunca os prováveis (palpite). Sem arquivo citado, o item
/// não vira passo: o plano não é conferível contra o diff, e a análise diz isso.
/// </summary>
public sealed class IterationEvidenceReader(DeliveryEvaluationService delivery, IPlanStore plans) : IIterationEvidence
{
    public async Task<IterationFacts> ReadAsync(PipelineTask task, IReadOnlyList<DeliveryPlanStep>? explicitPlan, CancellationToken ct)
    {
        var (steps, source, facts) = PlanOf(task, explicitPlan);
        var reviewId = PipelineGuard.LatestOf(task, ArtifactKinds.ReviewReport)?.Ref;
        if (reviewId is null) return new IterationFacts(null, "A tarefa não tem revisão registrada: sem ela não há avaliação final para analisar.", facts);

        try
        {
            var plan = steps.Count > 0 ? new DeliveryPlan(source, steps) : null;
            var evaluation = await delivery.EvaluateAsync(new DeliveryRequest(task.ProjectId, reviewId, null, null, null, plan), ct);
            return new IterationFacts(evaluation, null, facts with { StepsMeasured = plan is not null });
        }
        catch (EngineException ex) when (ex.Code is "REVIEW_NOT_FOUND" or "DELIVERY_REVIEW_NOT_FOUND")
        {
            return new IterationFacts(null, ex.Message, facts);
        }
    }

    private (IReadOnlyList<DeliveryPlanStep> Steps, string Source, IterationPlanFacts Facts) PlanOf(PipelineTask task, IReadOnlyList<DeliveryPlanStep>? explicitPlan)
    {
        var link = task.Plan;
        var status = link is null ? null : StatusOf(task.ProjectId, link);
        var facts = new IterationPlanFacts(link?.Version, status, false);
        if (explicitPlan is { Count: > 0 }) return (explicitPlan, "informed", facts);
        if (link is null) return ([], "none", facts);

        var record = plans.Versions(task.ProjectId, link.PlanId).FirstOrDefault(item => item.Version == link.Version);
        if (record is null) return ([], "none", facts);
        var steps = record.Content.Items
            .Where(item => task.Keys.Contains(item.Key, StringComparer.OrdinalIgnoreCase) && item.Files.Cited.Count > 0)
            .Select(item => new DeliveryPlanStep(item.Key, item.Title, item.Files.Cited)).ToList();
        return (steps, $"planning:{record.PlanId}@v{record.Version}", facts);
    }

    // Só a última versão pode valer como aprovada: uma anterior que ficou "approved" no disco vale como substituída (o mesmo critério do EP-7).
    private string? StatusOf(string projectId, PipelinePlanLink link)
    {
        var versions = plans.Versions(projectId, link.PlanId);
        var record = versions.FirstOrDefault(item => item.Version == link.Version);
        if (record is null) return null;
        return versions.Count > 0 && record.Version == versions[^1].Version ? record.Status : PlanStatuses.Superseded;
    }
}
