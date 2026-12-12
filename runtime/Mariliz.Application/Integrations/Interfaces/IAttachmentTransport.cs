namespace Mariliz.Application.Integrations;

// Só GET, como IConnectorTransport, mas com o corpo em bytes e um teto: um anexo maior que o limite nunca é lido inteiro. Não segue
// redirecionamento: quem chama decide, e a credencial só vai ao endereço que o conector montou.
public interface IAttachmentTransport
{
    Task<AttachmentResponse> GetAsync(ConnectorRequest request, long maxBytes, CancellationToken ct);
}

/// <param name="Headers">Nomes em minúsculas.</param>
/// <param name="Body">Nulo quando passou do teto ou a resposta não é um sucesso.</param>
/// <param name="TooLarge">O corpo passou do teto (pelo cabeçalho de tamanho ou pela leitura) e não foi guardado.</param>
public sealed record AttachmentResponse(int Status, IReadOnlyDictionary<string, string> Headers, byte[]? Body, bool TooLarge = false);
