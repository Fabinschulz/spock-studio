using System.Text.Json.Serialization;

namespace Mariliz.Application.Models;

// A implementação recusa qualquer destino fora da allowlist.
public interface IModelTransport
{
    Task<ModelTransportResult> SendAsync(Uri endpoint, string key, string prompt, int maxTokens, CancellationToken ct);
}
