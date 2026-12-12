using System.Collections.Concurrent;
using System.Text.Json;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Pipeline;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure.Pipeline;

/// <summary>
/// Um arquivo por tarefa em <c>projects/&lt;id&gt;/pipeline/&lt;tsk-id&gt;.json</c>. A gravação é por arquivo temporário e troca; a trava vale dentro do
/// processo (uma por pasta, mesmo com várias instâncias do store) e entre processos (arquivo <c>.lock</c> aberto sem compartilhamento). Um registro
/// ilegível, de outro formato ou cujo id, projeto ou contrato não são os do lugar vai para <c>.corrupt-*</c> e some da lista, sem derrubar os outros.
/// </summary>
public sealed class FilePipelineStore(string dataRoot) : IPipelineStore
{
    private static readonly ConcurrentDictionary<string, object> Gates = new(StringComparer.OrdinalIgnoreCase);
    private static readonly TimeSpan LockWait = TimeSpan.FromSeconds(15);

    public T Locked<T>(string projectId, Func<T> action)
    {
        var folder = RootOf(projectId);
        var gate = Gates.GetOrAdd(Path.GetFullPath(folder), _ => new object());
        lock (gate)
        {
            Directory.CreateDirectory(folder);
            using var handle = Acquire(Path.Combine(folder, ".lock"));
            return action();
        }
    }

    public IReadOnlyList<PipelineTask> List(string projectId)
    {
        var folder = RootOf(projectId);
        if (!Directory.Exists(folder)) return [];
        var tasks = new List<PipelineTask>();
        foreach (var file in Directory.EnumerateFiles(folder, "tsk-*.json"))
        {
            var id = Path.GetFileNameWithoutExtension(file);
            if (!PipelineIds.IsValid(id)) continue;
            if (AtomicFile.ReadJson<PipelineTask>(file, IntegrationJson.Options, item => IsValid(item, projectId, id)) is { } task) tasks.Add(task);
        }
        return [.. tasks.OrderByDescending(task => task.UpdatedAt).ThenBy(task => task.TaskId, StringComparer.Ordinal)];
    }

    public PipelineTask? Find(string projectId, string taskId)
    {
        if (!PipelineIds.IsValid(taskId)) return null;
        return AtomicFile.ReadJson<PipelineTask>(FileOf(projectId, taskId), IntegrationJson.Options, item => IsValid(item, projectId, taskId));
    }

    public void Save(PipelineTask task)
    {
        if (!PipelineIds.IsValid(task.TaskId)) throw new InvalidOperationException("Id de tarefa inválido.");
        AtomicFile.Write(FileOf(task.ProjectId, task.TaskId), JsonSerializer.Serialize(task, IntegrationJson.Options));
    }

    // O registro só vale se disser o projeto e o id do lugar em que está, no formato e no contrato que este motor entende.
    private static bool IsValid(PipelineTask task, string projectId, string taskId) =>
        task.Contract == PipelineContract.Version && task.CatalogVersion == PipelineContract.CatalogVersion && task.ProjectId == projectId && task.TaskId == taskId
        && task.Steps is { Count: > 0 } && task.Artifacts is not null && task.History is not null && task.Keys is { Count: > 0 }
        && task.Classification is not null && !string.IsNullOrEmpty(task.Key);

    private string RootOf(string projectId) =>
        Ids.IsProjectId(projectId)
            ? Path.Combine(dataRoot, "projects", projectId, "pipeline")
            : throw new InvalidOperationException("Id de projeto inválido.");

    private string FileOf(string projectId, string taskId) => Path.Combine(RootOf(projectId), taskId + ".json");

    private static FileStream Acquire(string path)
    {
        var deadline = DateTime.UtcNow + LockWait;
        while (true)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (DateTime.UtcNow > deadline)
                    throw new EngineException("TASK_STORE_BUSY", "As tarefas do ciclo estão em uso por outro processo do Spock: tente de novo em instantes.");
                Thread.Sleep(25);
            }
        }
    }
}
