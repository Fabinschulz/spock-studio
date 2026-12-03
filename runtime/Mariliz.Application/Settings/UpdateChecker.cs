using System.Net.Http.Headers;
using System.Text.Json;
using Mariliz.Application.Ports;

// IClock / SystemClock

namespace Mariliz.Application.Settings;

/// <summary>
/// Consulta o canal público de releases do Spock. Sem auto-update: só informa e aponta o instalador.
/// </summary>
public sealed class UpdateChecker(HttpMessageHandler? handler = null, string? releasesUrl = null, IClock? clock = null)
{
    public const string DefaultReleasesUrl = "https://api.github.com/repos/Fabinschulz/spock-studio/releases/latest";
    private readonly IClock _clock = clock ?? new SystemClock();
    private readonly string _url = string.IsNullOrWhiteSpace(releasesUrl) ? DefaultReleasesUrl : releasesUrl;

    public async Task<UpdateCheckResult> CheckAsync(string currentVersion, CancellationToken ct)
    {
        var current = (currentVersion ?? "").Trim();
        try
        {
            using var client = new HttpClient(handler ?? new HttpClientHandler(), disposeHandler: handler is null);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("SpockStudio-UpdateCheck");
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            using var response = await client.GetAsync(_url, ct);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return new UpdateCheckResult(current, null, false, null, null, null, _clock.UtcNow,
                    "Ainda não há release publicada neste canal.");
            }
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var root = doc.RootElement;
            var tag = root.TryGetProperty("tag_name", out var tagNode) ? tagNode.GetString()?.TrimStart('v') : null;
            var name = root.TryGetProperty("name", out var nameNode) ? nameNode.GetString() : null;
            var url = root.TryGetProperty("html_url", out var urlNode) ? urlNode.GetString() : null;
            var notes = root.TryGetProperty("body", out var bodyNode) ? bodyNode.GetString() : null;
            var newer = !string.IsNullOrWhiteSpace(tag) && !string.Equals(tag, current, StringComparison.OrdinalIgnoreCase)
                        && IsNewer(tag!, current);
            return new UpdateCheckResult(current, tag, newer, url, name, Truncate(notes, 4000), _clock.UtcNow, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new UpdateCheckResult(current, null, false, null, null, null, _clock.UtcNow,
                $"Não foi possível consultar atualizações ({ex.GetType().Name}).");
        }
    }

    private static bool IsNewer(string latest, string current)
    {
        if (Version.TryParse(Normalize(latest), out var a) && Version.TryParse(Normalize(current), out var b))
            return a > b;
        return !string.Equals(latest, current, StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(string value) => value.Trim().TrimStart('v').Split('-', 2)[0];

    private static string? Truncate(string? value, int max) =>
        value is null ? null : value.Length <= max ? value : value[..max].TrimEnd() + "…";
}
