using System.Text;
using System.Text.RegularExpressions;

namespace Mariliz.Core.Policy;

// NegaÃ§Ã£o (!) Ã© ignorada de propÃ³sito: na dÃºvida, o arquivo fica de fora.
public sealed class IgnorePatterns
{
    // O prazo Ã© de relÃ³gio de parede: corta um padrÃ£o patolÃ³gico, mas tambÃ©m estoura quando o escalonador para a thread no meio de uma
    // comparaÃ§Ã£o curta (a suÃ­te inteira em paralelo no CI chegou a um estouro a cada ~200 mil comparaÃ§Ãµes). Tratar esse estouro como
    // "casou" tirava um arquivo qualquer do Ã­ndice por uma rodada. Por isso o primeiro estouro Ã© conferido de novo com prazo largo, e sÃ³
    // o padrÃ£o que estoura nas duas vezes Ã© tratado como casado.
    private static readonly TimeSpan QuickTimeout = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan PatientTimeout = TimeSpan.FromSeconds(2);

    private readonly List<Rule> _rules = [];

    public static IgnorePatterns Parse(IEnumerable<string> lines) => Parse(lines, QuickTimeout, PatientTimeout);

    internal static IgnorePatterns Parse(IEnumerable<string> lines, TimeSpan quick, TimeSpan patient)
    {
        var patterns = new IgnorePatterns();
        foreach (var raw in lines)
        {
            var line = raw.Trim().TrimEnd('\r');
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith('!') || line.Contains("..", StringComparison.Ordinal)) continue;
            line = line.Replace('\\', '/');
            var directoryOnly = line.EndsWith('/');
            line = line.Trim('/');
            if (line.Length == 0) continue;
            var anchored = raw.TrimStart().StartsWith('/') || line.Contains('/');
            patterns._rules.Add(new Rule(ToRegex(line, anchored, directoryOnly), quick, patient));
        }
        return patterns;
    }

    public bool IsEmpty => _rules.Count == 0;

    public bool Matches(string path)
    {
        foreach (var rule in _rules)
            if (rule.Matches(path)) return true;
        return false;
    }

    private sealed class Rule(string pattern, TimeSpan quick, TimeSpan patient)
    {
        private readonly Regex _quick = new(pattern, RegexOptions.CultureInvariant, quick);
        private Regex? _patient;
        // Um padrÃ£o que passou do prazo largo numa comparaÃ§Ã£o nÃ£o vai acabar: os caminhos seguintes casam sem pagar o prazo de novo.
        private volatile bool _runaway;

        public bool Matches(string path)
        {
            if (_runaway) return true;
            try
            {
                return _quick.IsMatch(path);
            }
            catch (RegexMatchTimeoutException)
            {
                // Segue para a conferÃªncia com prazo largo.
            }
            try
            {
                return (_patient ??= new Regex(pattern, RegexOptions.CultureInvariant, patient)).IsMatch(path);
            }
            catch (RegexMatchTimeoutException)
            {
                _runaway = true;
                return true;
            }
        }
    }

    private static string ToRegex(string pattern, bool anchored, bool directoryOnly)
    {
        var body = new StringBuilder();
        for (var i = 0; i < pattern.Length; i++)
        {
            var c = pattern[i];
            if (c == '*' && i + 1 < pattern.Length && pattern[i + 1] == '*')
            {
                var slash = i + 2 < pattern.Length && pattern[i + 2] == '/';
                body.Append(slash ? "(?:.*/)?" : ".*");
                i += slash ? 2 : 1;
            }
            else if (c == '*') body.Append("[^/]*");
            else if (c == '?') body.Append("[^/]");
            else if (c == '[')
            {
                var end = pattern.IndexOf(']', i + 1);
                if (end < 0) { body.Append(@"\["); continue; }
                var set = pattern[(i + 1)..end].Replace(@"\", @"\\");
                body.Append('[').Append(set.StartsWith('!') ? "^" + set[1..] : set).Append(']');
                i = end;
            }
            else body.Append(Regex.Escape(c.ToString()));
        }

        var prefix = anchored ? "^" : "^(?:.*/)?";
        // Pasta casada: o caminho continua depois dela. Arquivo casado: termina nele (ou Ã© uma pasta com coisas dentro).
        var suffix = directoryOnly ? "/.*$" : "(?:/.*)?$";
        return prefix + body + suffix;
    }
}
