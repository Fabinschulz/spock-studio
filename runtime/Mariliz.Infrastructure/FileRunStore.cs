using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure;

// Fora do repositório do projeto.
public sealed class FileRunStore(string dataRoot) : IRunStore, IRunLinkStore
{
    private readonly object _events = new();
    private readonly ConcurrentDictionary<string, object> _gates = new(StringComparer.Ordinal);

    public static string DefaultDataRoot()
    {
        var overrideDir = Environment.GetEnvironmentVariable("MARILIZ_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(overrideDir)) return overrideDir;

        if (OperatingSystem.IsWindows())
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mariliz");
        if (OperatingSystem.IsMacOS())
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "Mariliz");

        var xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        var baseDir = string.IsNullOrWhiteSpace(xdg) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share") : xdg;
        return Path.Combine(baseDir, "mariliz");
    }

    private string RunDir(string projectId, string runId) => Path.Combine(dataRoot, "projects", Safe(projectId), "runs", Safe(runId));

    public void SaveJournal(RunJournal journal)
    {
        var path = Path.Combine(RunDir(journal.ProjectId, journal.RunId), "journal.json");
        lock (Gate(path)) AtomicFile.Write(path, JsonSerializer.Serialize(journal, JournalJson.Options));
    }

    public RunJournal? LoadJournal(string projectId, string runId)
    {
        var path = Path.Combine(RunDir(projectId, runId), "journal.json");
        lock (Gate(path))
        {
            if (!File.Exists(path)) return null;
            try { return JsonSerializer.Deserialize<RunJournal>(File.ReadAllText(path), JournalJson.Options); }
            catch (JsonException) { return null; }
        }
    }

    public IReadOnlyList<RunJournal> ListJournals(string projectId) =>
        ListRunIds(projectId).Select(runId => LoadJournal(projectId, runId)).OfType<RunJournal>().ToList();

    public IReadOnlyList<string> ListRunIds(string projectId)
    {
        var dir = Path.Combine(dataRoot, "projects", Safe(projectId), "runs");
        if (!Directory.Exists(dir)) return [];
        // Uma pasta com nome fora do padrão não é de uma execução do motor: fica de fora em vez de derrubar a varredura.
        return Directory.EnumerateDirectories(dir).Select(Path.GetFileName).OfType<string>().Where(IsSafe).ToList();
    }

    public IReadOnlyList<string> ListProjectIds()
    {
        var dir = Path.Combine(dataRoot, "projects");
        if (!Directory.Exists(dir)) return [];
        // Uma pasta com nome fora do padrão não é de um projeto do motor: fica de fora em vez de derrubar a varredura.
        return Directory.EnumerateDirectories(dir).Select(Path.GetFileName).OfType<string>().Where(IsSafe).Order(StringComparer.Ordinal).ToList();
    }

    // Arquivo à parte do diário: ligar não o reescreve.
    public IReadOnlyList<RunLink> LoadLinks(string projectId, string runId)
    {
        var path = Path.Combine(RunDir(projectId, runId), "links.json");
        lock (Gate(path))
        {
            if (!File.Exists(path)) return [];
            try { return JsonSerializer.Deserialize<List<RunLink>>(File.ReadAllText(path), JournalJson.Options) ?? []; }
            catch (JsonException) { return []; }
        }
    }

    public IReadOnlyList<(string RunId, IReadOnlyList<RunLink> Links)> ListLinked(string projectId)
    {
        var dir = Path.Combine(dataRoot, "projects", Safe(projectId), "runs");
        if (!Directory.Exists(dir)) return [];
        var result = new List<(string, IReadOnlyList<RunLink>)>();
        foreach (var runDir in Directory.EnumerateDirectories(dir))
        {
            var runId = Path.GetFileName(runDir);
            // Uma pasta com nome fora do padrão não é de uma execução do motor: fica de fora em vez de derrubar a varredura.
            if (!IsSafe(runId) || !File.Exists(Path.Combine(runDir, "links.json"))) continue;
            var links = LoadLinks(projectId, runId);
            if (links.Count > 0) result.Add((runId, links));
        }

        return result;
    }

    public void SaveLinks(string projectId, string runId, IReadOnlyList<RunLink> links)
    {
        var path = Path.Combine(RunDir(projectId, runId), "links.json");
        lock (Gate(path)) AtomicFile.Write(path, JsonSerializer.Serialize(links, JournalJson.Options));
    }

    public void SaveBackup(string projectId, string runId, string relativePath, byte[] content)
    {
        var dir = Path.Combine(RunDir(projectId, runId), "backup");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, BackupName(relativePath)), content);
    }

    public byte[]? LoadBackup(string projectId, string runId, string relativePath)
    {
        var path = Path.Combine(RunDir(projectId, runId), "backup", BackupName(relativePath));
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }

    public void AppendEvent(string projectId, string runId, JsonObject evt)
    {
        var dir = RunDir(projectId, runId);
        lock (_events)
        {
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "events.jsonl"), evt.ToJsonString() + "\n");
        }
    }

    public IReadOnlyList<JsonObject> LoadEvents(string projectId, string runId)
    {
        var path = Path.Combine(RunDir(projectId, runId), "events.jsonl");
        string[] lines;
        lock (_events)
        {
            if (!File.Exists(path)) return [];
            lines = File.ReadAllLines(path);
        }

        var events = new List<JsonObject>();
        foreach (var line in lines)
        {
            // Uma linha cortada por uma queda no meio da escrita fica de fora; as anteriores continuam válidas.
            try { if (JsonNode.Parse(line) is JsonObject item) events.Add(item); }
            catch (JsonException) { }
        }
        return events;
    }

    // Um gate por arquivo: o Windows recusa trocar um arquivo sob leitura.
    private object Gate(string path) => _gates.GetOrAdd(path, _ => new object());

    private static string BackupName(string relativePath) => Hashing.Sha256(relativePath) + ".bin";

    // Os ids vêm do motor, mas a pasta é montada a partir deles: só caracteres seguros passam.
    private static string Safe(string id) => IsSafe(id) ? id : throw new ArgumentException("Identificador inválido.");

    private static bool IsSafe(string id) => id.Length > 0 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
