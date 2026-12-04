namespace Mariliz.Application.Settings;

/// <summary>Preferências de verificação de atualização. Sem auto-install: só consulta o canal.</summary>
public sealed record UpdatePreferences(
    bool AutoCheck = true,
    int IntervalHours = 24);

public interface IUpdatePreferenceStore
{
    UpdatePreferences Get();

    UpdatePreferences Save(UpdatePreferences preferences);
}

public static class UpdatePreferenceLimits
{
    public static readonly IReadOnlyList<int> Intervals = [6, 12, 24, 168];
}
