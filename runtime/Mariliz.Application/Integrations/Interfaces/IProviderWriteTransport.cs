namespace Mariliz.Application.Integrations;

/// <param name="Method"><c>POST</c>, <c>PATCH</c> ou <c>PUT</c>: não existe <c>DELETE</c> neste contrato.</param>
public sealed record ProviderWriteRequest(string Method, Uri Url, IReadOnlyDictionary<string, string> Headers, string Body);

// Separado de IConnectorTransport de propósito: aquele só lê dados dos provedores (um teste garante que só tem GET). Este só é usado pelas
// operações de pull request que a pessoa confirmou na tela (PullRequestOps); nenhum conector de leitura, sincronização ou preflight o recebe.
// Falha de rede ou de prazo vira ConnectorTransportException; qualquer resposta HTTP volta como está. Nunca repete a chamada.
public interface IProviderWriteTransport
{
    Task<ConnectorResponse> SendAsync(ProviderWriteRequest request, CancellationToken ct);
}
