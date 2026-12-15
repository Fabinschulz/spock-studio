namespace Mariliz.Application.Workflows;

public interface IWorkflowProjectFacts
{
    Task<IReadOnlyList<ProjectFact>> ForAsync(string projectId, string goal, CancellationToken ct);
}
