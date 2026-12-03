namespace Mariliz.Application.Settings;

/// <summary>Idioma da interface e idioma preferido das respostas dos agentes — preferências distintas.</summary>
public sealed record LocalePreferences(string UiLocale = "pt-BR", string AgentsLocale = "pt-BR");

public interface ILocalePreferenceStore
{
    LocalePreferences Get();

    LocalePreferences Save(LocalePreferences preferences);
}
