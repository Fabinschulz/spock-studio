namespace Mariliz.Application.Iteration;

/// <summary>
/// Onde as decisões de uma tarefa ficam: um registro por tarefa, que sobrevive ao fechamento do app. Quem chama grava sob a trava do
/// <see cref="Mariliz.Application.Pipeline.IPipelineStore"/> da mesma tarefa: a decisão e o estado da tarefa não se leem pela metade.
/// </summary>
public interface IIterationStore
{
    TaskIterations? Find(string projectId, string taskId);

    /// <summary>Grava (arquivo temporário e troca) no lugar do registro da tarefa.</summary>
    void Save(TaskIterations iterations);
}

/// <summary>
/// Quem recebe o aviso de que uma iteração foi fechada. A rejeição só gera uma lição proposta (nada global muda); o que fazer com ela é da pessoa.
/// </summary>
public interface IIterationLessonSink
{
    void OnDecisionClosed(string projectId, string taskId, DecisionRecord decision);
}
