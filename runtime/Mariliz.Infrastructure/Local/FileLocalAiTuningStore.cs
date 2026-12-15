using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Models.Local;
using Mariliz.Application.Persistence;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure.Local;

// <dataRoot>/local-ai/tuning.json: um passo aprendido por ref do catalogo.
public sealed class FileLocalAiTuningStore(string dataRoot) : ILocalAiTuningStore
{
    private readonly object _gate = new();
    private string FilePath => Path.Combine(dataRoot, "local-ai", "tuning.json");

    public string? ReadStep(string modelRef)
    {
        lock (_gate)
        {
            var root = ReadObject();
            var step = (root[modelRef] as JsonObject)?["step"]?.GetValue<string>();
            return LlamaStartSteps.IsKnown(step) ? step : null;
        }
    }

    public void WriteStep(string modelRef, string step, int contextSize)
    {
        if (!LlamaStartSteps.IsKnown(step) || LocalModelCatalog.Find(modelRef) is null) return;
        lock (_gate)
        {
            var root = ReadObject();
            root[modelRef] = new JsonObject
            {
                ["step"] = step,
                ["contextSize"] = contextSize,
                ["updatedAt"] = DateTimeOffset.UtcNow.ToString("O")
            };
            Persist(root);
        }
    }

    public void Clear(string? modelRef = null)
    {
        lock (_gate)
        {
            if (modelRef is null)
            {
                Persist(new JsonObject());
                return;
            }

            var root = ReadObject();
            root.Remove(modelRef);
            Persist(root);
        }
    }

    private JsonObject ReadObject()
    {
        if (!File.Exists(FilePath)) return new JsonObject();
        try
        {
            return JsonNode.Parse(File.ReadAllText(FilePath)) as JsonObject ?? new JsonObject();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException
                                   or InvalidOperationException or FormatException)
        {
            return new JsonObject();
        }
    }

    private void Persist(JsonObject root)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        AtomicFile.Write(FilePath, root.ToJsonString());
    }
}
