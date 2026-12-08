using System.Text;
using System.Text.RegularExpressions;

namespace Mariliz.Application.Quality.Conformance;

/// <summary>
/// O comparador de glob dos cabeçalhos <c>paths:</c> das regras que o Harness gera (<c>**/*.cs</c>, <c>api/**/*.csproj</c>):
/// <c>**</c> atravessa pastas, <c>*</c> e <c>?</c> ficam dentro de um nome, <c>{a,b}</c> escolhe entre alternativas. Caminhos em
/// relação à raiz do projeto, com <c>/</c>, e a comparação distingue maiúsculas como o git.
/// </summary>
public static class PathGlob
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(1);

    public static bool IsMatch(string glob, string path)
    {
        var normalizedPath = Normalize(path);
        var pattern = ToRegex(Normalize(glob));
        try
        {
            return Regex.IsMatch(normalizedPath, pattern, RegexOptions.CultureInvariant, Limit);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    private static string Normalize(string value)
    {
        var text = value.Trim().Replace('\\', '/');
        while (text.StartsWith("./", StringComparison.Ordinal)) text = text[2..];
        return text;
    }

    private static string ToRegex(string glob, bool alternatives = true)
    {
        var pattern = new StringBuilder("^");
        var inBraces = false;
        for (var i = 0; i < glob.Length; i++)
        {
            var c = glob[i];
            switch (c)
            {
                case '*' when i + 1 < glob.Length && glob[i + 1] == '*':
                    i++;
                    // "**/" também casa com nenhuma pasta: "**/*.cs" pega "Program.cs" na raiz.
                    if (i + 1 < glob.Length && glob[i + 1] == '/') { i++; pattern.Append("(?:.*/)?"); }
                    else pattern.Append(".*");
                    break;
                case '*': pattern.Append("[^/]*"); break;
                case '?': pattern.Append("[^/]"); break;
                case '{' when alternatives && !inBraces: inBraces = true; pattern.Append("(?:"); break;
                case '}' when alternatives && inBraces: inBraces = false; pattern.Append(')'); break;
                case ',' when alternatives && inBraces: pattern.Append('|'); break;
                default: pattern.Append(Regex.Escape(c.ToString())); break;
            }
        }
        // Uma chave que não fechou é texto literal, não um grupo aberto: o padrão continua válido.
        if (inBraces) return ToRegex(glob, alternatives: false);
        return pattern.Append('$').ToString();
    }
}
