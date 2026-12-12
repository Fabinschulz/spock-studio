using System.Text.RegularExpressions;
using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Quality.Delivery;

/// <summary>
/// Cobertura de requisitos: critérios com evidência ÷ critérios identificados. A evidência é sempre uma linha do diff, achada por uma
/// regra que se confere (o critério cita um caminho ou um nome entre crases), ou a conferência de modelo que a revisão já gravou, com
/// arquivo e linha. Não há leitura de significado: um critério em prosa, sem citar código, só ganha evidência pela conferência
/// registrada, e sem ela fica "sem evidência". Isso subestima a cobertura de propósito: o que o Spock não prova não conta.
/// </summary>
internal static partial class RequirementCoverage
{
    public const string Method =
        "requirements-coverage/1: cobertura = critérios com evidência ÷ critérios identificados (sem critérios, ou sem o diff lido e sem conferência gravada com arquivo e linha, não mensurável). "
        + "Um critério tem evidência quando (1) a conferência de modelo gravada na revisão o deu como 'met' com arquivo e linha do diff (model-check); "
        + "ou (2) ele cita um caminho de arquivo, ou um nome entre crases, e esse arquivo foi alterado com linhas adicionadas ou o nome aparece numa linha "
        + "adicionada de produção (added-line) ou de teste (test-change). Sem leitura de significado: critério em prosa sem citar código só ganha evidência por (1).";

    private static readonly string[] Limitations =
    [
        "Só conta a evidência que se prova por regra: um critério em prosa, sem citar código, aparece sem evidência mesmo que a alteração o atenda.",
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

        var results = new List<CriterionResult>();
        var evidence = new List<IndicatorEvidence>();
        foreach (var text in items)
        {
            var id = "c-" + DeliveryHash.Of(DeliveryHash.Normalize(text))[..8];
            modelChecks.TryGetValue(DeliveryHash.Normalize(text), out var check);
            var found = Find(text, check, inputs.Changes);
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

    private static Found Find(string text, RequirementCheck? check, IReadOnlyList<ChangedFile>? changes)
    {
        if (check is { Status: RequirementStatuses.Met, Path: { } path, Line: { } line })
            return new(EvidenceBases.ModelCheck, new IndicatorEvidence(EvidenceBases.ModelCheck, "", path, line, "Conferência de modelo gravada na revisão, com linha do diff."),
                $"Conferência de modelo gravada na revisão: atendido em {path}:{line}.");

        var references = References(text);
        if (changes is null)
            return new(EvidenceBases.None, null, check is { Status: RequirementStatuses.Partial or RequirementStatuses.NotMet or RequirementStatuses.Unknown }
                ? $"Sem evidência: a conferência de modelo gravada deu '{check.Status}' e o diff não está disponível."
                : "Sem evidência: o diff não está disponível (não foi lido, ou a pasta mudou depois da revisão).");
        if (references.Count == 0)
            return new(EvidenceBases.None, null, "Sem evidência: o critério não cita código (caminho ou nome entre crases) e não há conferência de modelo que o dê como atendido.");

        foreach (var reference in references)
        {
            if (FindInDiff(reference, changes) is { } hit)
                return new(hit.Kind, hit, $"Evidência: '{reference.Text}' em {hit.Path}{(hit.Line is null ? "" : $":{hit.Line}")} ({hit.Kind}).");
        }
        return new(EvidenceBases.None, null, $"Sem evidência: o critério cita {string.Join(", ", references.Select(reference => $"'{reference.Text}'"))}, que não aparece em linha adicionada nem em arquivo alterado.");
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

    [GeneratedRegex(@"`([^`\r\n]{2,80})`")]
    private static partial Regex Ticks();

    [GeneratedRegex(@"(?<![\w./\\-])(?:[\w-]+[/\\])*[\w-]+\.(?:cs|ts|tsx|js|jsx|py|java|kt|go|rb|rs|php|sql|ya?ml|json|md|vue|svelte)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PathToken();
}
