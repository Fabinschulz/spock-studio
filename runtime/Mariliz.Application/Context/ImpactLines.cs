using System.Text.RegularExpressions;

namespace Mariliz.Application.Context;

/// <summary>
/// As linhas que a resposta mostra de um arquivo, lidas do texto que está no disco agora: até <see cref="MaxPerFile"/>, cortadas em <see cref="MaxChars"/>.
/// Nunca devolve o arquivo, só linhas escolhidas por uma regra: onde o nome aparece, ou onde o extrator viu a relação.
/// </summary>
internal static class ImpactLines
{
    public const int MaxPerFile = 3;
    public const int MaxChars = 160;
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(250);

    // Um arquivo com este nome não diz nada ao procurar linhas: "index" aparece em todo lugar.
    private static readonly HashSet<string> GenericStems = new(StringComparer.OrdinalIgnoreCase) { "index", "main", "mod", "__init__", "lib" };

    public static bool IsGeneric(string name) => GenericStems.Contains(name);

    public static Regex Word(string name) =>
        new($@"(?<![\p{{L}}\p{{N}}_]){Regex.Escape(name)}(?![\p{{L}}\p{{N}}_])", RegexOptions.CultureInvariant, MatchTimeout);

    // Até MaxPerFile linhas em que o nome aparece: um arquivo que o repete dez vezes não precisa de dez linhas. ``offset`` é a linha do texto no arquivo.
    public static IReadOnlyList<ImpactLine> Matching(string? text, Regex word, int offset = 1)
    {
        if (string.IsNullOrEmpty(text)) return [];
        var found = new List<ImpactLine>();
        var number = 0;
        foreach (var raw in text.Split('\n'))
        {
            number++;
            bool hit;
            try
            {
                hit = word.IsMatch(raw);
            }
            catch (RegexMatchTimeoutException)
            {
                continue;
            }
            if (!hit) continue;
            found.Add(Line(offset + number - 1, raw));
            if (found.Count == MaxPerFile) break;
        }
        return found;
    }

    /// <summary>As linhas de <paramref name="start"/> a <paramref name="end"/> (de 1 em diante), as primeiras <see cref="MaxPerFile"/> delas; vazio se o arquivo não chega lá.</summary>
    public static IReadOnlyList<ImpactLine> Range(string? text, int start, int end)
    {
        if (string.IsNullOrEmpty(text) || start < 1) return [];
        var lines = text.Split('\n');
        var found = new List<ImpactLine>();
        for (var number = start; number <= Math.Min(end, start + MaxPerFile - 1) && number <= lines.Length; number++)
            if (lines[number - 1].Trim().Length > 0) found.Add(Line(number, lines[number - 1]));
        return found;
    }

    private static ImpactLine Line(int number, string raw)
    {
        var line = raw.Trim();
        return new ImpactLine(number, line.Length <= MaxChars ? line : line[..MaxChars] + "...");
    }
}
