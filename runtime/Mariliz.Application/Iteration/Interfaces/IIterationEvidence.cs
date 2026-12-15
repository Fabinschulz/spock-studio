using Mariliz.Application.Pipeline;
using Mariliz.Application.Quality.Delivery;

namespace Mariliz.Application.Iteration;

/// <summary>Lê o que a análise precisa: a avaliação final da entrega e o plano que a tarefa seguia. Só lê.</summary>
public interface IIterationEvidence
{
    /// <param name="explicitPlan">Passos do plano informados por quem pediu; valem mais que o plano aprovado.</param>
    Task<IterationFacts> ReadAsync(PipelineTask task, IReadOnlyList<DeliveryPlanStep>? explicitPlan, CancellationToken ct);
}
