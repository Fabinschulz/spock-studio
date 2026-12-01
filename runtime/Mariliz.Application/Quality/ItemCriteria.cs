using System.Text;
using System.Text.RegularExpressions;

namespace Mariliz.Application.Quality;

public static class ItemCriteriaMethods
{
    /// <summary>Os itens que vêm sob um título como "Critérios de aceite".</summary>
    public const string Section = "section";

    /// <summary>Cenários escritos como Dado/Quando/Então (Given/When/Then), um critério por cenário.</summary>
    public const string Gherkin = "gherkin";

    public const string None = "none";
}

/// <param name="Method">Como os critérios foram achados; sempre inferido do texto, nunca um campo do provedor.</param>
/// <param name="Truncated">Havia mais critérios, ou texto, do que a conferência por modelo aceita de uma vez.</param>
public sealed record ItemCriteria(IReadOnlyList<string> Items, string Method, bool Truncated)
{
    public static readonly ItemCriteria Empty = new([], ItemCriteriaMethods.None, false);
}

/// <summary>
/// Acha os critérios de aceite no texto da descrição de um item, sem modelo e sem rede. É uma leitura do texto: a pessoa vê o que
/// saiu, edita e confirma antes de a revisão rodar, então um critério mal recortado nunca entra sozinho na conferência.
/// </summary>
public static partial class ItemCriteriaReader
{
    public static ItemCriteria Read(string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return ItemCriteria.Empty;
        var lines = description.ReplaceLineEndings("\n").Split('\n');

        var items = FromSection(lines);
        if (items.Count > 0) return Fit(items, ItemCriteriaMethods.Section);

        items = FromScenarios(lines);
        return items.Count > 0 ? Fit(items, ItemCriteriaMethods.Gherkin) : ItemCriteria.Empty;
    }

    private static List<string> FromSection(string[] lines)
    {
        var header = Array.FindIndex(lines, line => Header().IsMatch(Plain(line)));
        if (header < 0) return [];

        var found = new List<string>();
        var index = header + 1;
        while (index < lines.Length)
        {
            var line = lines[index];
            if (line.Trim().Length == 0)
            {
                // Uma linha em branco só encerra a lista se o que vem depois não for outro item dela.
                var next = NextNonBlank(lines, index + 1);
                if (next is null || !ListItem(lines[next.Value], out _)) break;
                index = next.Value;
                continue;
            }
            if (!ListItem(line, out var text)) break;
            found.Add(text);
            index++;
        }

        if (found.Count > 0) return found;

        // Sem lista: o parágrafo logo abaixo do título, uma linha por critério.
        var start = NextNonBlank(lines, header + 1);
        if (start is null) return found;
        for (var i = start.Value; i < lines.Length && lines[i].Trim().Length > 0; i++) found.Add(lines[i].Trim());
        return found;
    }

    private static List<string> FromScenarios(string[] lines)
    {
        var scenarios = new List<string>();
        var current = new StringBuilder();
        foreach (var raw in lines)
        {
            var line = Plain(raw).Length == 0 ? "" : raw.Trim().TrimStart('-', '*', '•').Trim();
            if (Opening().IsMatch(line))
            {
                Flush();
                current.Append(line);
            }
            else if (current.Length > 0 && Continuation().IsMatch(line)) current.Append(' ').Append(line);
            else Flush();
        }
        Flush();
        return scenarios;

        void Flush()
        {
            if (current.Length > 0) scenarios.Add(current.ToString());
            current.Clear();
        }
    }

    // Respeita o que a conferência por modelo aceita: quantidade de critérios e tamanho total.
    private static ItemCriteria Fit(List<string> items, string method)
    {
        var kept = new List<string>();
        var size = 0;
        var truncated = false;
        foreach (var item in items)
        {
            var text = item.Length > MaxCriterionChars ? item[..MaxCriterionChars].TrimEnd() : item;
            truncated |= text.Length < item.Length;
            if (kept.Count >= ModelReviewer.MaxCriteria || size + text.Length + 1 > ModelReviewer.MaxRequirementChars)
            {
                truncated = true;
                break;
            }
            kept.Add(text);
            size += text.Length + 1;
        }
        return new ItemCriteria(kept, method, truncated);
    }

    public const int MaxCriterionChars = 300;

    private static int? NextNonBlank(string[] lines, int from)
    {
        for (var i = from; i < lines.Length; i++)
            if (lines[i].Trim().Length > 0) return i;
        return null;
    }

    private static bool ListItem(string line, out string text)
    {
        var match = Bullet().Match(line);
        if (!match.Success) match = Checkbox().Match(line);
        text = match.Success ? match.Groups["text"].Value.Trim() : "";
        return match.Success && text.Length >= 4;
    }

    // O título pode vir com marcação de Markdown e dois-pontos: "## Critérios de aceite:".
    private static string Plain(string line) => line.Trim().Trim('#', '*', '_', ' ', ':').Trim();

    [GeneratedRegex(@"^(crit[eé]rios?\s+de\s+aceit(?:e|a[cç][aã]o)|acceptance\s+criteria|ac|defini[cç][aã]o\s+de\s+pronto|definition\s+of\s+done|dod)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Header();

    [GeneratedRegex(@"^\s*(?:[-*•]|\d+[.)])\s+(?:\[[ xX]?\]\s*)?(?<text>\S.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex Bullet();

    [GeneratedRegex(@"^\s*\[[ xX]?\]\s*(?<text>\S.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex Checkbox();

    [GeneratedRegex(@"^(dado|given)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Opening();

    [GeneratedRegex(@"^(quando|when|ent[aã]o|then|e|and|mas|but)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Continuation();
}
