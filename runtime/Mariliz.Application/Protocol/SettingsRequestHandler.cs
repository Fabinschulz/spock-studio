using System.Text.Json.Nodes;
using Mariliz.Application.Settings;

namespace Mariliz.Application.Protocol;

internal sealed class SettingsRequestHandler(INotificationPreferenceStore notifications) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Settings;

    public Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => Task.FromResult(Handle(method, p));

    public JsonObject Handle(string method, RequestParams p) => method switch
    {
        ProtocolMethods.SettingsNotificationsGet => View(notifications.Get()),
        ProtocolMethods.SettingsNotificationsSet => View(notifications.Save(new NotificationPreferences(
            p.Has("approval") ? p.Flag("approval") : notifications.Get().Approval,
            p.Has("routineFailed") ? p.Flag("routineFailed") : notifications.Get().RoutineFailed,
            p.Has("syncFinished") ? p.Flag("syncFinished") : notifications.Get().SyncFinished))),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private static JsonObject View(NotificationPreferences preferences) => new()
    {
        ["approval"] = preferences.Approval,
        ["routineFailed"] = preferences.RoutineFailed,
        ["syncFinished"] = preferences.SyncFinished
    };
}
