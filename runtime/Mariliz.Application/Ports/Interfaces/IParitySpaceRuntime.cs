using System.Text.Json.Nodes;

namespace Mariliz.Application.Ports;

// Porta à parte porque o espaço de comparação lê dois índices de uma vez e grava só no arquivo do par: não tem modelo, pausa nem escrita em projeto.
public interface IParitySpaceRuntime
{
    // O ack final é devolvido como veio: quem chama confere antes de confiar.
    Task<JsonObject> ParitySpaceAsync(JsonObject request, CancellationToken ct);
}
