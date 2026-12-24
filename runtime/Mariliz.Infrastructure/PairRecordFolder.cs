using System.Text.Json;
using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Application.Protocol;
using Mariliz.Core.Text;

namespace Mariliz.Infrastructure;

// Um arquivo por registro, numa pasta por par, na raiz dos dados: gravar um registro novo nunca reescreve um anterior. Os identificadores viram
// nome de pasta e de arquivo, então só passam os que têm a forma gerada pelo motor. Um arquivo ilegível fica de fora da lista.
internal sealed class PairRecordFolder<T>(string dataRoot, string folder, string idPrefix, Func<T, string> idOf, Func<T, string> pairOf) where T : class
{
    private readonly object _gate = new();

    public IReadOnlyList<T> List(string pairId)
    {
        var dir = DirectoryOf(pairId);
        lock (_gate)
        {
            if (!Directory.Exists(dir)) return [];
            return [.. Directory.EnumerateFiles(dir, idPrefix + "*.json").Select(Read).OfType<T>().Where(item => pairOf(item) == pairId && Ids.Is(idOf(item), idPrefix))];
        }
    }

    /// <returns>Falso quando o id já está no disco: nada é gravado por cima.</returns>
    public bool TryAdd(T record)
    {
        var path = Ids.Is(idOf(record), idPrefix) ? Path.Combine(DirectoryOf(pairOf(record)), idOf(record) + ".json") : throw OutOfShape();
        lock (_gate)
        {
            if (File.Exists(path)) return false;
            AtomicFile.Write(path, JsonSerializer.Serialize(record, IntegrationJson.Options));
            return true;
        }
    }

    public void RemoveAll(string pairId)
    {
        var dir = DirectoryOf(pairId);
        lock (_gate)
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static T? Read(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), IntegrationJson.Options);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return null;
        }
    }

    private string DirectoryOf(string pairId) => Ids.Is(pairId, ModernizationPair.IdPrefix) ? Path.Combine(dataRoot, folder, pairId) : throw OutOfShape();

    private static EngineException OutOfShape() => new(ProtocolErrorCodes.InvalidParams, "Identificador fora do formato esperado.");
}
