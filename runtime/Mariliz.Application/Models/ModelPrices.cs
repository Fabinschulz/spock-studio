namespace Mariliz.Application.Models;

/// <summary>Preço de lista local (USD por 1M tokens). É estimativa do Spock, não fatura do provedor.</summary>
public sealed record ModelPrice(string Model, double InputUsdPer1M, double OutputUsdPer1M);

// Tabela fechada e versionada no código: sem rede. Modelos fora da lista não entram no custo estimado (contribuem 0).
public static class ModelPrices
{
    // Valores de lista públicos aproximados (2026-12); revisar quando o provedor mudar a tabela.
    public static IReadOnlyList<ModelPrice> All { get; } =
    [
        new("gpt-4o-mini", 0.15, 0.60),
        new("gpt-4o", 2.50, 10.00),
        new("claude-haiku-5-5", 1.00, 5.00),
        new("claude-sonnet-5-5", 3.00, 15.00),
        new("claude-opus-5-5", 15.00, 75.00),
        new("gemini-2.5-flash", 0.15, 0.60),
        new("gemini-2.5-pro", 1.25, 10.00),
        new("openai/gpt-4o-mini", 0.15, 0.60),
        new("openai/gpt-4o", 2.50, 10.00),
        new("anthropic/claude-sonnet-4", 3.00, 15.00),
        new("llama-3.3-70b-versatile", 0.59, 0.79),
        new("llama-3.1-8b-instant", 0.05, 0.08),
        new("deepseek-chat", 0.27, 1.10),
        new("deepseek-reasoner", 0.55, 2.19)
    ];

    private static readonly IReadOnlyDictionary<string, ModelPrice> ById =
        All.ToDictionary(price => price.Model, StringComparer.Ordinal);

    public static ModelPrice? Find(string? model) =>
        model is { Length: > 0 } && ById.TryGetValue(model, out var price) ? price : null;

    /// <summary>USD estimado para a chamada; 0 se o modelo não está na tabela.</summary>
    public static double EstimateUsd(string? model, int inputTokens, int outputTokens)
    {
        if (Find(model) is not { } price) return 0;
        var input = Math.Max(0, inputTokens);
        var output = Math.Max(0, outputTokens);
        var usd = input * price.InputUsdPer1M / 1_000_000d + output * price.OutputUsdPer1M / 1_000_000d;
        return Math.Round(usd, 6, MidpointRounding.AwayFromZero);
    }

    public static bool HasPrice(string? model) => Find(model) is not null;
}
