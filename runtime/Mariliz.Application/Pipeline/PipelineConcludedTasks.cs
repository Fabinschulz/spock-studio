using Mariliz.Application.Execution;
using Mariliz.Application.Repositories;

namespace Mariliz.Application.Pipeline;

/// <summary>A tarefa está concluída quando a do ciclo que usa a branch tem o merge do pull request registrado (<c>pr_merge</c>, ainda vigente).</summary>
public sealed class PipelineConcludedTasks(IPipelineStore store) : IConcludedTasks
{
    public bool IsConcluded(string projectId, string branch)
    {
        try
        {
            return store.List(projectId).Any(task =>
                string.Equals(task.Branch, branch, StringComparison.Ordinal)
                && task.Artifacts.Any(artifact => artifact.Kind == AuxiliaryArtifactKinds.PrMerge && !artifact.Superseded));
        }
        catch (Exception error) when (error is EngineException or IOException or UnauthorizedAccessException)
        {
            // Sem conseguir ler o ciclo, não afirma que a tarefa acabou: a regra da idade continua valendo.
            return false;
        }
    }
}
