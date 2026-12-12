using System.Collections.Concurrent;
using System.Text.Json;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Learning;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure.Learning;

/// <summary>
/// Um arquivo por lição em <c>projects/&lt;id&gt;/learning/les-&lt;12 hex&gt;.json</c>, gravado por arquivo temporário e troca. A trava vale dentro do processo e
/// entre processos (arquivo <c>.lock</c> sem compartilhamento). Um registro ilegível, de outro formato ou que não é do lugar em que está vai para
/// quarentena e sai da lista, sem derrubar os outros.
/// </summary>
public sealed class FileLessonStore(string dataRoot) : ILessonStore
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

    public IReadOnlyList<LessonRecord> List(string projectId)
    {
        var folder = RootOf(projectId);
        if (!Directory.Exists(folder)) return [];
        var lessons = new List<LessonRecord>();
        foreach (var file in Directory.EnumerateFiles(folder, "les-*.json"))
        {
            var id = Path.GetFileNameWithoutExtension(file);
            if (!LessonIds.IsValid(id)) continue;
            if (AtomicFile.ReadJson<LessonRecord>(file, IntegrationJson.Options, item => IsValid(item, projectId, id)) is { } lesson) lessons.Add(lesson);
        }
        return [.. lessons.OrderByDescending(lesson => lesson.UpdatedAt).ThenBy(lesson => lesson.Id, StringComparer.Ordinal)];
    }

    public LessonRecord? Find(string projectId, string lessonId)
    {
        if (!LessonIds.IsValid(lessonId)) return null;
        return AtomicFile.ReadJson<LessonRecord>(FileOf(projectId, lessonId), IntegrationJson.Options, item => IsValid(item, projectId, lessonId));
    }

    public void Save(LessonRecord lesson)
    {
        if (!LessonIds.IsValid(lesson.Id)) throw new InvalidOperationException("Id de lição inválido.");
        AtomicFile.Write(FileOf(lesson.ProjectId, lesson.Id), JsonSerializer.Serialize(lesson, IntegrationJson.Options));
    }

    private static bool IsValid(LessonRecord lesson, string projectId, string lessonId) =>
        lesson.Contract == LearningContract.Version && lesson.ProjectId == projectId && lesson.Id == lessonId && lesson.Content is not null && lesson.Origin is not null
        && lesson.Evidences is not null && lesson.Versions is not null && lesson.History is not null && LessonStates.All.Contains(lesson.State) && LessonLayers.Find(lesson.Layer) is not null;

    private string RootOf(string projectId) =>
        Ids.IsProjectId(projectId)
            ? Path.Combine(dataRoot, "projects", projectId, "learning")
            : throw new InvalidOperationException("Id de projeto inválido.");

    private string FileOf(string projectId, string lessonId) => Path.Combine(RootOf(projectId), lessonId + ".json");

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
                    throw new EngineException(LearningErrors.StoreBusy, "As lições estão em uso por outro processo do Spock: tente de novo em instantes.");
                Thread.Sleep(25);
            }
        }
    }
}
