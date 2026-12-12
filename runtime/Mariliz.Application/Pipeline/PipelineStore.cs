namespace Mariliz.Application.Pipeline;

/// <summary>Onde as tarefas do ciclo ficam: um registro por tarefa, que sobrevive ao fechamento do app.</summary>
public interface IPipelineStore
{
    /// <summary>
    /// Roda a ação com a pasta de tarefas do projeto travada (dentro do processo e entre processos). Ler, conferir e gravar numa trava só é o que
    /// faz duas criações simultâneas da mesma tarefa virarem uma, e o mesmo branch ou pull request não ir a duas tarefas.
    /// </summary>
    T Locked<T>(string projectId, Func<T> action);

    /// <summary>As tarefas do projeto, da mais recente para a mais antiga. Um registro ilegível, de outro formato ou que não é do lugar em que está vai para quarentena e sai da lista.</summary>
    IReadOnlyList<PipelineTask> List(string projectId);

    PipelineTask? Find(string projectId, string taskId);

    /// <summary>Grava (arquivo temporário e troca) no lugar do registro de mesmo id.</summary>
    void Save(PipelineTask task);
}
