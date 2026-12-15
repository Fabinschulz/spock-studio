namespace Mariliz.Application.Models;

// Só o endpoint allowlisted do catálogo OpenRouter; falha vira lista vazia no chamador.
public interface IOpenRouterCatalogClient
{
    Task<IReadOnlyList<ModelOption>> DiscoverAsync(string key, CancellationToken ct);
}
