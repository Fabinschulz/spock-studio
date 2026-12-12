using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Quality.Delivery;

internal static partial class DeliveryHash
{
    public static string Of(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16].ToLowerInvariant();

    public static string Normalize(string text) => Whitespace().Replace(text.Trim(), " ").ToLowerInvariant();

    // Só o que importa para "é o mesmo diff": caminho, estado, contagens e o texto das linhas adicionadas, em ordem de caminho.
    public static string OfChanges(IReadOnlyList<ChangedFile> changes)
    {
        var text = new StringBuilder();
        foreach (var file in changes.OrderBy(file => file.Path, StringComparer.Ordinal))
        {
            text.Append(file.Path).Append('|').Append(file.Status).Append('|').Append(file.Added).Append('|').Append(file.Removed).Append('|').Append(file.SkippedReason).Append('\n');
            foreach (var line in file.AddedLines) text.Append('+').Append(line.NewNumber).Append(':').Append(line.Text).Append('\n');
        }
        return Of(text.ToString());
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}

/// <summary>Casamento de caminhos do plano com os arquivos alterados: pasta, caminho exato ou padrão com * e **. Sem diferença de caixa, como no Windows.</summary>
internal static partial class PlanPaths
{
    public static string Normalize(string path)
    {
        var text = path.Trim().Replace('\\', '/');
        while (text.StartsWith("./", StringComparison.Ordinal)) text = text[2..];
        return text == "." ? "" : text.TrimStart('/');
    }

    public static bool Matches(string pattern, string filePath)
    {
        var p = Normalize(pattern);
        var f = Normalize(filePath);
        if (p.Length == 0) return true;
        if (p.IndexOfAny(['*', '?']) >= 0) return GlobRegex(p).IsMatch(f);
        if (p.EndsWith('/')) return f.StartsWith(p, StringComparison.OrdinalIgnoreCase);
        return string.Equals(p, f, StringComparison.OrdinalIgnoreCase) || f.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase);
    }

    private static Regex GlobRegex(string pattern)
    {
        var text = new StringBuilder("^");
        for (var i = 0; i < pattern.Length; i++)
        {
            var c = pattern[i];
            if (c == '*' && i + 1 < pattern.Length && pattern[i + 1] == '*')
            {
                // "**/" casa zero ou mais pastas; "**" no fim casa tudo.
                var slash = i + 2 < pattern.Length && pattern[i + 2] == '/';
                text.Append(slash ? "(?:.*/)?" : ".*");
                i += slash ? 2 : 1;
            }
            else if (c == '*') text.Append("[^/]*");
            else if (c == '?') text.Append("[^/]");
            else text.Append(Regex.Escape(c.ToString()));
        }
        return new Regex(text.Append('$').ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    }
}

/// <summary>
/// Quando um arquivo de teste "corresponde" a um de produção: o nome do teste, sem os marcadores de teste, é o nome do arquivo
/// de produção. É uma regra de nome, não de cobertura: um teste com esse nome pode não exercitar nada do arquivo.
/// </summary>
internal static partial class TestPairing
{
    private static readonly HashSet<string> CodeExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".ts", ".tsx", ".js", ".jsx", ".mjs", ".cjs", ".vue", ".svelte", ".py", ".java", ".kt", ".go", ".rb", ".rs", ".php", ".swift", ".scala", ".c", ".cc", ".cpp", ".h", ".hpp"
    };

    public static bool IsProduction(ChangedFile file) =>
        file.Status != FileStatuses.Deleted && file.SkippedReason is null && !FileClassifier.IsTestPath(file.Path)
        && CodeExtensions.Contains(Path.GetExtension(file.Path)) && !FileClassifier.IsFixturePath(file.Path);

    public static bool IsTest(ChangedFile file) => FileClassifier.IsTestPath(file.Path) && CodeExtensions.Contains(Path.GetExtension(file.Path));

    public static string ProductionStem(string path) => Alnum(Path.GetFileNameWithoutExtension(FileClassifier.Name(path.Replace('\\', '/'))));

    public static string TestStem(string path)
    {
        var name = Path.GetFileNameWithoutExtension(FileClassifier.Name(path.Replace('\\', '/'))).ToLowerInvariant();
        name = Prefix().Replace(name, "");
        name = Suffix().Replace(name, "");
        return Alnum(name);
    }

    public static bool Pairs(ChangedFile production, ChangedFile test) =>
        ProductionStem(production.Path) is { Length: > 0 } stem && stem == TestStem(test.Path);

    private static string Alnum(string text) => new([.. text.ToLowerInvariant().Where(char.IsLetterOrDigit)]);

    [GeneratedRegex(@"^test[_.-]?")]
    private static partial Regex Prefix();

    [GeneratedRegex(@"[._-]?(tests?|specs?)$")]
    private static partial Regex Suffix();
}
