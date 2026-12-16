using System.Text.Json.Nodes;
using Mariliz.Application.Models;

namespace Mariliz.Infrastructure.ModelFormats;

// A Anthropic não tem modo de resposta em JSON: o pedido vai na instrução, e a cerca de código em volta da resposta é tirada pelo transporte.
internal sealed class AnthropicFormat : IModelFormat
{
    public const string Version = "2023-06-01";

    public Uri Url(ModelProvider provider, string model) => provider.Endpoint;

    public IModelStream? Stream(ModelProvider provider) => new AnthropicStream();

    public void Authenticate(HttpRequestMessage request, string key)
    {
        request.Headers.Add("x-api-key", key);
        request.Headers.Add("anthropic-version", Version);
    }

    public JsonObject Body(string model, ChatRequest request)
    {
        var layout = request.JsonObject ? ChatLayout.Split(request.Messages, JsonInstruction.Text) : ChatLayout.Split(request.Messages);
        var body = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = request.MaxTokens,
            ["messages"] = Messages(layout.Conversation)
        };
        if (layout.System is not null) body["system"] = layout.System;
        if (request.OfferedTools.Count > 0)
            body["tools"] = new JsonArray([.. request.OfferedTools.Select(tool => (JsonNode)new JsonObject
            {
                ["name"] = tool.Name, ["description"] = tool.Description, ["input_schema"] = tool.InputSchema.DeepClone()
            })]);
        return body;
    }

    // Os resultados de ferramenta vão como blocos tool_result numa mensagem do usuário; vários seguidos viram uma mensagem só,
    // porque a resposta a uma vez com várias chamadas tem de vir junta.
    private static JsonArray Messages(IReadOnlyList<ChatMessage> conversation)
    {
        var messages = new JsonArray();
        JsonArray? results = null;
        foreach (var message in conversation)
        {
            if (message.Role == ChatRoles.Tool)
            {
                if (results is null)
                {
                    results = [];
                    messages.Add(new JsonObject { ["role"] = "user", ["content"] = results });
                }
                results.Add(new JsonObject { ["type"] = "tool_result", ["tool_use_id"] = message.ToolCallId, ["content"] = message.Content });
                continue;
            }
            results = null;
            messages.Add(new JsonObject
            {
                ["role"] = message.Role == ChatRoles.Assistant ? "assistant" : "user",
                ["content"] = message.ToolCalls is { Count: > 0 } calls ? Calls(message.Content, calls) : Content(message)
            });
        }
        return messages;
    }

    private static JsonArray Calls(string text, IReadOnlyList<ChatToolCall> calls)
    {
        var blocks = new JsonArray();
        if (text.Length > 0) blocks.Add(new JsonObject { ["type"] = "text", ["text"] = text });
        foreach (var call in calls)
            blocks.Add(new JsonObject { ["type"] = "tool_use", ["id"] = call.Id, ["name"] = call.Name, ["input"] = call.Arguments.DeepClone() });
        return blocks;
    }

    // Com imagem, o conteúdo vira blocos: as imagens primeiro e o texto depois, como a documentação do provedor recomenda.
    private static JsonNode Content(ChatMessage message)
    {
        if (message.Images is not { Count: > 0 } images) return message.Content;
        var blocks = new JsonArray();
        foreach (var image in images)
            blocks.Add(new JsonObject
            {
                ["type"] = "image",
                ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = image.MimeType, ["data"] = Convert.ToBase64String(image.Data) }
            });
        blocks.Add(new JsonObject { ["type"] = "text", ["text"] = message.Content });
        return blocks;
    }

    public ModelReply Read(JsonObject document)
    {
        var content = document["content"] is JsonArray blocks
            ? string.Concat(blocks.OfType<JsonObject>().Where(b => b["type"]?.GetValue<string>() == "text").Select(b => b["text"]?.GetValue<string>() ?? ""))
            : "";
        var version = document["model"]?.GetValue<string>() ?? "";
        // O que entrou no cache vem em campos próprios e não está em input_tokens: sem somar, o teto de tokens e o uso mostrado
        // ficam abaixo do que foi gasto (o gateway chegou a devolver 5 de entrada com 42 gravados no cache).
        var usage = document["usage"];
        var input = Count(usage?["input_tokens"]) + Count(usage?["cache_creation_input_tokens"]) + Count(usage?["cache_read_input_tokens"]);
        var output = Count(usage?["output_tokens"]);
        var calls = document["content"] is JsonArray all
            ? all.OfType<JsonObject>().Where(b => b["type"]?.GetValue<string>() == "tool_use")
                .Select(b => new ChatToolCall(b["id"]?.GetValue<string>() ?? "", b["name"]?.GetValue<string>() ?? "",
                    b["input"] is JsonObject arguments ? (JsonObject)arguments.DeepClone() : []))
                .ToList()
            : [];
        return new ModelReply(content, version, input, output, input + output, calls.Count > 0 ? calls : null);
    }

    private static int Count(JsonNode? node) => node is JsonValue value && value.TryGetValue<int>(out var number) && number > 0 ? number : 0;
}
