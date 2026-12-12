namespace Mariliz.Application.Integrations;

// O texto livre de um item (a descrição) é dado de terceiros: guardado com teto, nunca interpretado e entregue à IDE só com a
// política do vínculo no nível Full, marcado como não confiável.
public static class WorkItemText
{
    public const int MaxDescriptionChars = 8_000;

    public const string TruncationMark = "\n[… descrição cortada pelo Spock]";

    /// <summary>Tira espaços e linhas em branco de sobra e corta no teto; texto vazio vira nulo ("sem descrição").</summary>
    public static string? Clip(string? text) => ClipWith(text, MaxDescriptionChars, TruncationMark);

    public const string BlockTruncationMark = "\n[… cortado pelo Spock]";

    /// <summary>Como <see cref="Clip"/>, para outros textos livres do item (comentário, campo de critérios), com o teto pedido.</summary>
    public static string? ClipBlock(string? text, int max) => ClipWith(text, max, BlockTruncationMark);

    private static string? ClipWith(string? text, int max, string mark)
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
        return clean.Length <= max ? clean : clean[..max].TrimEnd() + mark;
    }

    public const int MaxLineChars = 200;

    /// <summary>Para nomes curtos de terceiros (branch, login, nome de check): uma linha só, sem espaços de sobra, com teto.</summary>
    public static string? ClipLine(string? text, int max = MaxLineChars)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length <= max ? line : line[..max].TrimEnd() + "…";
    }

    public static bool WasClipped(string description) => description.EndsWith(TruncationMark, StringComparison.Ordinal);
}
