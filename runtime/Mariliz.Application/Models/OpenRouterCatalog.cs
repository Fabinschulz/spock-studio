using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Mariliz.Application.Models;

// Parse puro do catálogo OpenRouter (GET /api/v1/models/user). Grátis = todo pricing zero; ids inválidos ou sem texto saem fora.
public static partial class OpenRouterCatalog
{
    private static readonly Regex ModelId = ModelIdPattern();

    public static bool IsFree(JsonNode? pricing)
    {
        if (pricing is not JsonObject fields) return false;
        if (!IsZero(fields["prompt"]) || !IsZero(fields["completion"])) return false;
        foreach (var entry in fields)
        {
            if (entry.Value is null) continue;
            if (!IsZero(entry.Value)) return false;
        }

        return true;
    }

    public static IReadOnlyList<ModelOption> Parse(string json)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            return [];
        }

        if (root?["data"] is not JsonArray data) return [];

        var models = new Dictionary<string, ModelOption>(StringComparer.Ordinal);
        foreach (var item in data)
        {
            if (item is not JsonObject row) continue;
            var id = row["id"]?.GetValue<string>();
            if (id is null || !ModelId.IsMatch(id)) continue;
            if (row["architecture"]?["output_modalities"] is JsonArray outputs
                && outputs.All(value => value?.GetValue<string>() != "text"))
                continue;

            var free = IsFree(row["pricing"]);
            var name = free ? $"{id} · Grátis" : id;
            models[id] = new ModelOption(id, name, free);
        }

        return models.Values.OrderBy(option => option.Id, StringComparer.Ordinal).ToList();
    }

    private static bool IsZero(JsonNode? value)
    {
        if (value is null) return false;
        var text = value.ToString();
        return ZeroPrice().IsMatch(text);
    }

    [GeneratedRegex(@"^[a-zA-Z0-9][a-zA-Z0-9._:/+-]{0,188}$")]
    private static partial Regex ModelIdPattern();

    [GeneratedRegex(@"^(0|0\.0+)$")]
    private static partial Regex ZeroPrice();
}
