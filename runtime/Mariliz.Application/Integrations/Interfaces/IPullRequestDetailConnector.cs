namespace Mariliz.Application.Integrations;

// Capacidade opcional de um conector: ler o detalhe de um pull request aberto (arquivos, revisões, checks). Quem não a tem
// (o Jira) sincroniza como antes. Só leitura.
public interface IPullRequestDetailConnector
{
    // Falha com EngineException tipada (limite, credencial, indisponível); o chamador decide o que fazer com cada uma.
    Task<PullRequestDetail> FetchPullRequestDetailAsync(ConnectorAccess access, DataScope scope, string number, CancellationToken ct);
}
