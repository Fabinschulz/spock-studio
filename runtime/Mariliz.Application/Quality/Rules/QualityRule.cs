namespace Mariliz.Application.Quality.Rules;

/// <summary>Como o motor decide uma regra: padrão sobre o diff, análise do projeto, execução de comando, modelo ou fonte externa.</summary>
public static class RuleValidations
{
    public const string Deterministic = "deterministic";
    public const string Analysis = "analysis";
    public const string Execution = "execution";
    public const string Model = "model";
    public const string ExternalSource = "external-source";
}

/// <summary>O que uma regra faz com a entrega: só informa, pede conferência ou bloqueia. Do mais fraco para o mais forte.</summary>
public static class RuleModes
{
    public const string Informative = "informative";
    public const string Warning = "warning";
    public const string Blocking = "blocking";

    public static readonly IReadOnlyList<string> All = [Informative, Warning, Blocking];

    public static int Rank(string mode) => mode switch { Blocking => 2, Warning => 1, _ => 0 };

    public static bool IsKnown(string? mode) => mode is Informative or Warning or Blocking;
}

/// <summary>De onde a regra vem. Hoje só o motor; as camadas de cima (organização, portfólio) entram quando a DD-2 as definir.</summary>
public static class RuleScopes
{
    public const string Engine = "engine";
}

/// <summary>
/// A regra no modelo canônico da Q4 (QD-1, opção B). É derivada das <see cref="ReviewRule"/> do motor: nada do que o veredito faz
/// hoje muda. <paramref name="Mandatory"/> marca o piso: o arquivo do projeto pode endurecer a regra, nunca afrouxá-la.
/// </summary>
public sealed record QualityRule(
    string Id,
    string Title,
    string Category,
    string Severity,
    string Confidence,
    string Judge,
    string Validation,
    string Mode,
    bool Mandatory,
    string Scope,
    string Expected,
    string Suggestion);

public static class RuleCatalog
{
    /// <summary>As regras do motor no modelo canônico, na ordem em que o motor as declara.</summary>
    public static IReadOnlyList<QualityRule> Canonical { get; } = [.. ReviewRules.All.Select(Of)];

    /// <summary>O modo do achado. Revisões gravadas antes da Q4 não o têm, e valem pela mesma regra que o veredito sempre usou.</summary>
    public static string ModeOf(ReviewFinding finding) => finding.Mode ?? DefaultMode(finding.Severity, finding.Confidence);

    /// <summary>
    /// As regras que o projeto não pode pedir que bloqueiem: o que o modelo aponta é hipótese, e a conformidade só vale com a conferência
    /// de uma pessoa. Quem bloqueia é o juiz determinístico.
    /// </summary>
    public static bool NeverBlocks(string id) => id == ReviewRules.Conformance;

    public static QualityRule? Find(string id) => Canonical.FirstOrDefault(rule => string.Equals(rule.Id, id, StringComparison.Ordinal));

    private static QualityRule Of(ReviewRule rule)
    {
        var validation = ValidationOf(rule.Judge);
        var mode = DefaultMode(rule.Severity, rule.Confidence);
        // O piso são as regras que o motor prova sozinho e que bloqueiam: segredo de provedor, arquivo de credencial e conflito de merge.
        var mandatory = mode == RuleModes.Blocking && validation == RuleValidations.Deterministic;
        return new QualityRule(rule.Id, rule.Title, rule.Category, rule.Severity, rule.Confidence, rule.Judge, validation, mode, mandatory, RuleScopes.Engine, rule.Expected, rule.Suggestion);
    }

    // A mesma regra de decisão do veredito: só o que o motor provou (confirmado) e é grave bloqueia.
    internal static string DefaultMode(string severity, string confidence) =>
        ReviewJudges.IsBlocking(severity, confidence) ? RuleModes.Blocking
        : severity == QualitySeverities.Informational ? RuleModes.Informative
        : RuleModes.Warning;

    private static string ValidationOf(string judge) => judge switch
    {
        JudgeIds.Architecture => RuleValidations.Analysis,
        JudgeIds.Execution => RuleValidations.Execution,
        JudgeIds.Model or JudgeIds.Requirements => RuleValidations.Model,
        JudgeIds.Supply => RuleValidations.ExternalSource,
        _ => RuleValidations.Deterministic
    };
}
