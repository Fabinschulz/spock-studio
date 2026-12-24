using System.Text.Json.Nodes;

namespace Mariliz.Application.Ports;

// Porta à parte da do espaço porque o casamento lê o levantamento inteiro dos dois índices e a resposta traz as correspondências: outro prazo e outro leitor.
public interface IParityMatchRuntime
{
    // O ack final é devolvido como veio: quem chama confere antes de confiar.
    Task<JsonObject> ParityMatchAsync(JsonObject request, CancellationToken ct);
}
