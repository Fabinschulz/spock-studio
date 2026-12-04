using System.Text.Json.Nodes;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Tests.Support;

// Um índice em memória com a mesma regra do Python: grava o que mudou e veio com texto, conta como pendente o que mudou sem texto e
// apaga o que não veio na lista.
internal sealed class FakeKnowledgeIndex(string dataDir) : IAiRuntime, IKnowledgeIndexRuntime
{
    public Dictionary<string, string> Documents { get; } = new(StringComparer.Ordinal);
    public List<JsonObject> Requests { get; } = [];
    public HashSet<string> Refused { get; } = new(StringComparer.Ordinal);
    public int ManifestCalls { get; private set; }

    // Roda antes de cada gravação: o teste usa para o índice falhar ou demorar.
    public Func<CancellationToken, Task>? BeforeSync { get; set; }

    public string Probe() => "stopped";
    public Task EnsureReadyAsync(CancellationToken ct) => Task.CompletedTask;

    public Task<IReadOnlyDictionary<string, string>> IndexedHashesAsync(string projectId, string indexRoot, CancellationToken ct)
    {
        ManifestCalls++;
        return Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>(Documents, StringComparer.Ordinal));
    }

    public async Task<JsonObject> SyncKnowledgeAsync(JsonObject request, CancellationToken ct)
    {
        if (BeforeSync is not null) await BeforeSync(ct);
        Requests.Add((JsonObject)request.DeepClone());
        var (updated, unchanged, pending) = (0, 0, 0);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        // Como o Python: cada escopo só vê os seus documentos. No de commits, só sai o que foi pedido em "remove".
        var activity = request["scope"]?.GetValue<string>() == "activity";
        foreach (var item in request["sources"]!.AsArray())
        {
            var (path, hash) = (item!["path"]!.GetValue<string>(), item["hash"]!.GetValue<string>());
            if (path.StartsWith("@activity/", StringComparison.Ordinal) != activity) continue;
            seen.Add(path);
            if (Documents.TryGetValue(path, out var previous) && previous == hash) unchanged++;
            else if (item["text"] is null || Refused.Contains(path)) pending++;
            else
            {
                Documents[path] = hash;
                updated++;
            }
        }
        var remove = request["remove"]?.AsArray().Select(node => node!.GetValue<string>()).ToHashSet(StringComparer.Ordinal) ?? [];
        var gone = Documents.Keys.Where(path => path.StartsWith("@activity/", StringComparison.Ordinal) == activity
            && (activity ? remove.Contains(path) : !seen.Contains(path))).ToList();
        foreach (var path in gone) Documents.Remove(path);

        var folder = Path.Combine(dataDir, "projects", request["projectId"]!.GetValue<string>(), "knowledge");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "index.sqlite"), "");
        return new JsonObject
        {
            ["schema"] = "ai.knowledge.sync.ack.v1", ["updated"] = updated, ["unchanged"] = unchanged, ["removed"] = gone.Count, ["pending"] = pending,
            ["documents"] = Documents.Count, ["chunks"] = Documents.Count * 2, ["truncated"] = 0, ["valid"] = true
        };
    }

    public Task<WorkflowAck> StartAsync(JsonObject request, Action<JsonObject> onEvent, CancellationToken ct) => throw new NotSupportedException();
    public Task<WorkflowAck> ResumeAsync(JsonObject request, Action<JsonObject> onEvent, CancellationToken ct) => throw new NotSupportedException();
    public Task CancelAsync(string runId, string? projectId = null, string? executionRoot = null) => Task.CompletedTask;
    public Task ShutdownAsync() => Task.CompletedTask;
}
