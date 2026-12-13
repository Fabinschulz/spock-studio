using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Mariliz.Application.Models;

namespace Mariliz.Infrastructure.ModelFormats;

internal sealed class OpenAiFormat : IModelFormat
{
    public Uri Url(ModelProvider provider, string model) => provider.Endpoint;

    // O modelo local não tem chave: sem ela não há o que mandar, e um "Bearer" vazio seria um cabeçalho inválido.
    public void Authenticate(HttpRequestMessage request, string key)
    {
        if (key.Length > 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
    }

    public JsonObject Body(string model, IReadOnlyList<ChatMessage> messages, int maxTokens, bool jsonObject)
    {
        var body = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = maxTokens,
            ["messages"] = new JsonArray(messages.Select(m => (JsonNode)new JsonObject { ["role"] = m.Role, ["content"] = Content(m) }).ToArray())
        };
        if (jsonObject) body["response_format"] = new JsonObject { ["type"] = "json_object" };
        return body;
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
        var content = document["choices"]?[0]?["message"]?["content"]?.GetValue<string>() ?? "";
        var version = document["model"]?.GetValue<string>() ?? "";
        var input = document["usage"]?["prompt_tokens"]?.GetValue<int>() ?? 0;
        var output = document["usage"]?["completion_tokens"]?.GetValue<int>() ?? 0;
        var total = document["usage"]?["total_tokens"]?.GetValue<int>() ?? input + output;
        return new ModelReply(content, version, input, output, total);
    }
}
