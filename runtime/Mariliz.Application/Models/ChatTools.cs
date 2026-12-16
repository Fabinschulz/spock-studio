using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;

namespace Mariliz.Application.Models;

/// <summary>
/// As regras das ferramentas que valem para qualquer provedor: o que pode ser oferecido, como uma conversa com chamadas tem de
/// estar montada e o que o modelo pode pedir de volta. O modelo só pede; executar e autorizar é de quem chamou o gateway.
/// </summary>
public static partial class ChatTools
{
    public const int MaxTools = 32;
    public const int MaxCallsPerReply = 16;
    public const int MaxDescription = 1024;

    // O nome mais restrito entre os provedores (Gemini e Anthropic aceitam este conjunto; OpenAI também).
    [GeneratedRegex("^[a-z][a-z0-9_]{0,63}$")]
    private static partial Regex NamePattern();

    public static bool IsValidName(string name) => NamePattern().IsMatch(name);

    /// <summary>Recusa antes de qualquer coisa sair para o provedor: a falha é de quem montou o pedido, não do modelo.</summary>
    public static void Validate(ChatRequest request)
    {
        var tools = request.OfferedTools;
        if (tools.Count == 0)
        {
            if (request.Messages.Any(m => m.Role == ChatRoles.Tool || m.ToolCalls is { Count: > 0 }))
                throw Invalid("A conversa tem chamadas de ferramenta, mas o pedido não oferece ferramentas.");
            return;
        }
        if (request.JsonObject) throw Invalid("Resposta em JSON e ferramentas não vão no mesmo pedido.");
        if (tools.Count > MaxTools) throw Invalid($"No máximo {MaxTools} ferramentas por pedido.");

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tool in tools)
        {
            if (!IsValidName(tool.Name)) throw Invalid($"Nome de ferramenta inválido: {tool.Name}.");
            if (!names.Add(tool.Name)) throw Invalid($"Ferramenta repetida: {tool.Name}.");
            if (string.IsNullOrWhiteSpace(tool.Description) || tool.Description.Length > MaxDescription)
                throw Invalid($"A ferramenta {tool.Name} precisa de uma descrição de até {MaxDescription} caracteres.");
            if (tool.InputSchema["type"]?.GetValue<string>() != "object")
                throw Invalid($"O esquema da ferramenta {tool.Name} tem de ser um objeto.");
        }

        // Todo resultado responde a uma chamada que veio antes, de uma ferramenta oferecida.
        var pending = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var message in request.Messages)
        {
            if (message.Role == ChatRoles.Assistant)
                foreach (var call in message.ToolCalls ?? [])
                {
                    if (!names.Contains(call.Name)) throw Invalid($"A conversa chama uma ferramenta não oferecida: {call.Name}.");
                    if (string.IsNullOrEmpty(call.Id) || !pending.TryAdd(call.Id, call.Name)) throw Invalid("Chamada de ferramenta sem id ou com id repetido.");
                }
            else if (message.Role == ChatRoles.Tool)
            {
                if (message.ToolCallId is null || !pending.Remove(message.ToolCallId))
                    throw Invalid("Resultado de ferramenta sem a chamada correspondente.");
            }
            else if (message.ToolCalls is { Count: > 0 } || message.ToolCallId is not null)
                throw Invalid("Só o assistente chama ferramenta e só a mensagem de papel tool traz o resultado.");
        }
        if (pending.Count > 0) throw Invalid("Há chamada de ferramenta sem resultado na conversa.");
    }

    /// <summary>O que o modelo pediu tem de estar entre o que foi oferecido; o resto é resposta fora do contrato.</summary>
    public static IReadOnlyList<ChatToolCall> Accepted(ChatRequest request, IReadOnlyList<ChatToolCall>? calls)
    {
        if (calls is not { Count: > 0 }) return [];
        if (calls.Count > MaxCallsPerReply)
            throw new EngineException("MODEL_INVALID_RESPONSE", $"O modelo pediu mais de {MaxCallsPerReply} ferramentas de uma vez.");
        var offered = request.OfferedTools.Select(tool => tool.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var call in calls)
            if (!offered.Contains(call.Name) || string.IsNullOrEmpty(call.Id))
                throw new EngineException("MODEL_INVALID_RESPONSE", "O modelo pediu uma ferramenta que não foi oferecida.");
        return calls;
    }

    /// <summary>Cópia dos argumentos com cada texto passado pela redação: o modelo pode repetir um segredo que viu.</summary>
    public static JsonObject Redacted(JsonObject arguments, Func<string, string> redact) => (JsonObject)Redact(arguments, redact)!;

    private static JsonNode? Redact(JsonNode? node, Func<string, string> redact) => node switch
    {
        JsonObject obj => new JsonObject(obj.Select(pair => KeyValuePair.Create(pair.Key, Redact(pair.Value, redact)))),
        JsonArray array => new JsonArray([.. array.Select(item => Redact(item, redact))]),
        JsonValue value when value.TryGetValue<string>(out var text) => JsonValue.Create(redact(text)),
        _ => node?.DeepClone()
    };

    private static EngineException Invalid(string message) => new("MODEL_TOOLS_INVALID", message);
}
