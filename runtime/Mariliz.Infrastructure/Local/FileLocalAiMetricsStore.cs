using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Models.Local;
using Mariliz.Application.Persistence;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure.Local;

// <dataRoot>/local-ai/metrics.json: ate 200 registros, so numeros/nomes/timestamps.
public sealed class FileLocalAiMetricsStore(string dataRoot) : ILocalAiMetricsStore
{
    public const int Kept = 200;
    private readonly object _gate = new();
    private string FilePath => Path.Combine(dataRoot, "local-ai", "metrics.json");

    public void Append(LocalAiMetricRecord record)
    {
        try
        {
            lock (_gate)
            {
                var records = ReadRecords();
                records.Add(record);
                while (records.Count > Kept) records.RemoveAt(0);
                Persist(records);
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException
                                   or InvalidOperationException or FormatException)
        {
            // RNF-001: metrica nao pode falhar o pedido.
        }
    }

    public IReadOnlyList<LocalAiMetricRecord> Recent(int limit = 20)
    {
        try
        {
            lock (_gate)
            {
                var take = Math.Clamp(limit, 0, Kept);
                return ReadRecords().AsEnumerable().Reverse().Take(take).ToList();
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException
                                   or InvalidOperationException or FormatException)
        {
            return [];
        }
    }

    private List<LocalAiMetricRecord> ReadRecords()
    {
        if (!File.Exists(FilePath)) return [];
        try
        {
            var root = JsonNode.Parse(File.ReadAllText(FilePath)) as JsonObject;
            var array = root?["records"] as JsonArray;
            if (array is null) return [];
            return array.Select(Parse).Where(record => record is not null).Cast<LocalAiMetricRecord>().ToList();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException
                                   or InvalidOperationException or FormatException)
        {
            return [];
        }
    }

    private void Persist(List<LocalAiMetricRecord> records)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var array = new JsonArray();
        foreach (var record in records) array.Add(ToJson(record));
        AtomicFile.Write(FilePath, new JsonObject { ["records"] = array }.ToJsonString());
    }

    private static JsonObject ToJson(LocalAiMetricRecord record) => new()
    {
        ["id"] = record.Id,
        ["at"] = record.At,
        ["model"] = record.Model,
        ["profile"] = record.Profile,
        ["warm"] = record.Warm,
        ["queueMs"] = record.QueueMs,
        ["loadMs"] = record.LoadMs,
        ["unloadMs"] = record.UnloadMs is null ? null : JsonValue.Create(record.UnloadMs.Value),
        ["ok"] = record.Ok,
        ["code"] = record.Code
    };

    private static LocalAiMetricRecord? Parse(JsonNode? node)
    {
        if (node is not JsonObject obj) return null;
        var id = obj["id"]?.GetValue<string>();
        var at = obj["at"]?.GetValue<string>();
        var model = obj["model"]?.GetValue<string>();
        var profile = obj["profile"]?.GetValue<string>();
        if (id is null || at is null || model is null || profile is null) return null;
        long? unloadMs = obj["unloadMs"] is JsonValue unload && unload.TryGetValue<long>(out var ms) ? ms : null;
        return new LocalAiMetricRecord(
            id, at, model, profile,
            obj["warm"]?.GetValue<bool>() ?? false,
            obj["queueMs"]?.GetValue<long>() ?? 0,
            obj["loadMs"]?.GetValue<long>() ?? 0,
            unloadMs,
            obj["ok"]?.GetValue<bool>() ?? false,
            obj["code"]?.GetValue<string>());
    }
}
