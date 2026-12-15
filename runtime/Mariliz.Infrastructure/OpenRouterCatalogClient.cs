using System.Net.Http.Headers;
using Mariliz.Application.Models;

namespace Mariliz.Infrastructure;

// GET fixo em openrouter.ai/api/v1/models/user. Sem redirect; timeout curto; falha = lista vazia.
public sealed class OpenRouterCatalogClient(HttpMessageHandler? handler = null) : IOpenRouterCatalogClient, IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    // O allowlist é o path fixo: um 3xx para outro host não deve ser seguido.
    private readonly HttpClient _http = HttpClients.NoRedirect(handler);

    public async Task<IReadOnlyList<ModelOption>> DiscoverAsync(string key, CancellationToken ct)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(Timeout);
        using var request = new HttpRequestMessage(HttpMethod.Get, ModelCompatibleGateways.OpenRouterCatalogEndpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        try
        {
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, budget.Token);
            if (!response.IsSuccessStatusCode) return [];
            // Recusar redirect: o HttpClient padrão segue; se o URI final saiu do allowlist, descarta.
            if (!IsAllowlisted(response.RequestMessage?.RequestUri ?? ModelCompatibleGateways.OpenRouterCatalogEndpoint))
                return [];
            var body = await response.Content.ReadAsStringAsync(budget.Token);
            return OpenRouterCatalog.Parse(body);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException
                                   || ex is InvalidOperationException or FormatException)
        {
            if (ct.IsCancellationRequested) throw;
            return [];
        }
    }

    public void Dispose() => _http.Dispose();

    private static bool IsAllowlisted(Uri endpoint) =>
        string.Equals(endpoint.Scheme, "https", StringComparison.OrdinalIgnoreCase)
        && string.Equals(endpoint.Host, ModelCompatibleGateways.OpenRouterCatalogEndpoint.Host, StringComparison.OrdinalIgnoreCase)
        && string.Equals(endpoint.AbsolutePath, ModelCompatibleGateways.OpenRouterCatalogEndpoint.AbsolutePath, StringComparison.Ordinal);
}
