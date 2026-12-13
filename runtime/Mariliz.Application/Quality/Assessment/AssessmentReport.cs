using System.Globalization;
using System.Text;
using Mariliz.Application.Quality.Assessment.Data;
using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Quality.Assessment;

/// <summary>O relatório de uma execução, em Markdown, com o que a tela precisa para dizer de qual execução ele é.</summary>
public sealed record AssessmentReportView(string Markdown, string RunId, string PlanHash, string State, DateTimeOffset? FinishedAt);

/// <summary>Uma linha do histórico: a avaliação e o que a última execução dela deu. O resultado é o gravado, sem reexecutar nada.</summary>
/// <param name="Verdict">O veredito por regra (<see cref="VerdictCodes"/>); nulo sem execução ou com ela em andamento.</param>
/// <param name="PassRate">A taxa de aprovação (<see cref="PassRate.Formula"/>); nula quando nenhum cenário passou, falhou ou ficou sem conclusão.</param>
public sealed record AssessmentHistoryItem(
    string Id,
    DateTimeOffset CreatedAt,
    string State,
    string Kind,
    string BaseUrl,
    string? ExecutionState,
    DateTimeOffset? FinishedAt,
    ExecutionTotals? Totals,
    bool HasReport,
    string? Verdict = null,
    double? PassRate = null);

/// <param name="Executed">Avaliações com uma execução que chegou ao fim (terminou, foi cancelada, interrompida ou falhou).</param>
/// <param name="Scenarios">Soma dos cenários da última execução de cada avaliação.</param>
public sealed record AssessmentHistoryCounts(int Assessments, int Open, int Cancelled, int Executed, ExecutionTotals Scenarios);

/// <summary>Uma execução que terminou, na série de tendência. É a última execução de uma avaliação: executar de novo apaga a anterior.</summary>
public sealed record TrendPoint(string AssessmentId, DateTimeOffset FinishedAt, ExecutionTotals Totals, double? Rate, string Verdict);

/// <param name="Read">O histórico do git foi lido. Falso sem repositório, sem commit na avaliação ou com o git indisponível.</param>
/// <param name="Complete">Falso quando o git devolveu mais commits do que o motor lê: a contagem é a dos mais recentes.</param>
public sealed record ChangeSource(bool Read, int Commits, bool Complete);

/// <summary>
/// A cobertura do mapa e o risco (QD-13) de uma avaliação de referência: a mais recente do projeto que tem o mapa de rotas lido. Mostra a
/// data do mapa, quantos itens ficaram fora da conta e diz quando o resultado não vale (o plano mudou depois da execução).
/// </summary>
/// <param name="ResultsValid">O plano gravado é o que rodou na última execução. Falso: o resultado não é ligado aos itens, e a cobertura é zero.</param>
/// <param name="ItemsShown">O motor devolve no máximo <see cref="CoverageCalculator.MaxItems"/> itens, nesta ordem: último resultado falhou, sem cenário, mais mudanças.</param>
public sealed record HistoryCoverage(
    string AssessmentId, DateTimeOffset MapScannedAt, bool ResultsValid, string Formula, CoverageSummary Summary, IReadOnlyList<CoverageItem> Items,
    int ItemsShown, ChangeSource Changes, IReadOnlyList<string> Limitations);

/// <param name="Trend">As execuções terminadas, da mais antiga à mais nova. O gráfico só aparece com <paramref name="TrendMinimum"/> delas (QD-16).</param>
/// <param name="Coverage">Nulo quando nenhuma avaliação do projeto tem o mapa de rotas lido, ou quando o painel não foi pedido (leitura sem git).</param>
public sealed record AssessmentHistory(
    AssessmentHistoryCounts Counts, IReadOnlyList<AssessmentHistoryItem> Items, IReadOnlyList<TrendPoint> Trend, int TrendMinimum, string PassRateFormula,
    HistoryCoverage? Coverage = null);

/// <summary>
/// O relatório em Markdown, montado só do que o motor gravou: o registro da avaliação, o plano e o resultado. Nada aqui consulta a
/// aplicação nem a memória de credenciais, então ler o relatório depois não traz segredo nenhum. O texto que veio do plano ou da
/// página é dado: sai numa linha só e sem marcação, para não virar estrutura do relatório.
/// </summary>
public static partial class AssessmentReportRenderer
{
    private const int MaxText = 160;

    public static string Render(AssessmentRecord assessment, ExecutionRecord execution, StoredPlan? plan, DataInventory? data = null, IReadOnlyList<PlanVersion>? versions = null, StoredSurface? map = null)
    {
        var text = new StringBuilder();
        text.Append("# Relatório da avaliação do sistema\n\n");
        text.Append("Este relatório tem sempre as mesmas 15 seções, cada uma com o dado gravado ou dizendo que não há. Nas seções 1 a 11 e na 13, tudo é **fato** lido do resultado gravado. "
            + "O que é dedução vem marcado como **inferência** e o que é sugestão como **recomendação** (seções 12 e 14).\n\n");
        Sections(text, new ReportContext(assessment, execution, plan, data, versions, map));
        return text.ToString();
    }

    private static void Scenario(StringBuilder text, int number, ScenarioResult scenario, PlanScenario? planned, PlanScenario? current)
    {
        void Line(string value = "") => text.Append(value).Append('\n');
        Line($"### {number}. {Inline(scenario.Title)}: {ScenarioLabel(scenario.State)}");
        Line();
        // O que o plano diz do cenário só vale para este resultado quando o plano é o que rodou.
        if (current is { Criticality: { } criticality }) Line($"Criticidade: {CriticalityLabel(criticality)}.");
        if (current?.Objective is { Length: > 0 } objective) Line($"Objetivo: {Inline(objective)}");
        if (current?.Risk is { Length: > 0 } risk) Line($"Risco se quebrar sem ninguém ver: {Inline(risk)}");
        if (current is { Criticality: not null } || current?.Objective is { Length: > 0 } || current?.Risk is { Length: > 0 }) Line();
        if (scenario.Reason is { } reason) Line($"{Inline(reason)}" + (scenario.Code is { } code ? $" (`{Code(code)}`)" : ""));
        if (scenario.Reason is not null) Line();
        if (scenario.FailureClass is { } failureClass)
        {
            Line($"Tipo do problema: {FailureClassifier.Label(failureClass)}. {FailureClassifier.Hint(failureClass)}");
            Line();
        }
        if (planned?.Writes is { Count: > 0 } writes)
        {
            Line("Alterações declaradas pelo cenário: " + string.Join(", ", writes.Select(write => $"`{Code(write.Method)} {Code(write.Path)}`")) + ".");
            Line();
        }

        if (scenario.Steps.Count > 0)
        {
            Line("| Passo | O que faz | Resultado | Duração |");
            Line("| --- | --- | --- | --- |");
            foreach (var step in scenario.Steps)
            {
                var what = planned is not null && step.Index >= 0 && step.Index < planned.Steps.Count ? Describe(planned.Steps[step.Index]) : step.Kind;
                var detail = step.Detail is { Length: > 0 } ? $" ({Inline(step.Detail)})" : "";
                Line($"| {step.Index + 1} | {what} | {StepLabel(step.State)}{detail} | {step.DurationMs} ms |");
            }
            Line();
        }

        foreach (var step in scenario.Steps.Where(step => step.Accessibility is { Count: > 0 }))
        {
            Line($"Acessibilidade, passo {step.Index + 1} (regras decididas pelo Spock sobre o retrato de acessibilidade da página):");
            Line();
            Line("| Regra | Resultado | Verificados | Violações |");
            Line("| --- | --- | --- | --- |");
            foreach (var rule in step.Accessibility!)
                Line($"| {Inline(A11yRules.Label(rule.Rule))} (`{Code(rule.Rule)}`) | {A11yLabel(rule.Status)} | {rule.Checked} | {rule.Violations} |");
            Line();
            foreach (var rule in step.Accessibility!)
                foreach (var finding in rule.Findings)
                    Line($"- `{Code(rule.Rule)}`: {Inline(finding)}");
            if (step.Accessibility!.Any(rule => rule.Findings.Count > 0)) Line();
        }

        foreach (var note in scenario.Notes) Line($"> {Inline(note)}");
        if (scenario.Notes.Count > 0) Line();
    }

    // Os fatos da execução na ordem em que o Spock os viu. Passo que deu certo não entra: está na tabela do cenário, e a linha do tempo
    // fica curta o bastante para mostrar onde a execução parou, falhou ou esperou a pessoa.
    private static void Timeline(StringBuilder text, IReadOnlyList<TimelineEvent> timeline, ExecutionRecord execution)
    {
        void Line(string value = "") => text.Append(value).Append('\n');
        var shown = timeline.Where(item => !(item.Kind == TimelineKinds.StepFinished && item.State == StepStates.Done)).ToList();
        Line("### Linha do tempo");
        Line();
        Line("O que aconteceu na execução, com o horário em que o Spock viu cada coisa. Os passos que deram certo ficam só na tabela de cada cenário.");
        Line();
        Line("| Horário | O que aconteceu |");
        Line("| --- | --- |");
        foreach (var item in shown) Line($"| {At(item.At)} | {Describe(item, execution)} |");
        Line();
    }

    private static string Describe(TimelineEvent item, ExecutionRecord execution)
    {
        var scenario = item.ScenarioId is null ? null : execution.Scenarios.FirstOrDefault(candidate => candidate.ScenarioId == item.ScenarioId);
        var name = scenario is null ? Inline(item.ScenarioId ?? "") : Inline(scenario.Title);
        var code = item.Code is { } value ? $" (`{Code(value)}`)" : "";
        return item.Kind switch
        {
            TimelineKinds.RunStarted => "A execução começou.",
            TimelineKinds.ScenarioStarted => $"O cenário \"{name}\" começou.",
            TimelineKinds.StepFinished => $"Passo {(item.StepIndex ?? 0) + 1} do cenário \"{name}\": {StepLabel(item.State ?? "")}{code}.",
            TimelineKinds.ScenarioFinished => $"O cenário \"{name}\" terminou: {ScenarioLabel(item.State ?? "")}{code}.",
            TimelineKinds.Paused => "A pessoa pausou a execução.",
            TimelineKinds.Resumed => "A pessoa retomou a execução.",
            TimelineKinds.RunFinished => (item.State switch
            {
                ExecutionStates.Cancelled => "A execução foi cancelada",
                ExecutionStates.Interrupted => "A execução foi interrompida",
                ExecutionStates.Failed => "A execução não chegou a rodar cenário",
                _ => "A execução terminou"
            }) + code + ".",
            _ => Inline(item.Kind)
        };
    }

    // O que o passo faz, em palavras, para quem lê o relatório sem o plano. O texto digitado é dado do plano; a senha nunca aparece.
    private static string Describe(PlanStep step)
    {
        var target = step.Target is { } locator ? $"{(locator.By == LocatorKinds.Role && locator.Role is { } role ? role : locator.By)} \"{Inline(locator.Value)}\"" : null;
        var description = step.Kind switch
        {
            StepKinds.Open => $"abrir {Inline(step.Path ?? "")}",
            StepKinds.Click => $"clicar em {target}",
            StepKinds.Fill when step.Secret is { } secret => $"preencher {target} com {(secret == SecretRefs.Password ? "a senha de teste" : "o usuário de teste")}",
            StepKinds.Fill => $"preencher {target} com \"{Inline(step.Text ?? "")}\"",
            StepKinds.Select => $"escolher \"{Inline(step.Text ?? "")}\" em {target}",
            StepKinds.Check => $"marcar {target}",
            StepKinds.Press => $"pressionar {Inline(step.Text ?? "")}",
            StepKinds.WaitVisible => $"esperar ver {target}",
            StepKinds.WaitText => $"esperar o texto \"{Inline(step.Text ?? "")}\"",
            StepKinds.WaitUrl => $"esperar o endereço {Inline(step.Path ?? "")}",
            StepKinds.WaitResponse => $"esperar a resposta {Inline(step.Method ?? "GET")} {Inline(step.Path ?? "")}" + (step.Status is { } status ? $" com {status}" : ""),
            StepKinds.ConsoleClean => "esperar o console sem erro",
            StepKinds.Request => $"chamar a API {Inline(step.Method ?? "GET")} {Inline(step.Path ?? "")}, esperando {step.Status}"
                + (step.Auth is not null ? ", com a credencial de teste na autenticação" : "")
                + (step.Body is not null && ApiPlan.Placeholders.Any(marker => step.Body.Contains(marker, StringComparison.Ordinal)) ? ", com a credencial de teste no corpo" : "")
                + (step.Shape is { Count: > 0 } shape ? $", conferindo a forma de {shape.Count} caminho(s) do corpo" : ""),
            StepKinds.A11y => step.Text is { } rule ? $"conferir a regra de acessibilidade {Inline(A11yRules.Label(rule))}" : "conferir todas as regras de acessibilidade da página",
            _ => step.Kind
        };
        return description;
    }

    private static string A11yLabel(string status) => status switch
    {
        A11yStatuses.Passed => "atende",
        A11yStatuses.Violated => "não atende",
        A11yStatuses.NotApplicable => "sem elemento na página",
        _ => status
    };

    private static string Verdict(ExecutionRecord execution)
    {
        var totals = execution.Totals;
        var all = totals.Passed + totals.Failed + totals.Blocked + totals.Inconclusive + totals.NotRun;
        return execution.State switch
        {
            ExecutionStates.Failed => "A execução não chegou a rodar nenhum cenário" + (execution.Code is { } code ? $" (`{Code(code)}`)." : "."),
            ExecutionStates.Cancelled => $"A execução foi cancelada: {totals.Passed} de {all} cenário(s) passaram antes disso.",
            ExecutionStates.Interrupted => $"O Spock foi encerrado no meio da execução: {totals.Passed} de {all} cenário(s) passaram antes disso.",
            ExecutionStates.Running => "A execução ainda não terminou.",
            _ when all == 0 => "O plano não tinha cenário.",
            _ when totals.Passed == all => all == 1 ? "O único cenário passou." : $"Todos os {all} cenários passaram.",
            _ => $"{totals.Passed} de {all} cenário(s) passaram; {all - totals.Passed} não passaram."
        };
    }

    private static string CredentialsText(string state) => state == ExecutionStates.Interrupted
        ? "A senha de teste ficava só na memória do Spock e não existe mais depois que ele foi encerrado. Ela não está neste relatório nem em nenhum arquivo da avaliação."
        : "A senha de teste ficou só na memória do Spock e foi descartada quando a execução terminou. Ela não está neste relatório nem em nenhum arquivo da avaliação.";

    private static string SourceText(AssessmentSource source)
    {
        if (source.State != GitStates.Repository || source.Commit is null) return "a versão do código não foi identificada";
        var branch = source.Branch is { } name ? $", ramo {Inline(name)}" : "";
        return $"commit `{Short(source.Commit)}`{branch}" + (source.Dirty == true ? ", com alterações locais sem commit" : "");
    }

    private static string EnvironmentLabel(string kind) => kind switch
    {
        EnvironmentKinds.Local => "neste computador",
        EnvironmentKinds.Development => "desenvolvimento",
        EnvironmentKinds.Staging => "homologação",
        EnvironmentKinds.Other => "outro ambiente autorizado",
        _ => kind
    };

    private static string ExecutionLabel(string state) => state switch
    {
        ExecutionStates.Finished => "terminou",
        ExecutionStates.Cancelled => "cancelada",
        ExecutionStates.Interrupted => "interrompida",
        ExecutionStates.Failed => "não chegou a executar",
        ExecutionStates.Running => "em andamento",
        _ => state
    };

    private static string ScenarioLabel(string state) => state switch
    {
        ScenarioStates.Passed => "passou",
        ScenarioStates.Failed => "falhou",
        ScenarioStates.Blocked => "bloqueado",
        ScenarioStates.Inconclusive => "sem conclusão",
        ScenarioStates.NotRun => "não rodou",
        _ => state
    };

    private static string StepLabel(string state) => state switch
    {
        StepStates.Done => "feito",
        StepStates.Unmet => "não se cumpriu",
        StepStates.Blocked => "não pôde ser feito",
        StepStates.Skipped => "pulado",
        _ => state
    };

    private static string At(DateTimeOffset moment) => moment.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC";

    private static string Short(string hash) => hash.Length <= 12 ? hash : hash[..12];

    // Dentro de um trecho de código a barra não escapa nada: sai só o que fecharia o trecho.
    private static string Code(string value) => Inline(value.Replace("`", "", StringComparison.Ordinal)).Replace("\\", "", StringComparison.Ordinal);

    // Uma linha só, no tamanho de uma frase, sem as marcas que o Markdown lê: o que veio do plano ou da página não vira título,
    // tabela, link nem código dentro do relatório.
    internal static string Inline(string value)
    {
        var builder = new StringBuilder(Math.Min(value.Length, MaxText) + 8);
        foreach (var character in value)
        {
            if (builder.Length >= MaxText)
            {
                builder.Append("...");
                break;
            }
            if (char.IsControl(character) || char.IsWhiteSpace(character)) builder.Append(builder.Length == 0 || builder[^1] == ' ' ? "" : " ");
            else if (character is '\\' or '`' or '*' or '_' or '[' or ']' or '<' or '>' or '|' or '#' or '!') builder.Append('\\').Append(character);
            else builder.Append(character);
        }
        return builder.ToString().TrimEnd();
    }
}
