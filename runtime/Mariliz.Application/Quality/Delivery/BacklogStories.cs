using System.Text.RegularExpressions;
using Mariliz.Application.Harness;
using Mariliz.Application.Ideas;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Quality.Delivery;

/// <param name="Id">O id como está no backlog (US-16).</param>
public sealed record BacklogStory(string Id, string Title, IReadOnlyList<string> Criteria);

/// <param name="Note">Por que não houve critérios, em português; nulo quando a história foi lida com critérios.</param>
public sealed record BacklogStoryReading(BacklogStory? Story, string? Note);

/// <summary>
/// Lê os critérios de aceite de uma história do backlog versionado do projeto (<c>.spock/arquitetura/backlog.md</c>, no formato que o Spock grava:
/// <c>### US-NN título</c> seguido de <c>- [ ] critério</c>). Só leitura de texto: não interpreta o critério, só o entrega ao juiz de cobertura.
/// Quem pede a história é o pedido da tarefa, e só ela entra: o Spock não escolhe uma história por palpite.
/// </summary>
public static partial class BacklogStories
{
    public const int MaxCited = 3;

    // Um intervalo maior que isso é engano de digitação, não um pedido.
    private const int MaxRange = 100;

    /// <summary>
    /// As primeiras histórias (até <see cref="MaxCited"/>) que um texto (o pedido) nomeia, na ordem em que aparecem e sem repetir, com os
    /// intervalos abertos ("US-01 a US-10" começa por US-1, US-2 e US-3); "US-016" e "US-16" são a mesma.
    /// </summary>
    public static IReadOnlyList<string> Cited(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var ranges = StoryRange().Matches(text).Select(match => (match.Index, Numbers: Span(match)));
        var singles = StoryToken().Matches(text).Select(match => (match.Index, Numbers: (IEnumerable<int>)[Number(match.Groups["n"])]));
        return [.. ranges.Concat(singles).OrderBy(item => item.Index).SelectMany(item => item.Numbers).Distinct().Take(MaxCited).Select(number => "US-" + number.ToString(System.Globalization.CultureInfo.InvariantCulture))];
    }

    /// <summary>Quantas histórias o texto pede, contando os intervalos ("US-01 a US-10" são dez), sem o teto de <see cref="Cited"/>.</summary>
    public static int CitedCount(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        var found = new HashSet<int>(StoryToken().Matches(text).Select(match => Number(match.Groups["n"])));
        foreach (Match match in StoryRange().Matches(text)) found.UnionWith(Span(match));
        return found.Count;
    }

    private static int Number(Group group) => int.Parse(group.Value, System.Globalization.CultureInfo.InvariantCulture);

    // As histórias de um intervalo escrito no pedido; intervalo invertido ou grande demais não abre nada (os dois ids contam sozinhos).
    private static IEnumerable<int> Span(Match range)
    {
        var (from, to) = (Number(range.Groups["from"]), Number(range.Groups["to"]));
        return to > from && to - from <= MaxRange ? Enumerable.Range(from, to - from + 1) : [];
    }

    /// <summary>O id aceito pelas ferramentas: só "US-" e número. Qualquer outra coisa é recusada, nunca reinterpretada.</summary>
    public static string? NormalizeId(string? raw)
    {
        var match = raw is null ? null : ExactId().Match(raw.Trim());
        return match is { Success: true } ? Canonical(match.Groups["n"].Value) : null;
    }

    /// <summary>
    /// Os ids que um argumento nomeia ("US-8" ou "US-8, US-9, US-10"), sem repetir. Nulo quando qualquer parte não é um id: nada é
    /// reinterpretado nem descartado em silêncio.
    /// </summary>
    public static IReadOnlyList<string>? NormalizeIds(string? raw)
    {
        var parts = raw?.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
        var ids = parts.Select(NormalizeId).ToList();
        return ids.Count == 0 || ids.Contains(null) ? null : [.. ids.OfType<string>().Distinct(StringComparer.Ordinal)];
    }

    public static BacklogStoryReading Read(IProjectFiles files, string storyId)
    {
        var id = NormalizeId(storyId);
        if (id is null) return new(null, $"'{storyId}' não é um id de história do backlog (esperado US-NN).");

        var path = IdeaDocuments.BacklogFile(files.Naming());
        var text = files.ReadText(path);
        if (text is null)
            return new(null, $"O backlog do projeto ({path}) não existe nesta pasta: os critérios de {id} não puderam ser lidos.");

        var story = Parse(text, id);
        if (story is null) return new(null, $"{id} não aparece no backlog do projeto ({path}).");
        if (story.Criteria.Count == 0) return new(story, $"{id} está no backlog, mas sem critérios de aceite em lista de caixas (- [ ] ...).");
        return new(story, null);
    }

    /// <summary>A marca de cada critério das histórias lidas, pela posição dele na história.</summary>
    public static IReadOnlyList<CriterionMark> Marks(IReadOnlyList<BacklogStory> stories) =>
        [.. stories.SelectMany(story => story.Criteria.Select((text, index) => new CriterionMark(text, Number(ExactId().Match(story.Id).Groups["n"]), index + 1)))];

    public static BacklogStory? Parse(string markdown, string storyId)
    {
        var wanted = NormalizeId(storyId);
        if (wanted is null) return null;

        var lines = markdown.ReplaceLineEndings("\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var heading = Heading().Match(lines[i]);
            if (!heading.Success || Canonical(heading.Groups["n"].Value) != wanted) continue;

            var criteria = new List<string>();
            for (var j = i + 1; j < lines.Length && !AnyHeading().IsMatch(lines[j]); j++)
            {
                var item = Checkbox().Match(lines[j]);
                if (item.Success) criteria.Add(item.Groups["text"].Value.Trim());
            }
            return new BacklogStory(wanted, heading.Groups["title"].Value.Trim(), criteria);
        }
        return null;
    }

    private static string Canonical(string digits) => "US-" + int.Parse(digits, System.Globalization.CultureInfo.InvariantCulture);

    [GeneratedRegex(@"(?<![\w-])US-(?<n>\d{1,6})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex StoryToken();

    [GeneratedRegex(@"(?<![\w-])US-(?<from>\d{1,6})(?:\s+(?:a|à|até|ate|to)\s+|\s*(?:-|\.\.)\s*)US-(?<to>\d{1,6})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex StoryRange();

    [GeneratedRegex(@"^US-(?<n>\d{1,6})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex ExactId();

    [GeneratedRegex(@"^#{2,4}\s+US-(?<n>\d{1,6})\b[:\s-]*(?<title>.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Heading();

    [GeneratedRegex(@"^#{1,6}\s", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex AnyHeading();

    [GeneratedRegex(@"^\s*[-*]\s+\[[ xX]?\]\s+(?<text>\S.*)$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex Checkbox();
}
