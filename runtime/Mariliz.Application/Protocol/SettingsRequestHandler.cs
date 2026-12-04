using System.Text.Json.Nodes;
using Mariliz.Application.Settings;

namespace Mariliz.Application.Protocol;

internal sealed class SettingsRequestHandler(
    INotificationPreferenceStore notifications,
    ILocalePreferenceStore locales,
    IUpdatePreferenceStore updatePrefs,
    UpdateChecker updates,
    string currentVersion) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Settings;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.SettingsNotificationsGet => Notifications(notifications.Get()),
        ProtocolMethods.SettingsNotificationsSet => Notifications(notifications.Save(new NotificationPreferences(
            p.Has("approval") ? p.Flag("approval") : notifications.Get().Approval,
            p.Has("routineFailed") ? p.Flag("routineFailed") : notifications.Get().RoutineFailed,
            p.Has("syncFinished") ? p.Flag("syncFinished") : notifications.Get().SyncFinished))),
        ProtocolMethods.SettingsLocaleGet => Locale(locales.Get()),
        ProtocolMethods.SettingsLocaleSet => Locale(locales.Save(new LocalePreferences(
            p.Has("uiLocale") ? p.Str("uiLocale") : locales.Get().UiLocale,
            p.Has("agentsLocale") ? p.Str("agentsLocale") : locales.Get().AgentsLocale))),
        ProtocolMethods.SettingsUpdatesGet => Updates(updatePrefs.Get()),
        ProtocolMethods.SettingsUpdatesSet => Updates(updatePrefs.Save(new UpdatePreferences(
            p.Has("autoCheck") ? p.Flag("autoCheck") : updatePrefs.Get().AutoCheck,
            p.OptionalInt("intervalHours") ?? updatePrefs.Get().IntervalHours))),
        ProtocolMethods.SettingsUpdatesCheck => UpdateView(await updates.CheckAsync(currentVersion, ct)),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private static JsonObject Notifications(NotificationPreferences preferences) => new()
    {
        ["approval"] = preferences.Approval,
        ["routineFailed"] = preferences.RoutineFailed,
        ["syncFinished"] = preferences.SyncFinished
    };

    private static JsonObject Locale(LocalePreferences preferences) => new()
    {
        ["uiLocale"] = preferences.UiLocale,
        ["agentsLocale"] = preferences.AgentsLocale
    };

    private static JsonObject Updates(UpdatePreferences preferences) => new()
    {
        ["autoCheck"] = preferences.AutoCheck,
        ["intervalHours"] = preferences.IntervalHours,
        ["intervals"] = new JsonArray(UpdatePreferenceLimits.Intervals.Select(h => (JsonNode)h).ToArray())
    };

    private static JsonObject UpdateView(UpdateCheckResult result) => new()
    {
        ["currentVersion"] = result.CurrentVersion,
        ["latestVersion"] = result.LatestVersion,
        ["newerAvailable"] = result.NewerAvailable,
        ["releaseUrl"] = result.ReleaseUrl,
        ["releaseName"] = result.ReleaseName,
        ["notes"] = result.Notes,
        ["checkedAt"] = result.CheckedAt,
        ["error"] = result.Error
    };
}
