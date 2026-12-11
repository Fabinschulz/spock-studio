using System.Text.Json.Nodes;

namespace Mariliz.Application.Mcp;

// Peças dos outputSchema das ferramentas. Todo campo de um objeto é obrigatório e vai explícito (nulo quando não se aplica):
// quem lê o JSON não precisa adivinhar se a chave faltou ou se não havia valor. A exceção são os campos acrescentados a um contrato
// que já existia (Object, parâmetro optional): o contrato só ganha campos opcionais.
internal static class McpSchema
{
    public static JsonObject Text(string description) => new() { ["type"] = "string", ["description"] = description };

    public static JsonObject NullableText(string description) => new() { ["type"] = new JsonArray("string", "null"), ["description"] = description };

    public static JsonObject Flag(string description) => new() { ["type"] = "boolean", ["description"] = description };

    public static JsonObject Count(string description) => new() { ["type"] = "integer", ["minimum"] = 0, ["description"] = description };

    public static JsonObject NullableCount(string description) => new() { ["type"] = new JsonArray("integer", "null"), ["minimum"] = 0, ["description"] = description };

    public static JsonObject Strings(string description) => new()
    {
        ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = description
    };

    public static JsonObject Enum(string description, params string[] values) =>
        new() { ["type"] = "string", ["enum"] = new JsonArray(values.Select(value => (JsonNode)value).ToArray()), ["description"] = description };

    // ``optional``: campos acrescentados depois que o contrato já existia. Seguem declarados e a ferramenta os envia sempre, mas quem
    // valida um JSON do contrato antigo não os exige.
    public static JsonObject Object(string description, JsonObject properties, bool nullable = false, params string[] optional) => new()
    {
        ["type"] = nullable ? new JsonArray("object", "null") : "object",
        ["description"] = description,
        ["required"] = new JsonArray(properties.Select(pair => pair.Key).Where(key => !optional.Contains(key)).Select(key => (JsonNode)key).ToArray()),
        ["properties"] = properties,
        ["additionalProperties"] = false
    };

    public static JsonObject List(JsonObject item, string description) => new() { ["type"] = "array", ["items"] = item, ["description"] = description };

    public static JsonObject Root(JsonObject properties) => new()
    {
        ["type"] = "object",
        ["required"] = new JsonArray(properties.Select(pair => (JsonNode)pair.Key).ToArray()),
        ["properties"] = properties,
        ["additionalProperties"] = false
    };

    public static JsonArray StringArray(IEnumerable<string> items) => new(items.Select(item => (JsonNode)item).ToArray());

    // Um item da lista de verificações que as ferramentas de conferência devolvem.
    public static JsonObject Checks(string description) => List(Object("Uma verificação.", new JsonObject
    {
        ["description"] = Text("O que foi conferido."),
        ["passed"] = Flag("Passou."),
        ["detail"] = NullableText("O motivo, quando falhou.")
    }), description);

    public static JsonObject CheckItem(string description, bool passed, string? detail) =>
        new() { ["description"] = description, ["passed"] = passed, ["detail"] = detail };
}
