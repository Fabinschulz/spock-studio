using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Mariliz.Application.Preflight;

namespace Mariliz.Application.Models;

// Configured: há ao menos um provedor com chave. Provider: o padrão, que vale para quem não escolheu outro.
public sealed record ModelStatus(bool Configured, string Provider);

public sealed record ModelTransportResult(string Text, int Tokens);

public static class ModelKeyProtection
{
    public const string Vault = "vault";
    public const string File = "file";
}

// Nunca inclui a chave.
public sealed record ModelCheckError(string Code, string Message, DateTimeOffset At);

public sealed record ModelCheck(string Status, DateTimeOffset CheckedAt, ModelCheckError? Error);

// Status: none (sem chave), untested (nunca conferida), connected ou error. Nunca inclui a chave.
/// <param name="Model">O modelo que este provedor usa quando ninguém escolheu outro.</param>
/// <param name="Gateway">Id do host allowlisted quando o provedor é OpenAI-compatible; nulo nos demais.</param>
/// <param name="Gateways">Catálogo fechado de hosts OpenAI-compatible; só no provedor compatible.</param>
public sealed record ProviderConnection(
    string Id,
    string Name,
    bool Configured,
    bool IsDefault,
    string Status,
    string? Protection,
    DateTimeOffset? CheckedAt,
    ModelCheckError? LastError,
    string Model,
    IReadOnlyList<ModelOption> Models,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Gateway = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<CompatibleGatewayOption>? Gateways = null)
{
    /// <summary>O estado explicado, com a mesma regra dos serviços e da nuvem.</summary>
    public ConnectionHealth Health => ConnectionHealth.Of(this);
}

public sealed record ModelConnection(
    bool Configured,
    string Provider,
    IReadOnlyList<ProviderConnection> Providers,
    IReadOnlyList<ModelPurposeState> Purposes,
    IReadOnlyList<ModelBudgetState> Budgets);

/// <param name="Provider">De quem é o modelo: o provedor sai do próprio modelo.</param>
/// <param name="IsDefault">Ninguém escolheu um modelo para a finalidade: vale o padrão do provedor padrão.</param>
public sealed record ModelPurposeState(string Id, string Label, string Description, string Provider, string Model, bool IsDefault);

/// <param name="Tokens">O teto que vale agora, escolhido ou padrão.</param>
public sealed record ModelBudgetState(string Purpose, string Label, string Description, int Tokens, int DefaultTokens, int MinTokens, int MaxTokens, bool IsDefault);

/// <param name="ToolCalls">Só na mensagem do assistente: as ferramentas que o modelo pediu nesta vez.</param>
/// <param name="ToolCallId">Só na mensagem de papel <c>tool</c>: a chamada que este conteúdo responde.</param>
public sealed record ChatMessage(
    string Role,
    string Content,
    IReadOnlyList<ChatImage>? Images = null,
    IReadOnlyList<ChatToolCall>? ToolCalls = null,
    string? ToolCallId = null);

/// <summary>Uma ferramenta oferecida ao modelo. Quem a executa e decide se pode executar é o chamador, nunca o modelo.</summary>
/// <param name="InputSchema">JSON Schema (objeto) dos argumentos.</param>
public sealed record ChatTool(string Name, string Description, JsonObject InputSchema);

/// <param name="Id">Id que o provedor deu à chamada; o resultado volta com ele em <see cref="ChatMessage.ToolCallId"/>.</param>
public sealed record ChatToolCall(string Id, string Name, JsonObject Arguments);

public static class ChatRoles
{
    public const string System = "system";
    public const string User = "user";
    public const string Assistant = "assistant";
    public const string Tool = "tool";
}

public sealed record ChatRequest(IReadOnlyList<ChatMessage> Messages, int MaxTokens, bool JsonObject, IReadOnlyList<ChatTool>? Tools = null)
{
    public IReadOnlyList<ChatTool> OfferedTools => Tools ?? [];
}

public sealed record ChatTransportResult(string Text, string ModelVersion, int InputTokens, int OutputTokens, IReadOnlyList<ChatToolCall>? ToolCalls = null);

// PromptHash é o SHA-256 das mensagens como saíram, já sem segredos: prova do que o modelo recebeu.
/// <param name="Provider">Provedor que atendeu a chamada (pode ser o de reserva após falha transitória).</param>
/// <param name="FallbackFrom">Provedor pedido originalmente quando a chamada foi atendida por outro após falha transitória; nulo sem reserva.</param>
/// <param name="CostUsd">Estimativa local (tabela ModelPrices); 0 se o modelo não tem preço cadastrado.</param>
/// <param name="DurationMs">Tempo da chamada ao transporte (telemetria mínima).</param>
public sealed record ChatCompletion(
    string Text,
    string Model,
    string ModelVersion,
    int InputTokens,
    int OutputTokens,
    string PromptHash,
    string? Provider = null,
    string? FallbackFrom = null,
    double CostUsd = 0,
    long DurationMs = 0,
    IReadOnlyList<ChatToolCall>? ToolCalls = null)
{
    public IReadOnlyList<ChatToolCall> RequestedTools => ToolCalls ?? [];
}
