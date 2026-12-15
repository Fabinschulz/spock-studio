using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Models;
using Mariliz.Application.Persistence;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure;

// Último catálogo OpenRouter descoberto. Arquivo ilegível = sem cache (volta à lista estática).
public sealed class FileOpenRouterCatalogCache(string dataRoot) : IOpenRouterCatalogCache
{
    private readonly object _gate = new();
    private string FilePath => Path.Combine(dataRoot, "models", ModelProviders.Compatible.Id, "openrouter-catalog.json");

    public IReadOnlyList<ModelOption>? Read()
    {
        lock (_gate)
        {
            if (!File.Exists(FilePath)) return null;
            try
            {
                if (JsonNode.Parse(File.ReadAllText(FilePath)) is not JsonObject root
                    || root["models"] is not JsonArray rows)
                    return null;

                var models = new List<ModelOption>();
                foreach (var row in rows)
                {
                    if (row is not JsonObject item) continue;
                    var id = item["id"]?.GetValue<string>();
                    var name = item["name"]?.GetValue<string>();
                    if (id is not { Length: > 0 } || name is not { Length: > 0 }) continue;
                    var free = item["free"]?.GetValue<bool>() ?? false;
                    models.Add(new ModelOption(id, name, free));
                }

                return models.Count == 0 ? null : models;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException
                                       or InvalidOperationException or FormatException)
            {
                return null;
            }
        }
    }

    public void Write(IReadOnlyList<ModelOption> models)
    {
        lock (_gate)
        {
            if (models.Count == 0) return;
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var rows = new JsonArray();
            foreach (var model in models)
            {
                var row = new JsonObject { ["id"] = model.Id, ["name"] = model.Name };
                if (model.Free) row["free"] = true;
                rows.Add(row);
            }

            AtomicFile.Write(FilePath, new JsonObject { ["models"] = rows }.ToJsonString());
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
}
