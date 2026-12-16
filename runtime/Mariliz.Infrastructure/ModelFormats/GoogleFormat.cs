using System.Net;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Models;

namespace Mariliz.Infrastructure.ModelFormats;

// O modelo vai no endereço, então só entra nele o que está na lista do provedor.
internal sealed class GoogleFormat : IModelFormat
{
    public Uri Url(ModelProvider provider, string model)
    {
        if (provider.Models.All(option => option.Id != model))
            throw new EngineException("MODEL_CHOICE_DENIED", "Esse modelo não está disponível neste provedor.");
        return new Uri($"{provider.Endpoint.AbsoluteUri.TrimEnd('/')}/{model}:generateContent");
    }

    public IModelStream? Stream(ModelProvider provider) => new GoogleStream();

    public Uri StreamUrl(ModelProvider provider, string model) =>
        new(Url(provider, model).AbsoluteUri.Replace(":generateContent", ":streamGenerateContent?alt=sse", StringComparison.Ordinal));

    public void Authenticate(HttpRequestMessage request, string key) => request.Headers.Add("x-goog-api-key", key);

    // Campos de JSON Schema que o Gemini recusa nas declarações de função.
    private static readonly HashSet<string> UnsupportedSchemaKeys = new(StringComparer.Ordinal) { "$schema", "$id", "additionalProperties", "$defs", "definitions" };

    public JsonObject Body(string model, ChatRequest request)
    {
        var layout = ChatLayout.Split(request.Messages);
        var generation = new JsonObject { ["maxOutputTokens"] = request.MaxTokens };
        if (request.JsonObject) generation["responseMimeType"] = "application/json";

        var body = new JsonObject
        {
            ["contents"] = Contents(layout.Conversation),
            ["generationConfig"] = generation
        };
        if (layout.System is not null)
            body["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = layout.System }) };
        if (request.OfferedTools.Count > 0)
            body["tools"] = new JsonArray(new JsonObject
            {
                ["functionDeclarations"] = new JsonArray([.. request.OfferedTools.Select(tool => (JsonNode)new JsonObject
                {
                    ["name"] = tool.Name, ["description"] = tool.Description, ["parameters"] = Schema(tool.InputSchema)
                })])
            });
        return body;
    }

    // O Gemini responde à chamada pelo nome da função, não por id: o nome sai da chamada que o resultado responde. Resultados
    // seguidos vão juntos numa vez do usuário, como a resposta a várias chamadas de uma vez.
    private static JsonArray Contents(IReadOnlyList<ChatMessage> conversation)
    {
        var names = conversation.SelectMany(m => m.ToolCalls ?? []).ToDictionary(call => call.Id, call => call.Name, StringComparer.Ordinal);
        var contents = new JsonArray();
        JsonArray? results = null;
        foreach (var message in conversation)
        {
            if (message.Role == ChatRoles.Tool)
            {
                if (results is null)
                {
                    results = [];
                    contents.Add(new JsonObject { ["role"] = "user", ["parts"] = results });
                }
                results.Add(new JsonObject
                {
                    ["functionResponse"] = new JsonObject
                    {
                        ["name"] = names.GetValueOrDefault(message.ToolCallId ?? "", ""),
                        ["response"] = new JsonObject { ["content"] = message.Content }
                    }
                });
                continue;
            }
            results = null;
            contents.Add(new JsonObject { ["role"] = message.Role == ChatRoles.Assistant ? "model" : "user", ["parts"] = Parts(message) });
        }
        return contents;
    }

    private static JsonNode Schema(JsonNode node) => node switch
    {
        JsonObject obj => new JsonObject(obj.Where(pair => !UnsupportedSchemaKeys.Contains(pair.Key))
            .Select(pair => KeyValuePair.Create(pair.Key, pair.Value is null ? null : Schema(pair.Value)))),
        JsonArray array => new JsonArray([.. array.Select(item => item is null ? null : Schema(item))]),
        _ => node.DeepClone()
    };

    private static JsonArray Parts(ChatMessage message)
    {
        var parts = new JsonArray();
        foreach (var image in message.Images ?? [])
            parts.Add(new JsonObject { ["inlineData"] = new JsonObject { ["mimeType"] = image.MimeType, ["data"] = Convert.ToBase64String(image.Data) } });
        if (message.Content.Length > 0 || message.ToolCalls is not { Count: > 0 }) parts.Add(new JsonObject { ["text"] = message.Content });
        foreach (var call in message.ToolCalls ?? [])
            parts.Add(new JsonObject { ["functionCall"] = new JsonObject { ["name"] = call.Name, ["args"] = call.Arguments.DeepClone() } });
        return parts;
    }

    // Sem candidato, o pedido foi barrado antes de gerar texto: não há resposta a devolver.
    public ModelReply Read(JsonObject document)
    {
        if (document["candidates"] is not JsonArray { Count: > 0 } candidates)
            throw new EngineException("MODEL_INVALID_RESPONSE", "O modelo respondeu fora do contrato.");

        var parts = candidates[0]?["content"]?["parts"] as JsonArray ?? [];
        var text = string.Concat(parts.OfType<JsonObject>().Select(part => part["text"]?.GetValue<string>() ?? ""));
        // Sem id do provedor, a chamada ganha um novo: único na conversa, para o resultado voltar à chamada certa.
        var calls = parts.OfType<JsonObject>().Select(part => part["functionCall"]).OfType<JsonObject>()
            .Select(call => new ChatToolCall(call["id"]?.GetValue<string>() ?? $"call-{Guid.NewGuid():N}", call["name"]?.GetValue<string>() ?? "",
                call["args"] is JsonObject args ? (JsonObject)args.DeepClone() : []))
            .ToList();
        var usage = document["usageMetadata"];
        var input = usage?["promptTokenCount"]?.GetValue<int>() ?? 0;
        // O raciocínio do modelo é saída cobrada, mas vem em campo à parte.
        var output = (usage?["candidatesTokenCount"]?.GetValue<int>() ?? 0) + (usage?["thoughtsTokenCount"]?.GetValue<int>() ?? 0);
        return new ModelReply(text, document["modelVersion"]?.GetValue<string>() ?? "", input, output, usage?["totalTokenCount"]?.GetValue<int>() ?? input + output,
            calls.Count > 0 ? calls : null);
    }

    // O Google responde 400, e não 401, a uma chave inválida.
    public bool RefusesKey(HttpStatusCode status, string body) =>
        status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
        || (status == HttpStatusCode.BadRequest && body.Contains("API_KEY_INVALID", StringComparison.Ordinal));
}
