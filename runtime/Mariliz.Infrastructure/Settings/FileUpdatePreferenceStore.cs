using System.Text.Json;
using Mariliz.Application.Persistence;
using Mariliz.Application.Settings;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure.Settings;

public sealed class FileUpdatePreferenceStore(string dataRoot) : IUpdatePreferenceStore
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    private readonly object _gate = new();
    private readonly string _path = Path.Combine(dataRoot, "settings", "updates.json");

    public UpdatePreferences Get()
    {
        lock (_gate)
            return AtomicFile.ReadJson<Stored>(_path, Options, stored => stored is not null)?.ToModel()
                   ?? new UpdatePreferences();
    }

    public UpdatePreferences Save(UpdatePreferences preferences)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var normalized = Normalize(preferences);
            AtomicFile.Write(_path, JsonSerializer.Serialize(Stored.From(normalized), Options));
            return normalized;
        }
    }

    private static UpdatePreferences Normalize(UpdatePreferences preferences)
    {
        var hours = UpdatePreferenceLimits.Intervals.Contains(preferences.IntervalHours)
            ? preferences.IntervalHours
            : 24;
        return new UpdatePreferences(preferences.AutoCheck, hours);
    }

    private sealed record Stored(bool AutoCheck, int IntervalHours)
    {
        public UpdatePreferences ToModel() => Normalize(new UpdatePreferences(AutoCheck, IntervalHours));

        public static Stored From(UpdatePreferences preferences) =>
            new(preferences.AutoCheck, preferences.IntervalHours);
    }
}
