using System.Text.Json.Nodes;

namespace Mariliz.Application.Ports;

// Grava no índice do projeto sem rodar fluxo nem chamar modelo. Porta separada de IAiRuntime: só quem atualiza o índice precisa dela.
public interface IKnowledgeIndexRuntime
{
    // O pedido leva a lista inteira das fontes: o que não vier nela sai do índice.
    Task<JsonObject> SyncKnowledgeAsync(JsonObject request, CancellationToken ct);
}
