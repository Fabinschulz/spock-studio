using System.Text.Json;
using Mariliz.Application.Context;
using Mariliz.Application.Persistence;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure;

// Um arquivo por cópia do projeto em <dados>/ide-stop, na pasta do Spock e nunca na do usuário. Guarda só a identidade da árvore (hash) e a hora
// de cada lembrete; pendência velha não volta a importar, então ficam as 20 mais recentes dos últimos 7 dias.
public sealed class FileEndOfTurnStore(string dataRoot) : IEndOfTurnStore
{
    public const int MaxEntries = 20;
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(7);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Entry(string TreeId, DateTimeOffset At);

    public bool WasReminded(string projectId, string treeId) => Load(projectId).Any(entry => entry.TreeId == treeId);

    public void MarkReminded(string projectId, string treeId)
    {
        var now = DateTimeOffset.UtcNow;
        var kept = Load(projectId)
            .Where(entry => entry.TreeId != treeId && now - entry.At <= KeepFor)
            .Append(new Entry(treeId, now))
            .OrderByDescending(entry => entry.At)
            .Take(MaxEntries)
            .ToList();
        AtomicFile.Write(PathOf(projectId), JsonSerializer.Serialize(kept, Json));
    }

    private List<Entry> Load(string projectId) => AtomicFile.ReadJson<List<Entry>>(PathOf(projectId), Json) ?? [];

    // O id da cópia (p-<hash>) já é seguro como nome de arquivo.
    private string PathOf(string projectId) => Path.Combine(dataRoot, "ide-stop", projectId + ".json");
}
