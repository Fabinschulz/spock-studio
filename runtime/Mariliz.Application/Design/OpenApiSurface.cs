using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using YamlDotNet.Serialization;

namespace Mariliz.Application.Design;

/// <summary>
/// O que o contrato da API (OpenAPI 3 em JSON ou YAML) diz de cada recurso e que decide a interface: quais operações existem (lista, detalhe, criar,
/// editar, apagar), quantos campos o formulário tem, quantos filtros a lista aceita, se há paginação e quantas subcoleções o item tem. Só lê o texto
/// que recebe: o motor não baixa o contrato.
/// </summary>
internal static partial class OpenApiSurface
{
    private static readonly string[] PagingNames = ["page", "pagenumber", "pagesize", "size", "limit", "offset", "skip", "take", "cursor", "pageindex", "perpage"];
    private static readonly string[] SortNames = ["orderby", "sort", "sortby", "order", "direction", "sortorder", "sortdirection"];
    private static readonly string[] SkippedFields = ["id", "createdat", "updatedat", "created", "updated", "deletedat", "version", "rowversion"];
    private static readonly string[] InfraSegments = ["auth", "authentication", "token", "tokens", "login", "logout", "health", "healthz", "ping", "status", "swagger", "openapi", "docs", "version", "metrics", "me"];

    [GeneratedRegex(@"^v\d+(\.\d+)?$", RegexOptions.IgnoreCase)]
    private static partial Regex VersionSegment();

    [GeneratedRegex(@"perfil|profile|conta|account|configura|settings|prefer", RegexOptions.IgnoreCase)]
    private static partial Regex SingletonName();

    public sealed record Surface(IReadOnlyList<ResourceSignal> Resources, bool Authenticated, int Operations);

    /// <summary>Nulo quando o texto não é um OpenAPI com caminhos (nada a contar).</summary>
    public static Surface? Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var root = Parse(text);
        if (root?["paths"] is not JsonObject paths || paths.Count == 0) return null;

        var byResource = new Dictionary<string, Builder>(StringComparer.OrdinalIgnoreCase);
        var operations = 0;
        foreach (var (path, item) in paths)
        {
            if (item is not JsonObject pathItem) continue;
            var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(segment => segment != "api" && !VersionSegment().IsMatch(segment)).ToList();
            var firstStatic = segments.FindIndex(segment => !segment.StartsWith('{'));
            if (firstStatic < 0 || InfraSegments.Contains(segments[firstStatic].ToLowerInvariant())) continue;
            var name = segments[firstStatic];
            if (!byResource.TryGetValue(name, out var builder)) byResource[name] = builder = new Builder(name);

            var rest = segments.Skip(firstStatic + 1).ToList();
            foreach (var (method, operation) in pathItem)
            {
                if (operation is not JsonObject op) continue;
                var verb = method.ToLowerInvariant();
                if (verb is not ("get" or "post" or "put" or "patch" or "delete")) continue;
                operations++;
                builder.Add(root, verb, rest, op, pathItem);
            }
        }

        var resources = byResource.Values.Where(builder => builder.Any).Select(builder => builder.Build()).ToList();
        var authenticated = (root["components"]?["securitySchemes"] as JsonObject)?.Count > 0 || (root["security"] as JsonArray)?.Count > 0;
        return new Surface(resources, authenticated, operations);
    }

    private sealed class Builder(string name)
    {
        private bool _list, _detail, _create, _update, _delete;
        private int _fields, _relations, _filters;
        private bool _paginated;
        private readonly HashSet<string> _children = new(StringComparer.OrdinalIgnoreCase);

        public bool Any => _list || _detail || _create || _update || _delete;

        public void Add(JsonObject root, string verb, List<string> rest, JsonObject operation, JsonObject pathItem)
        {
            if (rest.Count == 0)
            {
                if (verb == "get")
                {
                    _list = true;
                    var parameters = Parameters(root, operation, pathItem);
                    _paginated |= parameters.Any(parameter => PagingNames.Contains(parameter));
                    _filters = Math.Max(_filters, parameters.Count(parameter => !PagingNames.Contains(parameter) && !SortNames.Contains(parameter)));
                }
                else if (verb == "post") Form(root, operation, create: true);
                return;
            }
            if (rest.Count == 1 && rest[0].StartsWith('{'))
            {
                if (verb == "get") _detail = true;
                else if (verb is "put" or "patch") Form(root, operation, create: false);
                else if (verb == "delete") _delete = true;
                return;
            }
            // /recurso/{id}/filho: uma lista filha do item (abas na página de detalhe). Ações (POST /recurso/{id}/encerrar) não contam.
            if (rest.Count >= 2 && rest[0].StartsWith('{') && !rest[1].StartsWith('{') && verb == "get") _children.Add(rest[1]);
        }

        private void Form(JsonObject root, JsonObject operation, bool create)
        {
            if (create) _create = true; else _update = true;
            var schema = operation["requestBody"]?["content"]?["application/json"]?["schema"] as JsonObject
                         ?? (operation["requestBody"]?["content"] as JsonObject)?.Select(pair => pair.Value?["schema"]).OfType<JsonObject>().FirstOrDefault();
            if (schema is null) return;
            var (fields, relations) = Count(root, schema, 0);
            _fields = Math.Max(_fields, fields);
            _relations = Math.Max(_relations, relations);
        }

        public ResourceSignal Build()
        {
            var singleton = SingletonName().IsMatch(name) && !_detail;
            var title = char.ToUpperInvariant(name[0]) + name[1..].Replace('-', ' ').Replace('_', ' ');
            return new ResourceSignal(title, List: _list && !singleton, Detail: _detail, Create: _create, Update: _update || (singleton && _create), Delete: _delete,
                Fields: _fields > 0 ? _fields : null, Filters: _filters, Paginated: _paginated, Relations: _relations, ChildCollections: _children.Count, Singleton: singleton,
                Source: SignalSources.Contract);
        }
    }

    private static List<string> Parameters(JsonObject root, JsonObject operation, JsonObject pathItem)
    {
        var names = new List<string>();
        foreach (var source in new[] { pathItem["parameters"], operation["parameters"] })
        {
            if (source is not JsonArray array) continue;
            foreach (var entry in array.OfType<JsonObject>())
            {
                var parameter = Resolve(root, entry);
                if (!string.Equals(Text(parameter["in"]), "query", StringComparison.OrdinalIgnoreCase)) continue;
                var parameterName = Text(parameter["name"]).Trim().ToLowerInvariant();
                if (parameterName.Length > 0 && !names.Contains(parameterName)) names.Add(parameterName);
            }
        }
        return names;
    }

    // Campos que a pessoa preenche (sem o id e sem o que o servidor escreve) e relações com outros recursos (chaves estrangeiras e objetos aninhados).
    private static (int Fields, int Relations) Count(JsonObject root, JsonObject schema, int depth)
    {
        var resolved = Resolve(root, schema);
        var properties = new Dictionary<string, JsonObject>(StringComparer.OrdinalIgnoreCase);
        Collect(root, resolved, properties, depth);
        var fields = 0;
        var relations = 0;
        foreach (var (propertyName, property) in properties)
        {
            if (SkippedFields.Contains(propertyName.ToLowerInvariant()) || Text(property["readOnly"]).Equals("true", StringComparison.OrdinalIgnoreCase)) continue;
            fields++;
            var lower = propertyName.ToLowerInvariant();
            var reference = property["$ref"] is not null || property["items"]?["$ref"] is not null;
            if (lower.EndsWith("id", StringComparison.Ordinal) && lower.Length > 2 || lower.EndsWith("_id", StringComparison.Ordinal) || reference) relations++;
        }
        return (fields, relations);
    }

    private static void Collect(JsonObject root, JsonObject schema, Dictionary<string, JsonObject> properties, int depth)
    {
        if (depth > 6) return;
        if (schema["properties"] is JsonObject own)
            foreach (var (name, value) in own)
                if (value is JsonObject property) properties[name] = property;
        if (schema["allOf"] is JsonArray all)
            foreach (var part in all.OfType<JsonObject>()) Collect(root, Resolve(root, part), properties, depth + 1);
    }

    private static JsonObject Resolve(JsonObject root, JsonObject node)
    {
        var current = node;
        for (var hops = 0; hops < 8 && Text(current["$ref"]) is { Length: > 0 } reference && reference.StartsWith("#/", StringComparison.Ordinal); hops++)
        {
            JsonNode? target = root;
            foreach (var part in reference[2..].Split('/')) target = (target as JsonObject)?[part.Replace("~1", "/").Replace("~0", "~")];
            if (target is not JsonObject next) break;
            current = next;
        }
        return current;
    }

    private static string Text(JsonNode? node) => node is JsonValue value ? value.ToString() : "";

    private static JsonObject? Parse(string text)
    {
        try
        {
            var trimmed = text.TrimStart();
            if (trimmed.StartsWith('{')) return JsonNode.Parse(text) as JsonObject;
            var graph = new DeserializerBuilder().Build().Deserialize<object>(text);
            return ToNode(graph) as JsonObject;
        }
        catch (Exception ex) when (ex is JsonException or YamlDotNet.Core.YamlException or InvalidCastException or ArgumentException)
        {
            return null;
        }
    }

    // O YAML do OpenAPI vira o mesmo grafo do JSON; escalares ficam texto (só nomes e contagens importam, e "true" vale como a chave booleana).
    private static JsonNode? ToNode(object? value) => value switch
    {
        null => null,
        IDictionary<object, object> map => new JsonObject(map.Select(pair => KeyValuePair.Create(Convert.ToString(pair.Key) ?? "", ToNode(pair.Value)))),
        IEnumerable<object> list => new JsonArray(list.Select(ToNode).ToArray()),
        _ => JsonValue.Create(Convert.ToString(value))
    };
}
