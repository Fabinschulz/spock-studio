using System.Text.Json;
using Mariliz.Application.Persistence;
using Mariliz.Application.Routines;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure.Routines;

/// <summary>Um arquivo por projeto em routines/{projectId}.json, na pasta de dados do Spock.</summary>
public sealed class FileRoutineStore(string dataRoot) : IRoutineStore
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    private readonly object _gate = new();

    public IReadOnlyList<RoutineDefinition> List(string projectId)
    {
        lock (_gate)
            return ReadFile(PathOf(projectId)).OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.Id, StringComparer.Ordinal).ToList();
    }

    public IReadOnlyList<RoutineDefinition> All()
    {
        lock (_gate)
        {
            var folder = Path.Combine(dataRoot, "routines");
            if (!Directory.Exists(folder)) return [];
            return Directory.EnumerateFiles(folder, "*.json")
                .SelectMany(ReadFile)
                .OrderBy(item => item.ProjectId, StringComparer.Ordinal)
                .ThenBy(item => item.Id, StringComparer.Ordinal)
                .ToList();
        }
    }

    public RoutineDefinition? Find(string projectId, string routineId)
    {
        lock (_gate) return ReadFile(PathOf(projectId)).FirstOrDefault(item => item.Id == routineId);
    }

    public void Save(RoutineDefinition routine)
    {
        var path = PathOf(routine.ProjectId);
        lock (_gate)
        {
            var all = ReadFile(path).Where(item => item.Id != routine.Id).Append(Clone(routine)).OrderBy(item => item.Id, StringComparer.Ordinal).ToList();
            AtomicFile.Write(path, JsonSerializer.Serialize(new Stored(all), Options));
        }
    }

    public void Remove(string projectId, string routineId)
    {
        var path = PathOf(projectId);
        lock (_gate)
        {
            var remaining = ReadFile(path).Where(item => item.Id != routineId).ToList();
            if (remaining.Count == 0)
            {
                if (File.Exists(path)) File.Delete(path);
                return;
            }
            AtomicFile.Write(path, JsonSerializer.Serialize(new Stored(remaining), Options));
        }
    }

    private static List<RoutineDefinition> ReadFile(string path) =>
        AtomicFile.ReadJson<Stored>(path, Options, stored => stored is { Routines: not null })?.Routines.Select(Clone).ToList() ?? [];

    private string PathOf(string projectId)
    {
        if (string.IsNullOrWhiteSpace(projectId)) throw new ArgumentException("O projeto da rotina é obrigatório.", nameof(projectId));
        var folder = Path.Combine(dataRoot, "routines");
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, projectId + ".json");
    }

    private static RoutineDefinition Clone(RoutineDefinition source) => new()
    {
        Id = source.Id,
        ProjectId = source.ProjectId,
        Name = source.Name,
        Description = source.Description,
        Trigger = source.Trigger,
        IntervalHours = source.IntervalHours,
        EventKind = source.EventKind,
        Enabled = source.Enabled,
        Version = source.Version,
        Steps = source.Steps.Select(step => new RoutineStep
        {
            Id = step.Id,
            CapabilityId = step.CapabilityId,
            Input = step.Input.DeepClone()!.AsObject(),
            OnFailure = step.OnFailure,
            RetryLimit = step.RetryLimit
        }).ToList(),
        CreatedAt = source.CreatedAt,
        UpdatedAt = source.UpdatedAt,
        LastTriggeredAt = source.LastTriggeredAt
    };

    private sealed record Stored(IReadOnlyList<RoutineDefinition> Routines);
}
