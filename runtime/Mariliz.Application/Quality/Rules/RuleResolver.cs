namespace Mariliz.Application.Quality.Rules;

/// <param name="Source">"engine" quando vale o que o motor define; "project" quando o projeto ajustou a regra e o ajuste foi aceito.</param>
public sealed record ResolvedRule(QualityRule Rule, string Severity, string Mode, string Source);

public sealed record RuleResolution(IReadOnlyList<ResolvedRule> Rules, IReadOnlyList<RuleIssue> Issues)
{
    public int Adjusted => Rules.Count(rule => rule.Source == RuleSources.Project);
}

public static class RuleSources
{
    public const string Engine = "engine";
    public const string Project = "project";
}

/// <summary>
/// Junta as regras do motor com o que o projeto declarou. A precedência é uma só: o projeto pode <b>endurecer</b> qualquer regra
/// (gravidade ou modo mais forte), e pode ajustar à vontade as que não são obrigatórias, mas nunca <b>afrouxar</b> uma regra do
/// piso. Um valor recusado é ignorado e vira um <see cref="RuleIssue"/>; o resto da declaração continua valendo.
/// </summary>
public static class RuleResolver
{
    public static RuleResolution Resolve(IReadOnlyList<QualityRule> canonical, ProjectRuleDeclarations declared)
    {
        var issues = new List<RuleIssue>(declared.Issues);
        var accepted = new Dictionary<string, (string Severity, string Mode)>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var declaration in declared.Declared)
        {
            var rule = canonical.FirstOrDefault(item => string.Equals(item.Id, declaration.Id, StringComparison.Ordinal));
            if (rule is null)
            {
                issues.Add(new RuleIssue(declaration.Id, RuleIssueCodes.UnknownRule, $"A regra {declaration.Id} não existe neste motor: o ajuste foi ignorado."));
                continue;
            }
            if (!seen.Add(rule.Id))
            {
                issues.Add(new RuleIssue(rule.Id, RuleIssueCodes.Duplicate, $"A regra {rule.Id} aparece mais de uma vez em rules: vale só a primeira."));
                continue;
            }

            var severity = rule.Severity;
            var mode = rule.Mode;
            if (declaration.Severity is { } wantedSeverity)
            {
                if (!QualitySeverities.All.Contains(wantedSeverity))
                    issues.Add(new RuleIssue(rule.Id, RuleIssueCodes.InvalidSeverity, $"A gravidade '{wantedSeverity}' de {rule.Id} não existe (use {string.Join(", ", QualitySeverities.All)})."));
                else if (rule.Mandatory && QualitySeverities.Rank(wantedSeverity) < QualitySeverities.Rank(rule.Severity))
                    issues.Add(Weakened(rule, "gravidade", wantedSeverity));
                else
                    severity = wantedSeverity;
            }
            if (declaration.Mode is { } wantedMode)
            {
                if (!RuleModes.IsKnown(wantedMode))
                    issues.Add(new RuleIssue(rule.Id, RuleIssueCodes.InvalidMode, $"O modo '{wantedMode}' de {rule.Id} não existe (use {string.Join(", ", RuleModes.All)})."));
                else if (rule.Mandatory && RuleModes.Rank(wantedMode) < RuleModes.Rank(rule.Mode))
                    issues.Add(Weakened(rule, "modo", wantedMode));
                else
                    mode = wantedMode;
            }
            if (severity != rule.Severity || mode != rule.Mode) accepted[rule.Id] = (severity, mode);
        }

        var rules = canonical.Select(rule => accepted.TryGetValue(rule.Id, out var value)
            ? new ResolvedRule(rule, value.Severity, value.Mode, RuleSources.Project)
            : new ResolvedRule(rule, rule.Severity, rule.Mode, RuleSources.Engine)).ToList();
        return new RuleResolution(rules, issues);
    }

    private static RuleIssue Weakened(QualityRule rule, string what, string wanted) =>
        new(rule.Id, RuleIssueCodes.MandatoryWeakened,
            $"{rule.Id} é uma regra obrigatória: o projeto pode endurecer a {what}, não afrouxá-la ('{wanted}' foi ignorado).");
}
