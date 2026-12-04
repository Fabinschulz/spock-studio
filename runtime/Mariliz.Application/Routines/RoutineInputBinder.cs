using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Mariliz.Application.Routines;

/// <summary>
/// Resolve referências <c>${steps.&lt;id&gt;.&lt;caminho&gt;}</c> no input de um passo,
/// usando as saídas dos passos anteriores. Só valores escalares entram em strings;
/// caminhos que apontam para objetos/arrays substituem o nó inteiro quando o input é só a referência.
/// </summary>
public static partial class RoutineInputBinder
{
    private static readonly Regex Reference = StepReferencePattern();

    public static JsonObject Bind(JsonObject input, IReadOnlyDictionary<string, JsonNode?> outputs)
    {
        var clone = input.DeepClone()!.AsObject();
        BindNode(clone, outputs);
        return clone;
    }

    private static void BindNode(JsonNode? node, IReadOnlyDictionary<string, JsonNode?> outputs)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var key in obj.Select(pair => pair.Key).ToList())
                {
                    var child = obj[key];
                    if (child is JsonValue value && value.TryGetValue<string>(out var text) && text is not null)
                    {
                        obj[key] = ResolveString(text, outputs);
                        continue;
                    }
                    BindNode(child, outputs);
                }
                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    var child = array[i];
                    if (child is JsonValue value && value.TryGetValue<string>(out var text) && text is not null)
                    {
                        array[i] = ResolveString(text, outputs);
                        continue;
                    }
                    BindNode(child, outputs);
                }
                break;
        }
    }

    private static JsonNode? ResolveString(string text, IReadOnlyDictionary<string, JsonNode?> outputs)
    {
        var trimmed = text.Trim();
        var full = Reference.Match(trimmed);
        if (full.Success && full.Length == trimmed.Length)
            return ResolvePath(full.Groups[1].Value, full.Groups[2].Value, outputs)?.DeepClone() ?? JsonValue.Create("");

        return Reference.Replace(text, match =>
        {
            var node = ResolvePath(match.Groups[1].Value, match.Groups[2].Value, outputs);
            return node switch
            {
                null => "",
                JsonValue scalar when scalar.TryGetValue<string>(out var s) => s ?? "",
                JsonValue scalar when scalar.TryGetValue<bool>(out var b) => b ? "true" : "false",
                JsonValue scalar when scalar.TryGetValue<double>(out var n) => n.ToString(System.Globalization.CultureInfo.InvariantCulture),
                JsonValue scalar when scalar.TryGetValue<long>(out var l) => l.ToString(System.Globalization.CultureInfo.InvariantCulture),
                _ => node.ToJsonString()
            };
        });
    }

    private static JsonNode? ResolvePath(string stepId, string path, IReadOnlyDictionary<string, JsonNode?> outputs)
    {
        if (!outputs.TryGetValue(stepId, out var root) || root is null) return null;
        if (string.IsNullOrWhiteSpace(path)) return root;
        JsonNode? current = root;
        foreach (var segment in path.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (current is not JsonObject obj || !obj.TryGetPropertyValue(segment, out current))
                return null;
        }
        return current;
    }

    [GeneratedRegex(@"\$\{steps\.([A-Za-z0-9_-]+)\.([A-Za-z0-9_.-]+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex StepReferencePattern();
}
