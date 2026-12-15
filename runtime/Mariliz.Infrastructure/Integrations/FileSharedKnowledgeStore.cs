using System.Text.Json;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Application.Protocol;
using Mariliz.Application.Registry;
using Mariliz.Core.Text;

namespace Mariliz.Infrastructure.Integrations;

// A biblioteca fica na pasta de dados, fora de qualquer projeto. O ligar do consumo é um arquivo por projeto: sem ele, o projeto
// não consome nada (fechado por padrão). Os identificadores viram nome de arquivo, então só passam os da forma gerada pelo motor.
public sealed class FileSharedKnowledgeStore(string dataRoot) : ISharedKnowledgeStore
{
    private readonly object _gate = new();

    public IReadOnlyList<SharedKnowledgeEntry> List()
    {
        var dir = LibraryDirectory;
        lock (_gate)
        {
            if (!Directory.Exists(dir)) return [];
            return Directory.EnumerateFiles(dir, "sk-*.json").Select(Read).OfType<SharedKnowledgeEntry>().ToList();
        }
    }

    public SharedKnowledgeEntry? Get(string entryId)
    {
        var path = PathOf(entryId);
        lock (_gate) return File.Exists(path) ? Read(path) : null;
    }

    public void Save(SharedKnowledgeEntry entry)
    {
        var path = PathOf(entry.Id);
        lock (_gate) AtomicFile.Write(path, JsonSerializer.Serialize(entry, IntegrationJson.Options));
    }

    public bool Consumes(string projectId)
    {
        var path = ConsumptionPath(projectId);
        lock (_gate)
        {
            if (!File.Exists(path)) return false;
            try
            {
                return JsonSerializer.Deserialize<Consumption>(File.ReadAllText(path), IntegrationJson.Options)?.Enabled is true;
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                // Arquivo ilegível: o consumo continua fechado.
                return false;
            }
        }
    }

    public void SetConsumption(string projectId, bool enabled)
    {
        var path = ConsumptionPath(projectId);
        lock (_gate) AtomicFile.Write(path, JsonSerializer.Serialize(new Consumption(enabled), IntegrationJson.Options));
    }

    private static SharedKnowledgeEntry? Read(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<SharedKnowledgeEntry>(File.ReadAllText(path), IntegrationJson.Options);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return null;
        }
    }

    private string LibraryDirectory => Path.Combine(dataRoot, "shared-library");

    private string PathOf(string entryId) =>
        Ids.Is(entryId, "sk-")
            ? Path.Combine(LibraryDirectory, entryId + ".json")
            : throw new EngineException(ProtocolErrorCodes.InvalidParams, "Identificador fora do formato esperado.");

    private string ConsumptionPath(string projectId) =>
        Ids.Is(projectId, "p-")
            ? Path.Combine(dataRoot, "projects", projectId, "shared-consumption.json")
            : throw new EngineException(ProtocolErrorCodes.InvalidParams, "Identificador fora do formato esperado.");

    private sealed record Consumption(bool Enabled);
}
