using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Mariliz.Application.Models;

namespace Mariliz.Infrastructure.ModelFormats;

internal sealed class OpenAiFormat : IModelFormat
{
    public Uri Url(ModelProvider provider, string model) => provider.Endpoint;

    // Os compatíveis e o motor local seguem de uma vez: nem todo servidor compatível aceita stream_options, e sem ele o uso não volta.
    public IModelStream? Stream(ModelProvider provider) => provider.Id == ModelProviders.OpenAi.Id ? new OpenAiStream() : null;

    // O modelo local não tem chave: sem ela não há o que mandar, e um "Bearer" vazio seria um cabeçalho inválido.
    public void Authenticate(HttpRequestMessage request, string key)
    {
        if (key.Length > 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
    }

    public JsonObject Body(string model, ChatRequest request)
    {
        var body = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = request.MaxTokens,
            ["messages"] = new JsonArray([.. request.Messages.Select(Message)])
        };
        if (request.JsonObject) body["response_format"] = new JsonObject { ["type"] = "json_object" };
        if (request.OfferedTools.Count > 0)
            body["tools"] = new JsonArray([.. request.OfferedTools.Select(tool => (JsonNode)new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = tool.Name, ["description"] = tool.Description, ["parameters"] = tool.InputSchema.DeepClone()
                }
            })]);
        return body;
    }

    private static JsonNode Message(ChatMessage message)
    {
        if (message.Role == ChatRoles.Tool)
            return new JsonObject { ["role"] = "tool", ["tool_call_id"] = message.ToolCallId, ["content"] = message.Content };
        if (message.ToolCalls is not { Count: > 0 } calls)
            return new JsonObject { ["role"] = message.Role, ["content"] = Content(message) };
        // Os argumentos vão como texto JSON, como o provedor os devolve.
        return new JsonObject
        {
            ["role"] = "assistant",
            ["content"] = message.Content.Length > 0 ? message.Content : null,
            ["tool_calls"] = new JsonArray([.. calls.Select(call => (JsonNode)new JsonObject
            {
                ["id"] = call.Id,
                ["type"] = "function",
                ["function"] = new JsonObject { ["name"] = call.Name, ["arguments"] = call.Arguments.ToJsonString() }
            })])
        };
    }

    // Com imagem, o conteúdo vira uma lista de partes: o texto e cada imagem como data URI.
    private static JsonNode Content(ChatMessage message)
    {
        if (message.Images is not { Count: > 0 } images) return message.Content;
        var parts = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = message.Content } };
        foreach (var image in images)
            parts.Add(new JsonObject
            {
                ["type"] = "image_url",
                ["image_url"] = new JsonObject { ["url"] = $"data:{image.MimeType};base64,{Convert.ToBase64String(image.Data)}" }
            });
        return parts;
    }

    public ModelReply Read(JsonObject document)
    {
        var message = document["choices"]?[0]?["message"];
        var content = message?["content"]?.GetValue<string>() ?? "";
        var version = document["model"]?.GetValue<string>() ?? "";
        var input = document["usage"]?["prompt_tokens"]?.GetValue<int>() ?? 0;
        var output = document["usage"]?["completion_tokens"]?.GetValue<int>() ?? 0;
        var total = document["usage"]?["total_tokens"]?.GetValue<int>() ?? input + output;
        var calls = message?["tool_calls"] is JsonArray requested ? requested.OfType<JsonObject>().Select(Call).ToList() : [];
        return new ModelReply(content, version, input, output, total, calls.Count > 0 ? calls : null);
    }

    // Argumentos que não são um objeto JSON tornam a resposta inválida (o transporte converte a exceção).
    private static ChatToolCall Call(JsonObject call)
    {
        var function = call["function"];
        var raw = function?["arguments"]?.GetValue<string>();
        JsonObject arguments = string.IsNullOrWhiteSpace(raw) ? [] : JsonNode.Parse(raw) as JsonObject
            ?? throw new FormatException("Argumentos de ferramenta fora de um objeto JSON.");
        return new ChatToolCall(call["id"]?.GetValue<string>() ?? "", function?["name"]?.GetValue<string>() ?? "", arguments);
    }
}
