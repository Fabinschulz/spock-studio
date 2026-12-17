using System.Text.Json.Nodes;
using Mariliz.Application.Boot;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Workflows;

internal static class WorkflowInput
{
    public const int MaxGoal = 4000;
    private static readonly HashSet<string> Fields = new(StringComparer.Ordinal) { "goal", "impact", "requiresApproval", UseModel, BootRef };
    private static readonly string[] Flags = ["impact", "requiresApproval"];

    // Decisão do motor, não do runtime de IA: fica de fora da mensagem ao runtime (o contrato do pedido não a tem); ele a recebe como política e proxy.
    public const string UseModel = "useModel";

    // Também só do motor: de qual Boot o pedido veio. Não vai ao runtime de IA.
    public const string BootRef = "bootId";

    public static string? BootOf(JsonObject input) =>
        input[BootRef] is null ? null : input[BootRef] is JsonValue item && item.TryGetValue<string>(out var id) ? BootIds.Optional(id)
            : throw new EngineException(ProtocolErrorCodes.InvalidParams, "'bootId' precisa ser o id de um Boot (boot-...).");

    public static bool WantsModel(JsonObject input)
    {
        if (input[UseModel] is null) return false;
        if (input[UseModel] is not JsonValue item || !item.TryGetValue<bool>(out var on))
            throw new EngineException(ProtocolErrorCodes.InvalidParams, $"'{UseModel}' precisa ser verdadeiro ou falso.");
        return on;
    }

    public static JsonObject Parse(JsonObject input)
    {
        if (input.Any(pair => !Fields.Contains(pair.Key)))
            throw new EngineException(ProtocolErrorCodes.InvalidParams, "'input' só aceita goal, impact, requiresApproval, useModel e bootId.");
        WantsModel(input);
        BootOf(input);
        var goal = input.Text("goal").Trim();
        if (goal.Length is 0 or > MaxGoal)
            throw new EngineException(ProtocolErrorCodes.InvalidParams, $"Descreva o pedido em até {MaxGoal} caracteres.");

        var request = new JsonObject { ["goal"] = goal };
        foreach (var flag in Flags)
        {
            if (input[flag] is null) continue;
            if (input[flag] is not JsonValue item || !item.TryGetValue<bool>(out var on))
                throw new EngineException(ProtocolErrorCodes.InvalidParams, $"'{flag}' precisa ser verdadeiro ou falso.");
            request[flag] = on;
        }
        return request;
    }
}
