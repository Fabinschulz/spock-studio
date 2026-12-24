using System.Text.RegularExpressions;
using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Quality.Delivery;

/// <summary>
/// Cobertura de requisitos: critérios com evidência ÷ critérios identificados. A evidência é sempre uma linha do diff, achada por uma
/// regra que se confere (um teste novo cita a marca do critério, ou o critério cita um caminho ou um nome entre crases), ou a
/// conferência de modelo que a revisão já gravou, com arquivo e linha. Não há leitura de significado: um critério em prosa, sem
/// citar código, só ganha evidência pela marca num teste ou pela conferência registrada, e sem elas fica "sem evidência". Isso
/// subestima a cobertura de propósito: o que o Spock não prova não conta.
/// </summary>
internal static partial class RequirementCoverage
{
    public const string Method =
        "requirements-coverage/2: cobertura = critérios com evidência ÷ critérios identificados (sem critérios, ou sem o diff lido e sem conferência gravada com arquivo e linha, não mensurável). "
        + "Um critério tem evidência quando (1) a conferência de modelo gravada na revisão o deu como 'met' com arquivo e linha do diff (model-check); "
        + "ou (2) ele é de uma história do backlog e uma linha adicionada de um arquivo de teste, que não seja comentário nem teste pulado ou pendente, cita a história e a posição dele (US-8 CA2) (test-change); "
        + "ou (3) ele cita um caminho de arquivo, ou um nome entre crases, e esse arquivo foi alterado com linhas adicionadas ou o nome aparece numa linha "
        + "adicionada de produção (added-line) ou de teste (test-change). Sem leitura de significado: critério em prosa sem citar código só ganha evidência por (1) ou (2).";

    private static readonly string[] Limitations =
    [
        "Só conta a evidência que se prova por regra: um critério em prosa, sem citar código e sem teste que cite a marca dele, aparece sem evidência mesmo que a alteração o atenda.",
        "A marca no nome do teste é declaração de quem o escreveu: mostra qual teste diz cobrir o critério, não que ele o verifica; a pessoa confere, e o resultado do teste é do gate de testes.",
        "Achar o nome numa linha adicionada mostra que o código foi tocado, não que o critério foi atendido: a pessoa confere.",
        "Os critérios inferidos do texto do item podem estar mal recortados; a origem dos critérios vai na confiança da avaliação."
    ];

    public static CoverageIndicator Evaluate(DeliveryInputs inputs)
    {
        var review = inputs.View.Review;
        var sources = new List<IndicatorSource> { new("review", review.Id, review.TreeId) };
        if (inputs.Changes is { } changes) sources.Add(new("diff", review.Mode, DeliveryHash.OfChanges(changes)));

        var items = Distinct(inputs.Criteria?.Items ?? []);
        if (items.Count == 0)
            return new(IndicatorIds.Coverage, "Cobertura de requisitos", IndicatorStates.NotMeasurable,
                "Não há critérios de aceite identificados: o Spock não inventa requisitos. Informe os critérios, ou use um item cuja descrição tenha uma seção de critérios.",
                Method, sources, [], Limitations, 0, 0, null, inputs.Criteria?.Origin, []);

        sources.Add(new("criteria", inputs.Criteria!.Origin, DeliveryHash.Of(string.Join('\n', items.Select(DeliveryHash.Normalize).Order(StringComparer.Ordinal)))));
        var modelChecks = (review.Requirements ?? []).GroupBy(check => DeliveryHash.Normalize(check.Text)).ToDictionary(group => group.Key, group => group.First());

        // Sem diff e sem conferência gravada que sirva de evidência, "0% coberto" seria um número inventado: não houve o que medir.
        if (inputs.Changes is null && !items.Any(text => modelChecks.TryGetValue(DeliveryHash.Normalize(text), out var recorded) && recorded is { Status: RequirementStatuses.Met, Path: not null, Line: not null }))
            return new(IndicatorIds.Coverage, "Cobertura de requisitos", IndicatorStates.NotMeasurable,
                "O diff que a revisão leu não está disponível (a pasta ou o ramo mudou depois dela, ou não foi possível lê-lo) e não há conferência gravada com arquivo e linha: sem diff não há como achar evidência.",
                Method, sources, [], Limitations, items.Count, 0, null, inputs.Criteria.Origin, []);

        var marks = (inputs.Criteria.Marks ?? []).ToLookup(mark => DeliveryHash.Normalize(mark.Text));
        var results = new List<CriterionResult>();
        var evidence = new List<IndicatorEvidence>();
        foreach (var text in items)
        {
            var id = "c-" + DeliveryHash.Of(DeliveryHash.Normalize(text))[..8];
            modelChecks.TryGetValue(DeliveryHash.Normalize(text), out var check);
            var found = Find(text, check, inputs.Changes, [.. marks[DeliveryHash.Normalize(text)]]);
            if (found.Evidence is { } item) evidence.Add(item with { Ref = id });
            results.Add(new CriterionResult(id, text, found.Evidence is not null, found.Basis, found.Reason));
        }

        results = [.. results.OrderBy(result => result.Text, StringComparer.Ordinal)];
        var covered = results.Count(result => result.Covered);
        return new(IndicatorIds.Coverage, "Cobertura de requisitos", IndicatorStates.Measured, null, Method, sources,
            [.. evidence.OrderBy(item => item.Ref, StringComparer.Ordinal)], Limitations, results.Count, covered, Math.Round(covered / (double)results.Count, 4),
            inputs.Criteria.Origin, results);
    }

    private static List<string> Distinct(IReadOnlyList<string> items)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var kept = new List<string>();
        foreach (var raw in items)
        {
            var text = raw.Trim();
            if (text.Length > 0 && seen.Add(DeliveryHash.Normalize(text))) kept.Add(text);
        }
        return kept;
    }

    private sealed record Found(string Basis, IndicatorEvidence? Evidence, string Reason);

    private static Found Find(string text, RequirementCheck? check, IReadOnlyList<ChangedFile>? changes, IReadOnlyList<CriterionMark> marks)
    {
        if (check is { Status: RequirementStatuses.Met, Path: { } path, Line: { } line })
            return new(EvidenceBases.ModelCheck, new IndicatorEvidence(EvidenceBases.ModelCheck, "", path, line, "Conferência de modelo gravada na revisão, com linha do diff."),
                $"Conferência de modelo gravada na revisão: atendido em {path}:{line}.");

        var references = References(text);
        if (changes is null)
            return new(EvidenceBases.None, null, check is { Status: RequirementStatuses.Partial or RequirementStatuses.NotMet or RequirementStatuses.Unknown }
                ? $"Sem evidência: a conferência de modelo gravada deu '{check.Status}' e o diff não está disponível."
                : "Sem evidência: o diff não está disponível (não foi lido, ou a pasta mudou depois da revisão).");
        foreach (var mark in marks)
        {
            if (FindInTests(mark, changes) is { } cited)
                return new(cited.Kind, cited, $"Evidência: um teste cita {mark.Label} em {cited.Path}:{cited.Line} ({cited.Kind}).");
        }
        var unmarked = marks.Count == 0 ? "" : $"nenhuma linha de teste adicionada cita {string.Join(" ou ", marks.Select(mark => mark.Label))}; ";
        if (references.Count == 0)
            return new(EvidenceBases.None, null, $"Sem evidência: {unmarked}o critério não cita código (caminho ou nome entre crases) e não há conferência de modelo que o dê como atendido.");

        foreach (var reference in references)
        {
            if (FindInDiff(reference, changes) is { } hit)
                return new(hit.Kind, hit, $"Evidência: '{reference.Text}' em {hit.Path}{(hit.Line is null ? "" : $":{hit.Line}")} ({hit.Kind}).");
        }
        return new(EvidenceBases.None, null, $"Sem evidência: {unmarked}o critério cita {string.Join(", ", references.Select(reference => $"'{reference.Text}'"))}, que não aparece em linha adicionada nem em arquivo alterado.");
    }

    // "US-8 CA2" no nome do teste, com os separadores que um nome de método também aceita (US8_CA2). Comentário e teste pulado ou pendente
    // não contam: nenhum dos dois verifica nada.
    private static IndicatorEvidence? FindInTests(CriterionMark mark, IReadOnlyList<ChangedFile> changes)
    {
        var cites = new Regex($@"(?<![A-Za-z0-9])US[-_]?0*{mark.Story}[\s/._#:-]*CA[-_]?0*{mark.Position}(?![0-9])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));
        foreach (var file in changes.OrderBy(file => file.Path, StringComparer.Ordinal))
        {
            if (file.Status == FileStatuses.Deleted || file.SkippedReason is not null || !FileClassifier.IsTestPath(file.Path)) continue;
            var line = file.AddedLines.FirstOrDefault(added => cites.IsMatch(added.Text) && !NotRun().IsMatch(added.Text));
            if (line is not null)
                return new IndicatorEvidence(EvidenceBases.TestChange, "", file.Path, line.NewNumber, "Um teste adicionado cita a história e a posição do critério.");
        }
        return null;
    }

    private sealed record Reference(string Text, bool IsPath);

    private static List<Reference> References(string text)
    {
        var found = new List<Reference>();
        foreach (Match match in Ticks().Matches(text))
        {
            var value = match.Groups[1].Value.Trim();
            if (value.Length >= 2) found.Add(new Reference(value, LooksLikePath(value)));
        }
        foreach (Match match in PathToken().Matches(text))
            if (found.All(reference => reference.Text != match.Value)) found.Add(new Reference(match.Value, true));
        return found;
    }

    private static bool LooksLikePath(string value) => value.Contains('/') || value.Contains('\\') || PathToken().IsMatch(value);

    private static IndicatorEvidence? FindInDiff(Reference reference, IReadOnlyList<ChangedFile> changes)
    {
        var ordered = changes.OrderBy(file => file.Path, StringComparer.Ordinal).ToList();
        if (reference.IsPath)
        {
            var wanted = PlanPaths.Normalize(reference.Text);
            foreach (var file in ordered)
            {
                var path = PlanPaths.Normalize(file.Path);
                var same = string.Equals(path, wanted, StringComparison.OrdinalIgnoreCase) || path.EndsWith("/" + wanted, StringComparison.OrdinalIgnoreCase);
                if (!same || file.Status == FileStatuses.Deleted) continue;
                if (file.AddedLines.FirstOrDefault(line => line.NewNumber is not null) is { } first)
                    return new IndicatorEvidence(Kind(file), "", file.Path, first.NewNumber, "O arquivo citado pelo critério foi alterado com linhas adicionadas.");
            }
            return null;
        }

        IndicatorEvidence? fromTest = null;
        foreach (var file in ordered)
        {
            if (file.Status == FileStatuses.Deleted || file.SkippedReason is not null) continue;
            var line = file.AddedLines.FirstOrDefault(added => added.Text.Contains(reference.Text, StringComparison.Ordinal));
            if (line is null) continue;
            var hit = new IndicatorEvidence(Kind(file), "", file.Path, line.NewNumber, "O nome citado pelo critério aparece numa linha adicionada.");
            if (!FileClassifier.IsTestPath(file.Path)) return hit;
            fromTest ??= hit;
        }
        return fromTest;
    }

    private static string Kind(ChangedFile file) => FileClassifier.IsTestPath(file.Path) ? EvidenceBases.TestChange : EvidenceBases.AddedLine;

    [GeneratedRegex(@"^\s*(?://|/\*|\*|#|\{/\*)|\.(?:skip|todo)\b|(?<![\w.])x(?:it|test|describe)\s*\(|\bSkip\s*=")]
    private static partial Regex NotRun();

    [GeneratedRegex(@"`([^`\r\n]{2,80})`")]
    private static partial Regex Ticks();

    [GeneratedRegex(@"(?<![\w./\\-])(?:[\w-]+[/\\])*[\w-]+\.(?:cs|ts|tsx|js|jsx|py|java|kt|go|rb|rs|php|sql|ya?ml|json|md|vue|svelte)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PathToken();
}
