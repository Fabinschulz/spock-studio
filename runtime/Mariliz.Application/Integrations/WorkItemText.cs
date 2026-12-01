namespace Mariliz.Application.Integrations;

// O texto livre de um item (a descrição) é dado de terceiros: guardado com teto, nunca interpretado e entregue à IDE só com a
// política do vínculo no nível Full, marcado como não confiável.
public static class WorkItemText
{
    public const int MaxDescriptionChars = 8_000;

    public const string TruncationMark = "\n[… descrição cortada pelo Spock]";

    /// <summary>Tira espaços e linhas em branco de sobra e corta no teto; texto vazio vira nulo ("sem descrição").</summary>
    public static string? Clip(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var lines = text.ReplaceLineEndings("\n").Split('\n').Select(line => line.TrimEnd());
        var normalized = new System.Text.StringBuilder();
        var blank = 0;
        foreach (var line in lines)
        {
            blank = line.Length == 0 ? blank + 1 : 0;
            if (blank > 1) continue;
            normalized.Append(line).Append('\n');
        }

        var clean = normalized.ToString().Trim();
        if (clean.Length == 0) return null;
        return clean.Length <= MaxDescriptionChars ? clean : clean[..MaxDescriptionChars].TrimEnd() + TruncationMark;
    }

    public static bool WasClipped(string description) => description.EndsWith(TruncationMark, StringComparison.Ordinal);
}
