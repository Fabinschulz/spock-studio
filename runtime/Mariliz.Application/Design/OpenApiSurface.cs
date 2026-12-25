using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Ideas;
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

    // O que muda o estado de algo ou dispara trabalho pesado: o nome da rota de ação diz (ativar, reprocessar, sincronizar, vincular em lote...).
    [GeneratedRegex(@"(^|[-_])(enable|disable|activate|deactivate|cancel|block|unblock|reprocess|redrive|retry|reset|sync|link|unlink|revoke|remove|delete|archive|close|approve|reject|resend|ativar|desativar|cancelar|bloquear|reprocessar|sincronizar|vincular|apagar|remover|excluir)", RegexOptions.IgnoreCase)]
    private static partial Regex ImpactWord();

    [GeneratedRegex(@"perfil|profile|conta|account|configura|settings|prefer", RegexOptions.IgnoreCase)]
    private static partial Regex SingletonName();

    /// <param name="IntegrationAreas">Áreas só de integração entre sistemas (sem chave de acesso, sem leitura): não são telas.</param>
    public sealed record Surface(IReadOnlyList<ResourceSignal> Resources, bool Authenticated, int Operations, IReadOnlyList<string>? IntegrationAreas = null)
    {
        public IReadOnlyList<string> Integrations => IntegrationAreas ?? [];
    }

    /// <summary>Nulo quando o texto não é um OpenAPI com caminhos (nada a contar).</summary>
    public static Surface? Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var root = Parse(text);
        if (root?["paths"] is not JsonObject paths || paths.Count == 0) return null;

        var byResource = new Dictionary<string, Builder>(StringComparer.OrdinalIgnoreCase);
        var operations = 0;
        var anySecured = false;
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
                var secured = IsSecured(root, op);
                anySecured |= secured;
                builder.Add(root, verb, rest, op, pathItem, secured);
            }
        }

        // Uma área sem nenhuma leitura e sem chave de acesso, num contrato em que as outras exigem chave, é entrada de outro sistema (evento, webhook, etiqueta): não tem tela.
        var integrations = new List<string>();
        var kept = new List<Builder>();
        foreach (var builder in byResource.Values.Where(builder => builder.Any))
        {
            if (anySecured && builder.AllOpen && !builder.HasRead) integrations.Add(builder.Title);
            else kept.Add(builder);
        }
        var authenticated = (root["components"]?["securitySchemes"] as JsonObject)?.Count > 0 || (root["security"] as JsonArray)?.Count > 0;
        return new Surface([.. kept.Select(builder => builder.Build())], authenticated, operations, integrations);
    }

    /// <summary>
    /// O cabeçalho da chave quando o contrato declara um único esquema de segurança e ele é apiKey em cabeçalho (OpenAPI 3 ou Swagger 2).
    /// Nulo nos outros casos: com mais de um esquema, ou de outro tipo, quem decide é a pessoa.
    /// </summary>
    public static string? ApiKeyHeader(string text)
    {
        var root = Parse(text);
        var schemes = (root?["components"] as JsonObject)?["securitySchemes"] as JsonObject ?? root?["securityDefinitions"] as JsonObject;
        if (schemes is not { Count: 1 } || schemes.First().Value is not JsonObject scheme) return null;
        if (Value("type") != "apiKey" || Value("in") != "header") return null;
        // O nome vai para o código gerado: só entra o que é nome de cabeçalho.
        var header = Value("name");
        return header is not null && header.Length <= ProjectScope.MaxHeader && ProjectScope.HeaderName.IsMatch(header) ? header : null;

        string? Value(string key) => scheme[key] is JsonValue value && value.TryGetValue<string>(out var content) ? content : null;
    }

    /// <summary>
    /// O parâmetro que as leituras exigem e que o contrato não deixa listar (tenant, empresa, unidade): sem ele nenhuma dessas telas mostra dado.
    /// </summary>
    /// <param name="Parameter">O nome como o contrato o escreve.</param>
    /// <param name="Resources">Os recursos cujas leituras pedem o parâmetro.</param>
    public sealed record Context(string Parameter, IReadOnlyList<string> Resources);

    public static Context? RequiredContext(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || Parse(text) is not { } root || root["paths"] is not JsonObject paths) return null;

        var reads = new List<(string Resource, IReadOnlyList<string> Parameters)>();
        var listable = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (path, item) in paths)
        {
            if (item is not JsonObject pathItem || pathItem["get"] is not JsonObject get) continue;
            var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(segment => segment != "api" && !VersionSegment().IsMatch(segment)).ToList();
            var firstStatic = segments.FindIndex(segment => !segment.StartsWith('{'));
            if (firstStatic < 0) continue;
            // Uma leitura sem parâmetro no caminho lista o que o último trecho nomeia: o contexto listável sai de uma escolha na própria tela.
            if (!segments.Any(segment => segment.StartsWith('{'))) listable.Add(Plain(segments[^1]));
            if (InfraSegments.Contains(segments[firstStatic].ToLowerInvariant())) continue;
            reads.Add((TitleOf(segments[firstStatic]), ContextCandidates(root, get, pathItem)));
        }

        var single = reads.Select(read => read.Resource).Distinct(StringComparer.Ordinal).Count() == 1;
        var best = reads.SelectMany(read => read.Parameters).Distinct(StringComparer.Ordinal)
            .Select(name => (Name: name, Stem: Plain(name)[..^2], Reads: reads.Where(read => read.Parameters.Contains(name)).ToList()))
            .Where(item => item.Stem.Length > 0 && !Plurals(item.Stem).Any(listable.Contains))
            .Where(item => item.Reads.Select(read => read.Resource).Distinct(StringComparer.Ordinal).Count() >= 2 && item.Reads.Count * 2 > reads.Count
                           || single && item.Reads.Count == reads.Count && !Plurals(item.Stem).Contains(Plain(item.Reads[0].Resource)))
            .OrderByDescending(item => item.Reads.Count).ThenBy(item => item.Name, StringComparer.Ordinal)
            .FirstOrDefault();
        if (best.Name is null) return null;

        var resources = reads.GroupBy(read => read.Resource, StringComparer.Ordinal)
            .Where(group => group.Count(read => read.Parameters.Contains(best.Name)) * 2 >= group.Count())
            .Select(group => group.Key).ToList();
        return new Context(best.Name, resources);

        static string Plain(string value) => value.Replace("-", "").Replace("_", "").Replace(" ", "").ToLowerInvariant();

        static string[] Plurals(string stem) => [stem, stem + "s", stem + "es", stem.EndsWith('y') ? stem[..^1] + "ies" : stem + "s"];
    }

    // Os identificadores que a leitura pede no caminho ou na query (o opcional declarado fica de fora): candidatos a contexto.
    private static IReadOnlyList<string> ContextCandidates(JsonObject root, JsonObject operation, JsonObject pathItem)
    {
        var names = new List<string>();
        foreach (var source in new[] { pathItem["parameters"], operation["parameters"] })
        {
            if (source is not JsonArray array) continue;
            foreach (var entry in array.OfType<JsonObject>())
            {
                var parameter = Resolve(root, entry);
                var place = Text(parameter["in"]).ToLowerInvariant();
                if (place is not ("query" or "path")) continue;
                if (place == "query" && Text(parameter["required"]).Equals("false", StringComparison.OrdinalIgnoreCase)) continue;
                var name = Text(parameter["name"]).Trim();
                // O nome vai para o código gerado: só identificador.
                if (ContextName().IsMatch(name) && !names.Contains(name)) names.Add(name);
            }
        }
        return names;
    }

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_]{0,40}(Id|ID|_id)$")]
    private static partial Regex ContextName();

    /// <summary>Os valores de texto dos enums do contrato (estados, tipos, códigos de erro): o que a tela precisa nomear em vez de mostrar cru.</summary>
    public static IReadOnlyList<string> Codes(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || Parse(text) is not { } root || root["paths"] is not JsonObject) return [];
        var codes = new List<string>();
        Walk(root);
        return codes;

        void Walk(JsonNode? node)
        {
            if (node is JsonArray list)
            {
                foreach (var item in list) Walk(item);
                return;
            }
            // O enum de um parâmetro de ordenação nomeia campos, não o que a pessoa lê.
            if (node is not JsonObject map || SortNames.Contains(Text(map["name"]).ToLowerInvariant())) return;
            if (map["enum"] is JsonArray values)
                foreach (var value in values.Select(Text))
                    if (codes.Count < MaxCodes && CodeValue().IsMatch(value) && value.ToLowerInvariant() is not ("asc" or "desc" or "true" or "false") && !codes.Contains(value))
                        codes.Add(value);
            foreach (var (key, child) in map)
                // Só o enum da própria ordenação fica de fora: um schema chamado Order não é ela.
                if (key is not ("enum" or "servers") && !key.StartsWith("x-", StringComparison.Ordinal)
                    && !(SortNames.Contains(key.ToLowerInvariant()) && child is JsonObject leaf && leaf["enum"] is not null))
                    Walk(child);
        }
    }

    private const int MaxCodes = 120;

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_\-]{1,59}$")]
    private static partial Regex CodeValue();

    private static string TitleOf(string name) => char.ToUpperInvariant(name[0]) + name[1..].Replace('-', ' ').Replace('_', ' ');

    // A operação exige chave quando declara segurança com algum esquema, ou quando herda a do contrato; "security: []" a abre.
    private static bool IsSecured(JsonObject root, JsonObject operation)
    {
        var own = operation["security"] as JsonArray;
        var declared = own ?? root["security"] as JsonArray;
        return declared is not null && declared.OfType<JsonObject>().Any(requirement => requirement.Count > 0);
    }

    private sealed class Builder(string name)
    {
        private bool _list, _detail, _update, _delete, _itemScoped, _collectionPost, _postBody;
        private int _fields, _relations, _filters, _postFields, _postRelations, _taskLists, _actions, _impact, _actionFields;
        private bool _paginated;
        private readonly HashSet<string> _children = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _words = new(StringComparer.OrdinalIgnoreCase);
        private int _total;

        private int _open;

        public bool AllOpen => _open == _total;

        public bool HasRead => _list || _taskLists > 0;

        public bool Any => _list || _detail || _update || _delete || _collectionPost || _taskLists > 0 || _actions > 0 || _children.Count > 0;

        public string Title => TitleOf(name);

        public void Add(JsonObject root, string verb, List<string> rest, JsonObject operation, JsonObject pathItem, bool secured)
        {
            _total++;
            if (!secured) _open++;
            foreach (var segment in rest.Where(segment => !segment.StartsWith('{'))) _words.Add(segment);

            if (rest.Count == 0)
            {
                if (verb == "get") ReadList(root, operation, pathItem, collection: true);
                else if (verb == "post")
                {
                    // Só vira cadastro se a área também lê ou tem item (POST sozinho na raiz é uma ação com formulário); a decisão fica para Build.
                    _collectionPost = true;
                    (_postFields, _postRelations, _postBody) = Body(root, operation, _postFields, _postRelations);
                }
                return;
            }
            if (rest.Count == 1 && rest[0].StartsWith('{'))
            {
                if (verb == "get") _detail = true;
                else if (verb is "put" or "patch") Form(root, operation);
                else if (verb == "delete") _delete = true;
                return;
            }
            // /recurso/{id}/filho: uma lista filha do item (abas na página de detalhe).
            if (rest.Count >= 2 && rest[0].StartsWith('{') && !rest[1].StartsWith('{') && verb == "get")
            {
                _children.Add(rest[1]);
                _itemScoped = true;
                return;
            }
            // Rota de tarefa: /recurso/consulta (leitura própria, como pedidos não importados) e o que muda algo (ativar, reprocessar, sincronizar).
            var scoped = rest.Any(segment => segment.StartsWith('{'));
            _itemScoped |= scoped;
            if (verb == "get")
            {
                if (scoped) _children.Add(rest.Last(segment => !segment.StartsWith('{')));
                else
                {
                    _taskLists++;
                    ReadList(root, operation, pathItem, collection: false);
                }
                return;
            }
            _actions++;
            var tail = rest.LastOrDefault(segment => !segment.StartsWith('{')) ?? "";
            var (fields, _, hasBody) = Body(root, operation, 0, 0);
            if (hasBody) _actionFields = Math.Max(_actionFields, fields);
            if (IsImpact(verb, tail, hasBody)) _impact++;
        }

        private void ReadList(JsonObject root, JsonObject operation, JsonObject pathItem, bool collection)
        {
            if (collection) _list = true;
            var parameters = Parameters(root, operation, pathItem);
            _paginated |= parameters.Any(parameter => PagingNames.Contains(parameter));
            _filters = Math.Max(_filters, parameters.Count(parameter => !PagingNames.Contains(parameter) && !SortNames.Contains(parameter)));
        }

        // Apagar, mudar o estado de algo (ativar, desativar, reprocessar, sincronizar, vincular em lote) e qualquer ação sem corpo, que não tem o que preencher: pedem confirmação.
        private static bool IsImpact(string verb, string tail, bool hasBody) =>
            verb == "delete" || ImpactWord().IsMatch(tail) || (verb == "post" && !hasBody);

        private void Form(JsonObject root, JsonObject operation)
        {
            _update = true;
            var (fields, relations, _) = Body(root, operation, _fields, _relations);
            _fields = fields;
            _relations = relations;
        }

        private static (int Fields, int Relations, bool HasBody) Body(JsonObject root, JsonObject operation, int fields, int relations)
        {
            var schema = operation["requestBody"]?["content"]?["application/json"]?["schema"] as JsonObject
                         ?? (operation["requestBody"]?["content"] as JsonObject)?.Select(pair => pair.Value?["schema"]).OfType<JsonObject>().FirstOrDefault();
            if (schema is null) return (fields, relations, operation["requestBody"] is not null);
            var (count, related) = Count(root, schema, 0);
            return (Math.Max(fields, count), Math.Max(relations, related), true);
        }

        public ResourceSignal Build()
        {
            // POST na raiz é cadastro quando há lista ou item do mesmo recurso; sem eles é uma ação que abre um formulário.
            var create = _collectionPost && (_list || _detail || _update || _delete);
            var actions = _actions + (_collectionPost && !create ? 1 : 0);
            var impact = _impact + (_collectionPost && !create && !_postBody ? 1 : 0);
            var actionFields = _collectionPost && !create && _postBody ? Math.Max(_actionFields, _postFields) : _actionFields;
            var fields = create ? Math.Max(_fields, _postFields) : _fields;
            var relations = create ? Math.Max(_relations, _postRelations) : _relations;

            var list = _list || _taskLists > 0;
            var singleton = SingletonName().IsMatch(name) && !_detail;
            var workspace = !list && (actions > 0 || _children.Count > 0 || _itemScoped);
            var aliases = _words.Concat(_children).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return new ResourceSignal(Title, List: list && !singleton, Detail: _detail || (_taskLists > 0 && !_list) || workspace, Create: create, Update: _update || (singleton && create),
                Delete: _delete, Fields: fields > 0 ? fields : null, Filters: _filters, Paginated: _paginated, Relations: relations, ChildCollections: _children.Count, Singleton: singleton,
                Source: SignalSources.Contract, ReadViews: (_list ? 1 : 0) + _taskLists, Actions: actions, ImpactActions: impact, ActionFields: actionFields, Workspace: workspace, Aliases: aliases);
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
