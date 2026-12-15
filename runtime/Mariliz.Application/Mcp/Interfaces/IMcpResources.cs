namespace Mariliz.Application.Mcp;

// Contrato mínimo do servidor MCP com resources: listar, ler e assinar (para notifications/resources/list_changed).
// Os tipos são do Spock; o adaptador do protocolo os converte para os do SDK.
public interface IMcpResources
{
    IReadOnlyList<McpResourceEntry> List();
    string Signature();
    Task<McpResourceRead> ReadAsync(string? uri, CancellationToken ct);
}
