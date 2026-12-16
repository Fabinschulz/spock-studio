using System.Net;
using System.Net.Http.Headers;
using Mariliz.Application.Ports;

namespace Mariliz.Infrastructure.Settings;

/// <summary>O canal público de releases do Spock no GitHub. Sem auto-update: só informa.</summary>
public sealed class HttpReleaseFeed(HttpMessageHandler? handler = null, string? releasesUrl = null) : IReleaseFeed
{
    public const string DefaultReleasesUrl = "https://api.github.com/repos/Fabinschulz/spock-studio/releases/latest";
    private readonly string _url = string.IsNullOrWhiteSpace(releasesUrl) ? DefaultReleasesUrl : releasesUrl;

    public async Task<string?> LatestAsync(CancellationToken ct)
    {
        using var client = new HttpClient(handler ?? new HttpClientHandler(), disposeHandler: handler is null);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SpockStudio-UpdateCheck");
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var response = await client.GetAsync(_url, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct);
    }
}
