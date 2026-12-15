namespace Mariliz.Application.Models;

/// <summary>Destino OpenAI-compatible: só entra na allowlist com host e caminho fixos; nunca URL livre.</summary>
public sealed record CompatibleGateway(string Id, string Name, Uri Endpoint, string DefaultModel, IReadOnlyList<ModelOption> Models);

/// <summary>Opção exposta na conexão para a UI escolher o gateway allowlisted.</summary>
public sealed record CompatibleGatewayOption(string Id, string Name, string DefaultModel, IReadOnlyList<ModelOption> Models);

// Catálogo fechado: um id novo aqui (e o formato OpenAI) é o único jeito de falar com outro host.
public static class ModelCompatibleGateways
{
    public static readonly CompatibleGateway OpenRouter = new(
        "openrouter",
        "OpenRouter",
        new Uri("https://openrouter.ai/api/v1/chat/completions"),
        "openai/gpt-4o-mini",
        [
            new ModelOption("openai/gpt-4o-mini", "GPT-4o mini (via OpenRouter)"),
            new ModelOption("openai/gpt-4o", "GPT-4o (via OpenRouter)"),
            new ModelOption("anthropic/claude-sonnet-4", "Claude Sonnet 4 (via OpenRouter)")
        ]);

    /// <summary>Catálogo da conta (só texto). Host+path fechados; nunca URL livre.</summary>
    public static readonly Uri OpenRouterCatalogEndpoint = new("https://openrouter.ai/api/v1/models/user");

    public static readonly CompatibleGateway Groq = new(
        "groq",
        "Groq",
        new Uri("https://api.groq.com/openai/v1/chat/completions"),
        "llama-3.3-70b-versatile",
        [
            new ModelOption("llama-3.3-70b-versatile", "Llama 3.3 70B (Groq)"),
            new ModelOption("llama-3.1-8b-instant", "Llama 3.1 8B Instant (Groq)")
        ]);

    public static readonly CompatibleGateway DeepSeek = new(
        "deepseek",
        "DeepSeek",
        new Uri("https://api.deepseek.com/v1/chat/completions"),
        "deepseek-chat",
        [
            new ModelOption("deepseek-chat", "DeepSeek Chat"),
            new ModelOption("deepseek-reasoner", "DeepSeek Reasoner")
        ]);

    public static IReadOnlyList<CompatibleGateway> All { get; } = [OpenRouter, Groq, DeepSeek];

    public static CompatibleGateway Default => OpenRouter;

    public static CompatibleGateway? Find(string? id) =>
        All.FirstOrDefault(gateway => string.Equals(gateway.Id, id, StringComparison.Ordinal));

    public static CompatibleGateway? ByEndpoint(Uri endpoint) => All.FirstOrDefault(gateway =>
        string.Equals(endpoint.Scheme, "https", StringComparison.OrdinalIgnoreCase)
        && string.Equals(endpoint.Host, gateway.Endpoint.Host, StringComparison.OrdinalIgnoreCase)
        && string.Equals(endpoint.AbsolutePath, gateway.Endpoint.AbsolutePath, StringComparison.Ordinal));

    public static CompatibleGateway? ByModel(string? model) =>
        All.FirstOrDefault(gateway => gateway.Models.Any(option => option.Id == model));

    public static IReadOnlyList<CompatibleGatewayOption> Options() =>
        All.Select(gateway => new CompatibleGatewayOption(gateway.Id, gateway.Name, gateway.DefaultModel, gateway.Models)).ToList();
}
