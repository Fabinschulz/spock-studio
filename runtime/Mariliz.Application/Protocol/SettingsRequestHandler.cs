using System.Text.Json.Nodes;
using Mariliz.Application.Settings;

namespace Mariliz.Application.Protocol;

internal sealed class SettingsRequestHandler(INotificationPreferenceStore notifications, ILocalePreferenceStore locales) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Settings;

    public Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => Task.FromResult(Handle(method, p));

    public JsonObject Handle(string method, RequestParams p) => method switch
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
}
