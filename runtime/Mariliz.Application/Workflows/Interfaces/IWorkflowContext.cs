using System.Text.Json.Nodes;

namespace Mariliz.Application.Workflows;

public interface IWorkflowContext
{
    string DataRoot { get; }

    Task<JsonObject> BuildAsync(string projectId, CancellationToken ct);

    /// <summary>O contexto de um pedido com objetivo: além do índice e das stacks, leva o pacote do ContextEngine para aquela pergunta.</summary>
    Task<JsonObject> BuildAsync(string projectId, string? goal, CancellationToken ct) => BuildAsync(projectId, ct);
}
