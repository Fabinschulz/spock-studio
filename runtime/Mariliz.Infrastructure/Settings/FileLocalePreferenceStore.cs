using System.Text.Json;
using Mariliz.Application.Persistence;
using Mariliz.Application.Settings;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure.Settings;

public sealed class FileLocalePreferenceStore(string dataRoot) : ILocalePreferenceStore
{
    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal) { "pt-BR", "en" };
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    private readonly object _gate = new();
    private readonly string _path = Path.Combine(dataRoot, "settings", "locale.json");

    public LocalePreferences Get()
    {
        lock (_gate)
            return Normalize(AtomicFile.ReadJson<Stored>(_path, Options, stored => stored is not null)?.ToModel()
                             ?? new LocalePreferences());
    }

    public LocalePreferences Save(LocalePreferences preferences)
    {
        var cleaned = Normalize(preferences);
        lock (_gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            AtomicFile.Write(_path, JsonSerializer.Serialize(Stored.From(cleaned), Options));
            return cleaned;
        }
    }

    private static LocalePreferences Normalize(LocalePreferences preferences) =>
        new(Allowed.Contains(preferences.UiLocale) ? preferences.UiLocale : "pt-BR",
            Allowed.Contains(preferences.AgentsLocale) ? preferences.AgentsLocale : "pt-BR");

    private sealed record Stored(string UiLocale, string AgentsLocale)
    {
        public LocalePreferences ToModel() => new(UiLocale, AgentsLocale);

        public static Stored From(LocalePreferences preferences) => new(preferences.UiLocale, preferences.AgentsLocale);
    }
}
