namespace Mariliz.Application.Settings;

/// <summary>Instrução de idioma das respostas dos agentes, separada do idioma da interface.</summary>
public static class AgentLocale
{
    public const string Default = "pt-BR";

    public static string Normalize(string? locale) =>
        string.Equals(locale?.Trim(), "en", StringComparison.OrdinalIgnoreCase) ? "en" : Default;

    public static string Instruction(string? locale) => Normalize(locale) switch
    {
        "en" => "Reply in English. Keep the required output format (JSON or structured fields) unchanged.",
        _ => "Responda em português do Brasil. Mantenha o formato de saída exigido (JSON ou campos estruturados) inalterado."
    };

    public static string Apply(string systemPrompt, string? locale)
    {
        var instruction = Instruction(locale);
        if (systemPrompt.Contains(instruction, StringComparison.Ordinal)) return systemPrompt;
        return systemPrompt.TrimEnd() + "\n\n" + instruction;
    }
}
