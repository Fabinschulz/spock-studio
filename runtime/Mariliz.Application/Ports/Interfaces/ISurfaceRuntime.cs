using System.Text.Json.Nodes;

namespace Mariliz.Application.Ports;

// Lê as rotas, telas e endpoints declarados no texto que o motor manda. Não lê o disco, não grava no índice e não chama modelo.
public interface ISurfaceRuntime
{
    Task<JsonObject> ScanSurfaceAsync(JsonObject request, CancellationToken ct);
}
