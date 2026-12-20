using Mariliz.Application.Readiness;

namespace Mariliz.Application.Pipeline;

/// <summary>Onde a spec da tarefa é gravada: a worktree que o ciclo ligou à tarefa. Sem ambiente ligado, não há onde gravar, e o histórico fica no cache e no ticket.</summary>
public sealed class PipelineSpecTarget(IPipelineStore store) : IReadinessSpecTarget
{
    public string? WorktreeOf(string projectId, string taskKey) =>
        store.List(projectId)
            .Where(task => task.Keys.Append(task.Key).Any(key => string.Equals(key, taskKey, StringComparison.OrdinalIgnoreCase)))
            .Select(task => task.WorktreePath).FirstOrDefault(path => !string.IsNullOrWhiteSpace(path));
}
