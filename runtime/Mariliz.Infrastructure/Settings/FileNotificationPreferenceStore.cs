using System.Text.Json;
using Mariliz.Application.Persistence;
using Mariliz.Application.Settings;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure.Settings;

public sealed class FileNotificationPreferenceStore(string dataRoot) : INotificationPreferenceStore
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    private readonly object _gate = new();
    private readonly string _path = Path.Combine(dataRoot, "settings", "notifications.json");

    public NotificationPreferences Get()
    {
        lock (_gate)
            return AtomicFile.ReadJson<Stored>(_path, Options, stored => stored is not null)?.ToModel()
                   ?? new NotificationPreferences();
    }

    public NotificationPreferences Save(NotificationPreferences preferences)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            AtomicFile.Write(_path, JsonSerializer.Serialize(Stored.From(preferences), Options));
            return preferences;
        }
    }

    private sealed record Stored(bool Approval, bool RoutineFailed, bool SyncFinished)
    {
        public NotificationPreferences ToModel() => new(Approval, RoutineFailed, SyncFinished);

        public static Stored From(NotificationPreferences preferences) =>
            new(preferences.Approval, preferences.RoutineFailed, preferences.SyncFinished);
    }
}
