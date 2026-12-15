using System.Text.Json;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Settings;

/// <summary>
/// Consulta o canal público de releases do Spock. Sem auto-update: só informa e aponta o instalador.
/// </summary>
public sealed class UpdateChecker(IReleaseFeed feed, IClock? clock = null)
{
    private readonly IClock _clock = clock ?? new SystemClock();

    public async Task<UpdateCheckResult> CheckAsync(string currentVersion, CancellationToken ct)
    {
        var current = (currentVersion ?? "").Trim();
        try
        {
            var latest = await feed.LatestAsync(ct);
            if (latest is null)
            {
                return new UpdateCheckResult(current, null, false, null, null, null, _clock.UtcNow,
                    "Ainda não há release publicada neste canal.");
            }
            using var doc = JsonDocument.Parse(latest);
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
