using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Models;
using Mariliz.Application.Persistence;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure;

// A chave nunca passa por aqui. Arquivo ausente ou ilegível quer dizer "tudo no padrão" ao ler. Ao gravar, um arquivo
// travado faz a gravação falhar (tratá-lo como vazio apagaria as outras escolhas) e um conteúdo inválido vai para .corrupt-*.
public sealed class FileModelPreferences(string dataRoot) : IModelPreferences
{
    private readonly object _gate = new();
    private string FilePath => Path.Combine(dataRoot, "model-purposes.json");

    public IReadOnlyDictionary<string, string> Read()
    {
        lock (_gate) return ReadFile(forWrite: false);
    }

    public void Write(string purpose, string? model)
    {
        lock (_gate)
        {
            var current = new Dictionary<string, string>(ReadFile(forWrite: true), StringComparer.Ordinal);
            if (model is null) current.Remove(purpose);
            else current[purpose] = model;
            Save(current);
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            if (File.Exists(FilePath)) File.Delete(FilePath);
            var temp = FilePath + ".tmp";
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private Dictionary<string, string> ReadFile(bool forWrite)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(FilePath)) return result;
        try
        {
            if (JsonNode.Parse(File.ReadAllText(FilePath)) is not JsonObject document) return result;
            foreach (var (purpose, node) in document)
                if (ModelPurposes.Find(purpose) is not null && node is JsonValue value && value.TryGetValue<string>(out var model) && model.Length > 0)
                    result[purpose] = model;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            if (forWrite) AtomicFile.Quarantine(FilePath);
            result.Clear();
        }
        catch (Exception ex) when (!forWrite && ex is IOException or UnauthorizedAccessException)
        {
            result.Clear();
        }
        return result;
    }

    private void Save(Dictionary<string, string> choices)
    {
        if (choices.Count == 0)
        {
            Clear();
            return;
        }

        var document = new JsonObject();
        foreach (var (purpose, model) in choices.OrderBy(pair => pair.Key, StringComparer.Ordinal)) document[purpose] = model;
        AtomicFile.Write(FilePath, document.ToJsonString());
    }
}
