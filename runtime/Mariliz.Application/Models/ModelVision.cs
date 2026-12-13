namespace Mariliz.Application.Models;

/// <summary>Uma imagem que acompanha uma mensagem ao modelo: os bytes ficam na memória do motor até a chamada, nunca em log nem em registro.</summary>
public sealed record ChatImage(string MimeType, byte[] Data);

/// <summary>Para onde a imagem iria: o provedor e o modelo que a leriam agora. É o que a pessoa vê antes de confirmar.</summary>
public sealed record ModelVisionTarget(string ProviderId, string ProviderName, string Model);

// Só estes modelos recebem imagem. A lista é fechada de propósito: um modelo de texto que recebesse uma imagem responderia sobre outra coisa ou
// recusaria o pedido, e o motor local nunca entra (não há nada a confirmar quando nada sai do computador, mas também não há leitura).
public static class ModelVision
{
    private static readonly HashSet<string> Capable = new(StringComparer.Ordinal)
    {
        "gpt-4o-mini", "gpt-4o",
        "claude-haiku-5-5", "claude-sonnet-5-5", "claude-opus-5-5",
        "gemini-2.5-flash", "gemini-2.5-pro",
        "openai/gpt-4o-mini", "openai/gpt-4o", "anthropic/claude-sonnet-4"
    };

    public static bool Supports(ModelProvider provider, string model) =>
        !ModelProviders.IsLocal(provider.Id) && Capable.Contains(model);
}
