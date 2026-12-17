using System.Text.Json.Nodes;
using Mariliz.Application.Boot;
using Mariliz.Application.Models;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Conversation;

/// <param name="Reason">Por que não foi oferecida; vai para o modelo explicar o que falta em vez de inventar.</param>
public sealed record UnavailableCapability(Capability Capability, string Reason);

public sealed record OfferedCapability(Capability Capability, ChatTool Tool);

public sealed record ConversationOffer(IReadOnlyList<OfferedCapability> Offered, IReadOnlyList<UnavailableCapability> Unavailable)
{
    public IReadOnlyList<ChatTool> Tools => [.. Offered.Select(entry => entry.Tool)];

    public OfferedCapability? Find(string toolName) => Offered.FirstOrDefault(entry => entry.Tool.Name == toolName);
}

/// <summary>
/// Quais capacidades do catálogo viram ferramenta num turno de conversa (ADR-0020): as que executam direto, não gravam e o
/// <see cref="PermissionEvaluator"/> libera com os fatos de agora. Os argumentos que o modelo manda passam pela mesma ficha do Boot.
/// </summary>
public static class ConversationTools
{
    public const int MaxUnavailable = 12;

    // O ponto do id não cabe no nome de ferramenta dos provedores; nenhum id do catálogo tem "__".
    public static string ToolName(string capabilityId) => capabilityId.Replace(".", "__", StringComparison.Ordinal);

    public static ConversationOffer Offer(CapabilityRegistry registry, BootFacts facts)
    {
        var offered = new List<OfferedCapability>();
        var unavailable = new List<UnavailableCapability>();
        foreach (var capability in registry.All.Where(IsCandidate))
        {
            var status = registry.Resolve(capability, facts);
            var decision = PermissionEvaluator.Evaluate(capability, status, PermissionEvaluator.Ceiling);
            if (decision.Verdict == PermissionVerdict.Allowed && offered.Count < ChatTools.MaxTools)
                offered.Add(new OfferedCapability(capability, Tool(capability)));
            // O que este motor nem tem não é "indisponível agora": citar só confundiria a pessoa com um passo que não existe.
            else if (decision.Verdict != PermissionVerdict.Allowed && status.Availability != CapabilityAvailability.Unavailable &&
                     unavailable.Count < MaxUnavailable)
                unavailable.Add(new UnavailableCapability(capability, decision.Reason));
        }
        return new ConversationOffer(offered, unavailable);
    }

    // Ler, consultar ou calcular sobre o que já existe, sem gravar; e caber no prazo comum de um pedido. O que tem prazo próprio
    // (a revisão de código roda verificações de minutos) é trabalho para a tela, não para um turno de conversa.
    public static bool IsCandidate(Capability capability) =>
        capability.Mode == ExecutionMode.Direct && capability.Operation <= OperationClass.Analysis && capability.Method is { } method &&
        !ProtocolDeadlines.ByMethod.ContainsKey(method);

    /// <summary>
    /// Os parâmetros que o motor recebe: só o que a ficha declara, dentro da faixa; o resto do que o modelo mandou some.
    /// O projeto nunca vem do modelo.
    /// </summary>
    public static JsonObject Arguments(Capability capability, JsonObject proposed, string projectId)
    {
        var parameters = new JsonObject { ["projectId"] = projectId };
        foreach (var spec in CapabilityParameters.For(capability.Id))
        {
            if (proposed[spec.Name] is JsonValue value && Integer(value) is { } number &&
                CapabilityParameters.Bound(capability.Id, spec.Name, number) is { } bounded)
                parameters[spec.Name] = bounded;
        }
        if (CapabilityParameters.TextOf(capability.Id) is { } text && proposed[text.Name] is JsonValue written &&
            written.TryGetValue<string>(out var raw) && CapabilityParameters.BoundText(capability.Id, raw) is { } query)
            parameters[text.Name] = query;
        foreach (var filter in Filters(capability.Id))
        {
            if (proposed[filter.Name] is not JsonArray array) continue;
            var values = array.OfType<JsonValue>().Select(item => item.TryGetValue<string>(out var text) ? text : null).OfType<string>().ToList();
            var bounded = CapabilityParameters.BoundFilter(capability.Id, filter.Name, values);
            if (bounded.Count > 0) parameters[filter.Name] = new JsonArray([.. bounded.Select(item => (JsonNode)JsonValue.Create(item)!)]);
        }
        return parameters;
    }

    // Só os filtros (listas de valores fechados): o projeto e os números não dizem à tela como abrir a lista.
    public static IReadOnlyDictionary<string, IReadOnlyList<string>>? FiltersOf(JsonObject arguments)
    {
        var filters = arguments
            .Where(pair => pair.Value is JsonArray)
            .ToDictionary(pair => pair.Key, pair => (IReadOnlyList<string>)[.. pair.Value!.AsArray().OfType<JsonValue>().Select(item => item.GetValue<string>())],
                StringComparer.Ordinal);
        return filters.Count > 0 ? filters : null;
    }

    // O texto com que a busca rodou, para a conversa guardar o que foi procurado.
    public static string? QueryOf(Capability capability, JsonObject arguments) =>
        CapabilityParameters.TextOf(capability.Id) is { } text && arguments[text.Name] is JsonValue value && value.TryGetValue<string>(out var query) ? query : null;

    private static ChatTool Tool(Capability capability)
    {
        var properties = new JsonObject();
        var required = new JsonArray();
        if (CapabilityParameters.TextOf(capability.Id) is { } text)
        {
            properties[text.Name] = new JsonObject { ["type"] = "string", ["maxLength"] = text.MaxLength, ["description"] = text.Label };
            required.Add(text.Name);
        }
        foreach (var spec in CapabilityParameters.For(capability.Id))
            properties[spec.Name] = new JsonObject { ["type"] = "integer", ["minimum"] = spec.Min, ["maximum"] = spec.Max, ["description"] = spec.Label };
        foreach (var filter in Filters(capability.Id))
        {
            properties[filter.Name] = new JsonObject
            {
                ["type"] = "array",
                ["description"] = filter.Label,
                ["items"] = new JsonObject
                {
                    ["type"] = "string",
                    ["enum"] = new JsonArray([.. filter.Choices.Select(choice => (JsonNode)JsonValue.Create(choice.Value)!)])
                }
            };
        }
        var description = $"{capability.Name}. {capability.Description} Resultado: {capability.ExpectedResult}";
        if (description.Length > ChatTools.MaxDescription) description = description[..(ChatTools.MaxDescription - 1)] + "…";
        var schema = new JsonObject { ["type"] = "object", ["properties"] = properties, ["additionalProperties"] = false };
        if (required.Count > 0) schema["required"] = required;
        return new ChatTool(ToolName(capability.Id), description, schema);
    }

    private static IReadOnlyList<CapabilityFilter> Filters(string capabilityId) =>
        CapabilityParameters.FiltersByCapability.TryGetValue(capabilityId, out var filters) ? filters : [];

    private static int? Integer(JsonValue value)
    {
        if (value.TryGetValue<int>(out var number)) return number;
        if (value.TryGetValue<long>(out var wide)) return (int)Math.Clamp(wide, int.MinValue, int.MaxValue);
        if (value.TryGetValue<double>(out var real) && Math.Abs(real % 1) < double.Epsilon) return (int)Math.Clamp(real, int.MinValue, int.MaxValue);
        return null;
    }
}
