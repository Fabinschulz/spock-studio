using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Quality.Conformance;

/// <summary>
/// Uma quebra de regra que o modelo apontou e o motor conferiu: a regra existe na rubrica enviada, o trecho citado dela está no texto
/// dela, e arquivo, linha e trecho do diff existem entre as linhas adicionadas. É hipótese e nunca bloqueia.
/// </summary>
/// <param name="RuleId">O id na rubrica: o componente do Harness (<c>mariliz.rule.general</c>) ou a regra <c>QR-*</c> declarada.</param>
/// <param name="RuleQuote">O trecho da regra que o modelo citou, já conferido contra o texto dela.</param>
/// <param name="Excerpt">O trecho real da linha adicionada, não o que o modelo escreveu.</param>
public sealed record ConformanceFinding(string RuleId, string RuleQuote, string Path, int Line, string Excerpt, string Title, string Explanation);

/// <summary>O que a pergunta de conformidade devolve do <see cref="ModelReviewer"/>: a chamada e as quebras que valeram.</summary>
public sealed record ConformanceOutcome(ModelRun Run, IReadOnlyList<ConformanceFinding> Findings);

public static class ConformanceFailureCodes
{
    /// <summary>Não há regra nem skill do Harness intacta, nem regra QR-* declarada: nada contra o que conferir.</summary>
    public const string RubricEmpty = "RUBRIC_EMPTY";
    /// <summary>Há rubrica, mas nenhuma regra vale para os arquivos desta alteração (os globs <c>paths:</c> não casam).</summary>
    public const string RubricNotApplicable = "RUBRIC_NOT_APPLICABLE";
    /// <summary>A pessoa pediu a conferência e não há provedor de IA configurado: a pergunta nem foi feita.</summary>
    public const string ModelNotConfigured = "MODEL_NOT_CONFIGURED";
}

/// <summary>
/// O resultado da conformidade no relatório da revisão (<see cref="ReviewRecord.Conformance"/>), só quando a pessoa a pede
/// (<see cref="ReviewOptions.CheckConformance"/>); nulo na revisão simples e nas revisões antigas. O que mede: aderência da alteração às regras e skills que o Harness gravou e às regras
/// <c>QR-*</c> que o projeto declarou. Não mede a qualidade das regras nem se o agente entendeu o pedido.
/// </summary>
/// <param name="Run">
/// A chamada: <c>used</c> (o modelo respondeu no contrato), <c>failed</c> (não rodou, nunca é aprovação) ou <c>skipped</c> (a pergunta
/// nem foi feita; <see cref="ModelRun.FailureCode"/> diz por quê, como <see cref="ConformanceFailureCodes.RubricEmpty"/>).
/// <see cref="ModelRun.Accepted"/> e <see cref="ModelRun.Discarded"/> contam as quebras que valeram e as descartadas por não citarem a regra ou o diff.
/// </param>
/// <param name="Findings">As quebras aceitas; as mesmas viram achados <see cref="ReviewRules.Conformance"/> na lista de achados.</param>
/// <param name="RulesSent">Os ids das regras e skills que foram ao modelo, as que valem para os arquivos da alteração.</param>
/// <param name="RulesNotApplicable">Quantas entradas da rubrica ficaram de fora porque o <c>paths:</c> delas não casa com nenhum arquivo alterado.</param>
/// <param name="Omissions">Arquivos do Harness que não entraram na rubrica (a pessoa os modificou ou mantém a versão dela, sumiram ou não couberam).</param>
public sealed record ConformanceReport(
    ModelRun Run,
    IReadOnlyList<ConformanceFinding> Findings,
    IReadOnlyList<string> RulesSent,
    int RulesNotApplicable,
    IReadOnlyList<RubricOmission> Omissions);

/// <summary>As entradas da rubrica que valem para os arquivos de uma alteração.</summary>
public sealed record RubricSelection(IReadOnlyList<RubricEntry> Applicable, int NotApplicable);

public static class RubricSelector
{
    /// <summary>
    /// Uma regra sem <c>paths:</c> vale para o projeto todo; com <c>paths:</c>, só se algum arquivo analisado da alteração casa com um dos globs.
    /// Só os arquivos que o modelo vai ver contam: o que não foi analisado linha a linha não pode quebrar regra com citação conferível.
    /// </summary>
    public static RubricSelection For(HarnessRubric rubric, ChangeSet changes)
    {
        var paths = changes.Files.Where(file => file.Analyzable && file.Hunks.Count > 0).Select(file => file.Path).ToList();
        var applicable = rubric.Entries
            .Where(entry => entry.AppliesTo.Count == 0 || entry.AppliesTo.Any(glob => paths.Any(path => PathGlob.IsMatch(glob, path))))
            .ToList();
        return new RubricSelection(applicable, rubric.Entries.Count - applicable.Count);
    }
}
