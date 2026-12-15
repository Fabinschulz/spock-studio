using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Models.Local;
using Mariliz.Application.Persistence;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure.Local;

// Só o nome do catálogo, nunca texto livre. Arquivo ilegível ou nome que saiu do catálogo = sem escolha.
public sealed class FileLocalModelSelection(string dataRoot) : ILocalModelSelection
{
    private readonly object _gate = new();
    private string FilePath => Path.Combine(dataRoot, "models", "local", "selection.json");

    public string? Read()
    {
        lock (_gate)
        {
            if (!File.Exists(FilePath)) return null;
            try
            {
                var modelRef = (JsonNode.Parse(File.ReadAllText(FilePath)) as JsonObject)?["model"]?.GetValue<string>();
                return LocalModelCatalog.Find(modelRef)?.Ref;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException)
            {
                return null;
            }
        }
    }

    public void Write(string modelRef)
    {
        lock (_gate)
        {
            if (LocalModelCatalog.Find(modelRef) is null) throw new InvalidOperationException("Modelo local fora do catálogo.");
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            AtomicFile.Write(FilePath, new JsonObject { ["model"] = modelRef }.ToJsonString());
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            if (File.Exists(FilePath)) File.Delete(FilePath);
        }
    }
}
