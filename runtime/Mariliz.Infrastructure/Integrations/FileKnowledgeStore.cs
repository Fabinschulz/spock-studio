using System.Text.Json;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Application.Protocol;
using Mariliz.Application.Registry;
using Mariliz.Core.Text;

namespace Mariliz.Infrastructure.Integrations;

// Na pasta de dados, ao lado das decisões: o candidato nunca passa pelo projeto. Os identificadores viram nome de arquivo, então só
// passam os que têm a forma gerada pelo motor, e um arquivo ilegível fica de fora da lista.
public sealed class FileKnowledgeStore(string dataRoot) : IKnowledgeStore
{
    private readonly object _gate = new();

    public IReadOnlyList<KnowledgeEntry> List(string projectId)
    {
        var dir = DirectoryOf(projectId);
        lock (_gate)
        {
            if (!Directory.Exists(dir)) return [];
            return Directory.EnumerateFiles(dir, "kn-*.json").Select(Read).OfType<KnowledgeEntry>().ToList();
        }
    }

    public KnowledgeEntry? Get(string projectId, string entryId)
    {
        var path = PathOf(projectId, entryId);
        lock (_gate) return File.Exists(path) ? Read(path) : null;
    }

    public void Save(KnowledgeEntry entry)
    {
        var path = PathOf(entry.ProjectId, entry.Id);
        lock (_gate) AtomicFile.Write(path, JsonSerializer.Serialize(entry, IntegrationJson.Options));
    }

    private static KnowledgeEntry? Read(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<KnowledgeEntry>(File.ReadAllText(path), IntegrationJson.Options);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return null;
        }
    }

    private string DirectoryOf(string projectId) =>
        Ids.Is(projectId, "p-")
            ? Path.Combine(dataRoot, "projects", projectId, "knowledge-registry")
            : throw new EngineException(ProtocolErrorCodes.InvalidParams, "Identificador fora do formato esperado.");

    private string PathOf(string projectId, string entryId) =>
        Ids.Is(entryId, "kn-")
            ? Path.Combine(DirectoryOf(projectId), entryId + ".json")
            : throw new EngineException(ProtocolErrorCodes.InvalidParams, "Identificador fora do formato esperado.");
}
