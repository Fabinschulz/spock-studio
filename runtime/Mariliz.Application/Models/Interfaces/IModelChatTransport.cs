using System.Text.Json.Serialization;

namespace Mariliz.Application.Models;

// A implementação recusa destino fora da allowlist.
public interface IModelChatTransport
{
    Task<ChatTransportResult> SendChatAsync(Uri endpoint, string key, string model, ChatRequest request, CancellationToken ct);
}
