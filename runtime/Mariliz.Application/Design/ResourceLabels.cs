using System.Text.RegularExpressions;

namespace Mariliz.Application.Design;

/// <summary>
/// O nome que a pessoa lê de um recurso cujo contrato o chama por um identificador (<c>catalog</c>, <c>usuarios</c>). Só há nome quando o
/// próprio projeto o escreve: a mesma palavra com acento ou a palavra em português do glossário de <see cref="ResourceNames"/>. Sem isso fica
/// o nome do contrato e a análise pergunta; nada é traduzido sem base.
/// </summary>
internal static partial class ResourceLabels
{
    public const int MaxLength = 40;

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Word();

    public static string? FromText(string name, IReadOnlyList<string> sentences)
    {
        var slug = Slugs.Of(name);
        // Nome de várias palavras pede ordem e concordância que não dá para tirar de palavras soltas.
        if (slug.Length < 3 || slug.Contains('-')) return null;

        var words = sentences.SelectMany(sentence => Word().Matches(sentence).Select(match => match.Value.ToLowerInvariant())).ToList();
        var accented = words.Where(word => Slugs.Of(word) == slug && word != slug).ToList();
        if (accented.Count > 0) return Display(MostFrequent(accented));

        var translations = ResourceNames.PortugueseNouns(slug);
        if (translations.Count == 0) return null;
        var found = words.Where(word => translations.Contains(ResourceNames.Singular(Slugs.Of(word)))).ToList();
        if (found.Count == 0) return null;
        // O número do contrato vale quando o texto tem a palavra nele ("tenants" prefere "locatários"); senão fica como o texto escreve.
        var plural = IsPlural(slug);
        var sameNumber = found.Where(word => IsPlural(Slugs.Of(word)) == plural).ToList();
        return Display(MostFrequent(sameNumber.Count > 0 ? sameNumber : found));
    }

    /// <summary>O nome já está em português: todas as palavras dele são do glossário, do lado português.</summary>
    public static bool IsPortuguese(string name)
    {
        var words = Slugs.Of(name).Split('-', StringSplitOptions.RemoveEmptyEntries);
        return words.Length > 0 && words.All(word => ResourceNames.IsPortugueseWord(ResourceNames.Singular(word)));
    }

    /// <summary>O nome é um identificador em inglês que o glossário conhece: num endereço em português ele não entra ao lado da área.</summary>
    public static bool IsEnglish(string name) =>
        !IsPortuguese(name) && Slugs.Of(name).Split('-', StringSplitOptions.RemoveEmptyEntries).Any(word => ResourceNames.IsEnglishWord(ResourceNames.Singular(word)));

    /// <summary>O texto informado como nome de tela: uma linha, sem espaço sobrando; nulo quando vazio ou longo demais para um menu.</summary>
    public static string? Clean(string? text)
    {
        var line = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length is 0 or > MaxLength ? null : line;
    }

    private static bool IsPlural(string slug) => ResourceNames.Singular(slug) != slug;

    private static string MostFrequent(IReadOnlyList<string> words) => words.GroupBy(word => word, StringComparer.Ordinal).OrderByDescending(group => group.Count()).First().Key;

    private static string Display(string word) => char.ToUpperInvariant(word[0]) + word[1..];
}
