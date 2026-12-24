using System.Text.Json.Nodes;

namespace Mariliz.Application.Ports;

// Porta à parte da do casamento: este pedido só lê, leva as declarações da pessoa e a resposta tem outro leitor.
public interface IParityStateRuntime
{
    // O ack final é devolvido como veio: quem chama confere antes de confiar.
    Task<JsonObject> ParityStateAsync(JsonObject request, CancellationToken ct);
}
