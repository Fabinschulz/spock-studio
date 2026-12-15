using Mariliz.Application.Integrations;

namespace Mariliz.Application.Repositories;

/// <summary>Quem entrega ao catálogo a credencial do GitHub que a pessoa já autorizou. Nulo se não há nenhuma.</summary>
public interface IGitHubAccessSource
{
    Task<(ConnectorAccess Access, string Source)?> AcquireAsync(CancellationToken ct);

    /// <summary>Todas as credenciais disponíveis, na ordem de preferência, sem repetir o mesmo token. Para quem pode precisar de outra se a primeira for negada.</summary>
    Task<IReadOnlyList<(ConnectorAccess Access, string Source)>> AcquireAllAsync(CancellationToken ct);
}
