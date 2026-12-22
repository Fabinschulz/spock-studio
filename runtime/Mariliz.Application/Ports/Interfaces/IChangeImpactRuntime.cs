using System.Text.Json.Nodes;

namespace Mariliz.Application.Ports;

// Porta à parte porque o fluxo só lê o índice: não tem pausa, aprovação, checkpoint nem escrita no projeto.
public interface IChangeImpactRuntime
{
    // O ack final é devolvido como veio: quem chama confere antes de confiar.
    Task<JsonObject> AnalyzeImpactAsync(JsonObject request, Action<JsonObject> onEvent, CancellationToken ct);
}
