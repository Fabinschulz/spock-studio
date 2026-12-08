using System.Text;
using System.Text.RegularExpressions;

namespace Mariliz.Core.Policy;

// O SecretScanner reconhece formatos de segredo; uma senha digitada pela pessoa não tem formato. Aqui a troca é pelo valor. Cada
// caractere que não é letra nem número casa com ele mesmo ou com as formas em que costuma viajar (percentual, "+", \uXXXX,
// entidade HTML), então qualquer mistura delas é pega: cada codificador escapa um conjunto diferente de caracteres. O Base64 do
// valor inteiro também. O que não é pego: o valor dentro de um Base64 maior, codificado duas vezes, cifrado ou resumido em hash.
// Um valor curto demais não pode ser protegido sem destruir o texto ao redor; quem recebe o segredo recusa o que tiver menos de MinLength.
public sealed class ValueRedactor
{
    public const string Marker = "[segredo omitido]";
    public const int MinLength = 4;

    private readonly Regex? _pattern;

    public ValueRedactor(IEnumerable<string> secrets)
    {
        // O mais longo primeiro: "usuario:senha" antes de "senha".
        var forms = secrets.Where(value => value.Length >= MinLength).Distinct(StringComparer.Ordinal)
            .OrderByDescending(value => value.Length).SelectMany(Forms).ToList();
        // Sem retrocesso: o tempo é linear no tamanho do texto, venha o que vier numa evidência.
        _pattern = forms.Count == 0 ? null : new Regex(string.Join("|", forms), RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    }

    public bool IsEmpty => _pattern is null;

    public string Redact(string text) => _pattern is null ? text : _pattern.Replace(text, Marker);

    private static IEnumerable<string> Forms(string secret)
    {
        yield return string.Concat(secret.EnumerateRunes().Select(Rune));
        var base64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(secret)).TrimEnd('=');
        yield return Regex.Escape(base64) + "={0,2}";
        var urlSafe = base64.Replace('+', '-').Replace('/', '_');
        if (urlSafe != base64) yield return Regex.Escape(urlSafe) + "={0,2}";
    }

    private static string Rune(Rune rune)
    {
        var text = rune.ToString();
        if (rune.IsAscii && char.IsAsciiLetterOrDigit((char)rune.Value)) return text;

        List<string> options =
        [
            Regex.Escape(text),
            Insensitive(string.Concat(Encoding.UTF8.GetBytes(text).Select(value => $"%{value:x2}"))),
            Insensitive(string.Concat(text.Select(unit => $"\\u{(int)unit:x4}"))),
            Regex.Escape($"&#{rune.Value};"),
            Insensitive($"&#x{rune.Value:x};")
        ];
        options.AddRange((rune.Value switch
        {
            ' ' => new[] { "+" },
            '"' => ["\\\"", "&quot;"],
            '\\' => ["\\\\"],
            '/' => ["\\/"],
            '&' => ["&amp;"],
            '<' => ["&lt;"],
            '>' => ["&gt;"],
            '\'' => ["&apos;"],
            _ => []
        }).Select(Regex.Escape));
        // A forma mais longa primeiro: a barra escapada do JSON (duas barras) antes da barra sozinha, senão sobra uma.
        return $"(?:{string.Join("|", options.OrderByDescending(option => option.Length))})";
    }

    // O hexadecimal de um escape vem em maiúsculas ou minúsculas conforme quem codificou.
    private static string Insensitive(string literal) => $"(?i:{Regex.Escape(literal)})";
}
