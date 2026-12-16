using System.Text.Json.Serialization;

namespace Mariliz.Application.Models;

// A implementação recusa destino fora da allowlist.
public interface IModelChatTransport
{
    Task<ChatTransportResult> SendChatAsync(Uri endpoint, string key, string model, ChatRequest request, CancellationToken ct);

    /// <summary>
    /// Igual a <see cref="SendChatAsync"/>, mas o texto cru chega a <paramref name="onText"/> à medida que o provedor escreve.
    /// O resultado é o mesmo da chamada inteira. Quem não sabe receber aos poucos responde de uma vez e não chama o retorno.
    /// </summary>
    Task<ChatTransportResult> StreamChatAsync(Uri endpoint, string key, string model, ChatRequest request, Action<string> onText, CancellationToken ct) =>
        SendChatAsync(endpoint, key, model, request, ct);
}
