using System.Text.RegularExpressions;

namespace Mariliz.Application.Planning;

/// <summary>
/// O que o texto de um item diz por si: caminhos citados, menções a outros itens, critérios de aceite e palavras de migração e de
/// contrato. Tudo é regra de texto, sem modelo: cada achado leva o trecho que o gerou, para a pessoa conferir.
/// </summary>
internal static partial class PlanningText
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(250);
    private const int MaxPaths = 20;
    private const int MinDescription = 20;

    public static string Combined(PlanItemInput item) => item.Title + "\n" + item.Text + "\n" + string.Join("\n", item.Criteria);

    /// <summary>Caminhos relativos que o texto cita: com pasta e extensão, ou pasta com barra no fim. Nomes soltos (<c>Frete.cs</c>) não entram: sem pasta não há como saber qual.</summary>
    public static IReadOnlyList<string> CitedPaths(string text)
    {
        var normalized = text.Replace('\\', '/');
        var found = new List<string>();
        try
        {
            foreach (Match match in PathPattern().Matches(normalized))
            {
                var path = match.Groups[1].Value.TrimStart('.', '/');
                if (path.Length == 0 || path.Contains("..", StringComparison.Ordinal) || found.Contains(path, StringComparer.Ordinal)) continue;
                found.Add(path);
                if (found.Count == MaxPaths) break;
            }
        }
        catch (RegexMatchTimeoutException)
        {
            // Texto patológico: o que já foi achado basta.
        }
        return found;
    }

    /// <summary>Os outros itens que o texto menciona, com o trecho e se a menção diz "depende de".</summary>
    public static IReadOnlyList<TextMention> Mentions(PlanItemInput item, IReadOnlySet<string> otherKeys)
    {
        var mentions = new List<TextMention>();
        var text = item.Title + "\n" + item.Text;
        foreach (var key in otherKeys.Order(StringComparer.Ordinal))
        {
            if (key == item.Key) continue;
            try
            {
                var hit = Regex.Match(text, $@"(?<![A-Za-z0-9_-]){Regex.Escape(key)}(?![A-Za-z0-9_-])", RegexOptions.CultureInvariant, Timeout);
                if (!hit.Success) continue;
                var before = text[Math.Max(0, hit.Index - 48)..hit.Index];
                var dependency = DependencyPhrase().IsMatch(before);
                mentions.Add(new TextMention(key, dependency, Snippet(text, hit.Index, hit.Length)));
            }
            catch (RegexMatchTimeoutException)
            {
                // Sem a menção: o plano diz menos, não inventa.
            }
        }
        return mentions;
    }

    /// <summary>Chaves que o texto cita com "depende de" e que não estão na seleção.</summary>
    public static IReadOnlyList<TextMention> OutsideDependencyMentions(PlanItemInput item, IReadOnlySet<string> selection)
    {
        var text = item.Title + "\n" + item.Text;
        var found = new List<TextMention>();
        try
        {
            foreach (Match hit in AnyKey().Matches(text))
            {
                var key = hit.Value;
                if (selection.Contains(key) || key == item.Key || found.Any(mention => mention.Key == key)) continue;
                var before = text[Math.Max(0, hit.Index - 48)..hit.Index];
                if (DependencyPhrase().IsMatch(before)) found.Add(new TextMention(key, true, Snippet(text, hit.Index, hit.Length)));
            }
        }
        catch (RegexMatchTimeoutException)
        {
            // Idem.
        }
        return found;
    }

    public static bool HasCriteria(PlanItemInput item)
    {
        if (item.Criteria.Any(criterion => !string.IsNullOrWhiteSpace(criterion))) return true;
        try
        {
            return CriteriaHeading().IsMatch(item.Text) || GivenWhenThen().IsMatch(item.Text) || Checklist().Matches(item.Text).Count >= 2;
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    public static bool HasDescription(PlanItemInput item) => item.Text.Trim().Length >= MinDescription || item.Criteria.Count > 0;

    public static KeywordHit? Migration(string text) => Find(MigrationPattern(), text);

    public static KeywordHit? Contract(string text) => Find(ContractPattern(), text);

    public static string StatusCategory(string? category, string? status)
    {
        var byCategory = Classify(category);
        if (byCategory != StatusCategories.Unknown) return byCategory;
        return Classify(status);
    }

    private static string Classify(string? raw)
    {
        var value = (raw ?? "").Trim().ToLowerInvariant().Replace('_', ' ').Replace('-', ' ');
        if (value.Length == 0) return StatusCategories.Unknown;
        if (DonePattern().IsMatch(value)) return StatusCategories.Done;
        if (value is "to do" or "todo" or "new" or "open" or "backlog" or "a fazer" or "aberto") return StatusCategories.Todo;
        if (value is "in progress" or "indeterminate" or "doing" or "em andamento" or "em progresso" or "in review" or "em revisão") return StatusCategories.InProgress;
        return StatusCategories.Unknown;
    }

    private static KeywordHit? Find(Regex pattern, string text)
    {
        try
        {
            var match = pattern.Match(text);
            return match.Success ? new KeywordHit(match.Value.Trim(), Snippet(text, match.Index, match.Length)) : null;
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }

    private static string Snippet(string text, int index, int length)
    {
        var start = Math.Max(0, index - 30);
        var end = Math.Min(text.Length, index + length + 30);
        var line = text[start..end].Replace('\n', ' ').Replace('\r', ' ').Trim();
        return (start > 0 ? "…" : "") + line + (end < text.Length ? "…" : "");
    }

    [GeneratedRegex(@"(?<![\w:/.@-])((?:[A-Za-z0-9_.@-]+/)+[A-Za-z0-9_.@-]+\.[A-Za-z0-9]{1,8}|(?:[A-Za-z0-9_.@-]+/)+)(?![\w])", RegexOptions.CultureInvariant, 250)]
    private static partial Regex PathPattern();

    [GeneratedRegex(@"(?<![A-Za-z0-9_-])[A-Z][A-Z0-9]{1,9}-\d{1,6}(?![A-Za-z0-9_-])", RegexOptions.CultureInvariant, 250)]
    private static partial Regex AnyKey();

    [GeneratedRegex(@"(depende\s+de|dependente\s+de|depends\s+on|blocked\s+by|bloquead[oa]\s+por|requer|requires?|ap[oó]s|depois\s+d[eao]|after|precisa\s+d[eao]|needs|baseado\s+em|based\s+on|aguarda|waiting\s+for)[\s:,]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 250)]
    private static partial Regex DependencyPhrase();

    [GeneratedRegex(@"^\s*(?:#+\s*|\*\*)?\s*(crit[eé]rios?\s+de\s+aceit[eao]|crit[eé]rios?\s+de\s+aceita[cç][aã]o|acceptance\s+criteria|definition\s+of\s+done|dod)\b",
        RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant, 250)]
    private static partial Regex CriteriaHeading();

    [GeneratedRegex(@"^\s*[-*]?\s*(dado|given)\b.*$[\s\S]*?^\s*[-*]?\s*(ent[aã]o|then)\b", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant, 250)]
    private static partial Regex GivenWhenThen();

    [GeneratedRegex(@"^\s*[-*]\s*\[[ xX]\]\s+\S", RegexOptions.Multiline | RegexOptions.CultureInvariant, 250)]
    private static partial Regex Checklist();

    [GeneratedRegex(@"\b(migra[cç][aã]o|migra[cç][oõ]es|migrations?|migrate|alter\s+table|schema\s+change|mudan[cç]a\s+de\s+schema|ddl)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 250)]
    private static partial Regex MigrationPattern();

    [GeneratedRegex(@"\b(contrato\s+p[uú]blico|contrato\s+da\s+api|public\s+api|public\s+contract|api\s+p[uú]blica|openapi|swagger|breaking\s+change|mudan[cç]a\s+de\s+contrato|contract\s+change)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 250)]
    private static partial Regex ContractPattern();

    [GeneratedRegex(@"^(done|closed|resolved|complete|completed|conclu[ií]d[ao]|fechad[ao]|finalizad[ao]|cancel(?:l)?ed|cancelad[ao]|won ?t do|rejected|rejeitad[ao])$", RegexOptions.CultureInvariant, 250)]
    private static partial Regex DonePattern();
}

internal sealed record TextMention(string Key, bool Dependency, string Snippet);

internal sealed record KeywordHit(string Term, string Snippet);
