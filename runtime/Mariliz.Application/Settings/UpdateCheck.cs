namespace Mariliz.Application.Settings;

public sealed record UpdateCheckResult(
    string CurrentVersion,
    string? LatestVersion,
    bool NewerAvailable,
    string? ReleaseUrl,
    string? ReleaseName,
    string? Notes,
    DateTimeOffset CheckedAt,
    string? Error);
