namespace Mariliz.Application.Integrations;

// Capacidade opcional de um conector: ler um pull request ao vivo, com commits, diff, checks e comentários, para a pessoa ver no Spock.
// Só leitura (GET). Falha da leitura principal vira EngineException tipada; uma parte que não pôde ser lida volta em
// PullRequestInspection.Gaps, nunca em silêncio.
public interface IPullRequestInspectionConnector
{
    Task<PullRequestInspection> InspectPullRequestAsync(ConnectorAccess access, DataScope scope, string number, CancellationToken ct);
}
