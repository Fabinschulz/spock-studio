using System.Text.Json;
using Mariliz.Application.Integrations;
using Mariliz.Application.Iteration;
using Mariliz.Application.Persistence;
using Mariliz.Application.Pipeline;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure.Pipeline;

/// <summary>
/// Um arquivo por tarefa em <c>projects/&lt;id&gt;/pipeline/iter-&lt;tsk-id&gt;.json</c>, ao lado do registro da tarefa (o prefixo <c>iter-</c> o deixa fora da lista de
/// tarefas). Gravação por arquivo temporário e troca. A trava é a do <see cref="FilePipelineStore"/> da mesma tarefa: quem chama já está dentro dela.
/// Um registro ilegível ou de outro formato vai para quarentena e a tarefa volta a ter a decisão em branco, sem derrubar a leitura.
/// </summary>
public sealed class FileIterationStore(string dataRoot) : IIterationStore
{
    public TaskIterations? Find(string projectId, string taskId)
    {
        if (!PipelineIds.IsValid(taskId)) return null;
        return AtomicFile.ReadJson<TaskIterations>(FileOf(projectId, taskId), IntegrationJson.Options, item => IsValid(item, projectId, taskId));
    }

    public void Save(TaskIterations iterations)
    {
        if (!PipelineIds.IsValid(iterations.TaskId)) throw new InvalidOperationException("Id de tarefa inválido.");
        AtomicFile.Write(FileOf(iterations.ProjectId, iterations.TaskId), JsonSerializer.Serialize(iterations, IntegrationJson.Options));
    }

    private static bool IsValid(TaskIterations item, string projectId, string taskId) =>
        item.Contract == IterationContract.Version && item.ProjectId == projectId && item.TaskId == taskId && item.Decisions is not null && item.MaxIterations is >= 1 and <= IterationLimits.HardMaxIterations;

    private string FileOf(string projectId, string taskId) =>
        Ids.IsProjectId(projectId)
            ? Path.Combine(dataRoot, "projects", projectId, "pipeline", "iter-" + taskId + ".json")
            : throw new InvalidOperationException("Id de projeto inválido.");
}
