namespace Mariliz.Application.Planning;

/// <summary>De onde o plano tira o que sabe do código. Só lê.</summary>
public interface IPlanningCodeSignals
{
    Task<PlanCodeSignals> ReadAsync(string projectId, IReadOnlyList<PlanItemInput> items, CancellationToken ct);
}
