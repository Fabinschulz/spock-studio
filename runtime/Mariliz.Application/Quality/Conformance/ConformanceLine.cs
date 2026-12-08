namespace Mariliz.Application.Quality.Conformance;

public static class ConformanceStates
{
    /// <summary>Não houve revisão por modelo (ou o modelo nem estava disponível): nada foi conferido.</summary>
    public const string NotChecked = "not_checked";
    public const string Ran = "ran";
    /// <summary>A pergunta foi feita e o modelo falhou, ou foi pulada por falta de regra aplicável: em nenhum dos dois é aprovação.</summary>
    public const string NotRun = "not_run";
}

/// <summary>
/// A linha de conformidade do relatório, em texto: o estado, o que ele significa e o aviso do que a conformidade mede. Montada a partir
/// do registro gravado, para a tela, o MCP e a conferência da entrega dizerem a mesma coisa.
/// </summary>
/// <param name="Headline">Uma frase com o estado; nunca diz "conforme" nem "aprovado".</param>
/// <param name="Details">Os números e as ressalvas daquele estado, uma frase cada.</param>
/// <param name="Notice">O que a conformidade mede e o que não mede; vai junto da linha em todo estado em que ela rodou ou deveria ter rodado.</param>
public sealed record ConformanceLine(string State, string Headline, IReadOnlyList<string> Details, string Notice)
{
    public const string MeasuresNotice =
        "A conformidade mede a aderência da alteração às regras e skills do Harness gravadas neste projeto (as que a pessoa não editou) e às " +
        "regras QR-* que o projeto declarou em rules:. Não mede a qualidade das regras (se uma regra ruim for seguida, não há achado), não " +
        "verifica se o agente entendeu o pedido, é hipótese de um modelo conferida contra o diff e nunca bloqueia o veredito.";

    /// <summary>A linha numa frase só, para onde não há lista: o texto da ferramenta MCP.</summary>
    public string ToSentence() => $"{Headline} {string.Join(' ', Details)}";

    public static ConformanceLine Of(ReviewRecord review) => review.Conformance is { } report ? Of(report) : NotChecked(review);

    private static ConformanceLine NotChecked(ReviewRecord review)
    {
        var unavailable = review.ModelRuns?.Any(run => run.Purpose == "review") == true;
        var reason = unavailable
            ? "A revisão por modelo foi pedida, mas o modelo de IA não estava disponível, e só ela confere se a alteração seguiu as regras e skills do Harness."
            : "A revisão não usou modelo de IA, e só a revisão por modelo confere se a alteração seguiu as regras e skills do Harness.";
        return new ConformanceLine(ConformanceStates.NotChecked, "Conformidade com o Harness: não verificada.", [reason], MeasuresNotice);
    }

    private static ConformanceLine Of(ConformanceReport report)
    {
        var run = report.Run;
        var details = new List<string>();
        string state;
        string headline;

        switch (run.State)
        {
            case ModelRunStates.Used:
                state = ConformanceStates.Ran;
                headline = report.Findings.Count == 0
                    ? "Conformidade com o Harness: rodou e o modelo não apontou quebra de regra citável no diff."
                    : $"Conformidade com o Harness: rodou e o modelo apontou {Count(report.Findings.Count, "possível quebra", "possíveis quebras")} de regra, a conferir.";
                details.Add($"{Count(report.RulesSent.Count, "regra ou skill usada", "regras ou skills usadas")} na conferência.");
                details.Add($"{Count(run.Accepted, "achado aceito", "achados aceitos")} e {Count(run.Discarded, "descartado", "descartados")} por não citarem a regra ou uma linha adicionada do diff.");
                break;
            case ModelRunStates.Skipped:
                state = ConformanceStates.NotRun;
                headline = "Conformidade com o Harness: não rodou.";
                details.Add(SkippedReason(run.FailureCode));
                break;
            default:
                state = ConformanceStates.NotRun;
                headline = "Conformidade com o Harness: não rodou, o modelo falhou.";
                details.Add($"A chamada ao modelo não respondeu no formato esperado ({run.FailureCode ?? "erro"}). Isso não é aprovação: a alteração não foi conferida contra as regras.");
                break;
        }

        if (report.RulesNotApplicable > 0 && run.FailureCode != ConformanceFailureCodes.RubricNotApplicable)
            details.Add($"{Count(report.RulesNotApplicable, "regra ou skill não se aplica", "regras ou skills não se aplicam")} aos arquivos alterados (o paths: não casa) e não foram enviadas.");
        var edited = report.Omissions.Count(omission => omission.Reason is RubricOmissionReasons.Modified or RubricOmissionReasons.Kept);
        if (edited > 0)
            details.Add($"{Count(edited, "regra ou skill do Harness ficou", "regras ou skills do Harness ficaram")} fora da rubrica porque a pessoa as editou ou manteve a própria versão.");
        var other = report.Omissions.Count - edited;
        if (other > 0)
            details.Add($"{Count(other, "outra regra ou skill ficou", "outras regras ou skills ficaram")} fora da rubrica (ausente, ilegível, grande demais ou fora do escopo).");

        return new ConformanceLine(state, headline, details, MeasuresNotice);
    }

    private static string SkippedReason(string? code) => code switch
    {
        ConformanceFailureCodes.RubricEmpty =>
            "Não há regra ou skill do Harness intacta neste projeto nem regra QR-* declarada em rules:, então não havia contra o que conferir.",
        ConformanceFailureCodes.RubricNotApplicable =>
            "Nenhuma regra ou skill vale para os arquivos alterados (o paths: delas não casa), então a pergunta não foi feita.",
        _ => $"A pergunta não foi feita ({code ?? "motivo desconhecido"})."
    };

    private static string Count(int amount, string one, string many) => amount == 1 ? $"1 {one}" : $"{amount} {many}";
}
