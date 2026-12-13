using System.Globalization;
using Mariliz.Application.Integrations;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Quality.Assessment.Publication;

/// <summary>
/// O redator de tudo o que sai para o Jira: cada texto passa por ele antes de entrar na prévia, então a prévia já é o conteúdo final.
/// Troca o valor da credencial de teste (enquanto a memória a tem) e qualquer formato de segredo que o scanner conhece, deixa o texto numa
/// linha só e limita o tamanho. Conta os textos em que algo foi omitido, para a prévia dizer.
/// </summary>
internal sealed class PublicationText(ValueRedactor values)
{
    public const string Marker = "[segredo omitido]";

    public int Redactions { get; private set; }

    public string Line(string? text, int max = 300)
    {
        var flat = new string([.. (text ?? "").Select(c => char.IsControl(c) ? ' ' : c)]);
        flat = System.Text.RegularExpressions.Regex.Replace(flat, @"\s+", " ").Trim();
        var safe = SecretScanner.Redact(values.Redact(flat), Marker);
        if (!string.Equals(safe, flat, StringComparison.Ordinal)) Redactions++;
        return safe.Length <= max ? safe : safe[..max] + "…";
    }
}

internal static class PublicationComposer
{
    public const int MaxScenariosInSummary = 30;
    public const int MaxSteps = 40;
    public const int MaxTitle = 120;
    public const string Label = "spock-qa";

    public static IReadOnlyList<RichBlock> Summary(
        AssessmentRecord assessment, ExecutionRecord execution, StoredPlan? plan, PublicationText text, int images)
    {
        var scenarios = execution.Scenarios;
        var blocks = new List<RichBlock>
        {
            RichBlock.Title("Spock Studio: avaliação do sistema"),
            RichBlock.Para(text.Line($"Avaliação {assessment.Id}, execução {execution.RunId} ({ExecutionLabel(execution.State)}), {Period(execution)}.")),
            RichBlock.Para(text.Line($"Ambiente: {EnvironmentLabel(assessment.Environment.Kind)}, {assessment.Environment.BaseUrl}. Código: {SourceText(assessment.Source)}. Plano {Short(execution.PlanHash)}.")),
            RichBlock.Para($"Resultado: {Counts(execution.Totals)}.")
        };

        if (scenarios.Count > 0)
        {
            var lines = scenarios.Take(MaxScenariosInSummary).Select(scenario => ScenarioLine(scenario, text)).ToList();
            if (scenarios.Count > MaxScenariosInSummary) lines.Add($"E mais {scenarios.Count - MaxScenariosInSummary} cenários, que a avaliação no Spock mostra.");
            blocks.Add(RichBlock.Title("Cenários"));
            blocks.Add(RichBlock.Bullets(lines));
        }

        if (images > 0)
            blocks.Add(RichBlock.Para($"Imagens da tela anexadas: {images}. Elas mostram a tela como estava durante o teste, inclusive valores que a aplicação exibia."));
        blocks.Add(RichBlock.Para("Publicado pelo Spock Studio depois da confirmação de quem usa. O resultado vale só para este ambiente e este plano; nenhuma senha de teste foi enviada."));
        return blocks;
    }

    public static IReadOnlyList<RichBlock> Defect(
        AssessmentRecord assessment, ExecutionRecord execution, ScenarioResult scenario, PlanScenario? planned, PublicationText text, int images)
    {
        var blocks = new List<RichBlock>
        {
            RichBlock.Para(text.Line($"Item aberto a partir de uma avaliação do sistema feita pelo Spock Studio (avaliação {assessment.Id}, execução {execution.RunId}).")),
            RichBlock.Title("Resultado observado"),
            RichBlock.Para(text.Line($"{StateLabel(scenario.State)}{(string.IsNullOrWhiteSpace(scenario.Reason) ? "" : ": " + scenario.Reason)}")),
        };

        if (scenario.FailureClass is { } failureClass)
            blocks.Add(RichBlock.Para($"Tipo do problema: {FailureClassifier.Label(failureClass)}. {FailureClassifier.Hint(failureClass)}"));

        if (planned is not null)
        {
            var expectations = new List<string>();
            if (!string.IsNullOrWhiteSpace(planned.Objective)) expectations.Add("Objetivo: " + text.Line(planned.Objective));
            foreach (var criterion in (planned.Acceptance ?? []).Take(10)) expectations.Add("Critério: " + text.Line(criterion));
            if (expectations.Count > 0)
            {
                blocks.Add(RichBlock.Title("O que o cenário confere"));
                blocks.Add(RichBlock.Bullets(expectations));
            }

            var impact = new List<string>();
            if (!string.IsNullOrWhiteSpace(planned.Criticality)) impact.Add("Criticidade: " + CriticalityLabel(planned.Criticality));
            if (!string.IsNullOrWhiteSpace(planned.Risk)) impact.Add("Risco: " + text.Line(planned.Risk));
            if (impact.Count > 0)
            {
                blocks.Add(RichBlock.Title("Impacto"));
                blocks.Add(RichBlock.Bullets(impact));
            }
        }

        var steps = scenario.Steps.Take(MaxSteps).Select(step => StepLine(step, planned, text)).ToList();
        if (steps.Count > 0)
        {
            blocks.Add(RichBlock.Title("Passos executados"));
            blocks.Add(RichBlock.Bullets(steps));
        }

        blocks.Add(RichBlock.Title("Ambiente"));
        blocks.Add(RichBlock.Para(text.Line($"{EnvironmentLabel(assessment.Environment.Kind)}, {assessment.Environment.BaseUrl}. Código: {SourceText(assessment.Source)}. Plano {Short(execution.PlanHash)}.")));
        if (images > 0)
            blocks.Add(RichBlock.Para($"Imagens da tela anexadas: {images}. Elas mostram a tela como estava durante o teste."));
        blocks.Add(RichBlock.Para("Aberto pelo Spock Studio depois da confirmação de quem usa. Nenhuma senha de teste foi enviada."));
        return blocks;
    }

    public static string DefectTitle(ScenarioResult scenario, PublicationText text) =>
        text.Line($"[QA] {scenario.Title}", MaxTitle);

    // O texto do passo vem do plano (o que a pessoa aprovou), nunca do que a página mostrou; o valor digitado fica de fora.
    private static string StepLine(StepResult step, PlanScenario? planned, PublicationText text)
    {
        var plan = planned is not null && step.Index >= 0 && step.Index < planned.Steps.Count ? planned.Steps[step.Index] : null;
        var what = plan is null ? step.Kind : Describe(plan, text);
        var detail = string.IsNullOrWhiteSpace(step.Detail) ? "" : $" ({text.Line(step.Detail, 160)})";
        return $"{step.Index + 1}. {what}: {StepStateLabel(step.State)}{detail}";
    }

    private static string Describe(PlanStep step, PublicationText text)
    {
        var target = step.Target is { } locator ? $" «{text.Line(locator.Value, 80)}»" : "";
        return step.Kind switch
        {
            StepKinds.Open => $"abrir {text.Line(step.Path, 120)}",
            StepKinds.Click => "clicar" + target,
            StepKinds.Fill => "preencher" + target,
            StepKinds.Select => "escolher uma opção" + target,
            StepKinds.Check => "marcar" + target,
            StepKinds.Press => $"pressionar {text.Line(step.Text, 20)}",
            StepKinds.WaitVisible => "esperar ver" + target,
            StepKinds.WaitText => $"esperar o texto «{text.Line(step.Text, 120)}»",
            StepKinds.WaitUrl => $"esperar o endereço {text.Line(step.Path, 120)}",
            StepKinds.WaitResponse => $"esperar a resposta de {text.Line(step.Path, 120)}",
            StepKinds.ConsoleClean => "conferir o console sem erro",
            StepKinds.Request => $"requisição {text.Line(step.Method, 10)} {text.Line(step.Path, 120)}",
            StepKinds.A11y => "conferir acessibilidade",
            _ => step.Kind
        };
    }

    private static string ScenarioLine(ScenarioResult scenario, PublicationText text)
    {
        var reason = string.IsNullOrWhiteSpace(scenario.Reason) ? "" : $" ({text.Line(scenario.Reason, 160)})";
        return $"{text.Line(scenario.Title, 100)}: {StateLabel(scenario.State)}{reason}";
    }

    private static string Counts(ExecutionTotals totals) =>
        $"{totals.Passed} passaram, {totals.Failed} falharam, {totals.Blocked} bloqueados, {totals.Inconclusive} sem conclusão, {totals.NotRun} não rodaram";

    private static string Period(ExecutionRecord execution)
    {
        var start = execution.StartedAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        return execution.FinishedAt is { } end
            ? $"de {start} a {end.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC"
            : $"iniciada em {start} UTC";
    }

    private static string SourceText(AssessmentSource source) => source.State switch
    {
        "repository" => $"{source.Branch ?? "ramo desconhecido"} em {Short(source.Commit)}{(source.Dirty == true ? ", com alterações sem commit" : "")}",
        _ => "não identificado"
    };

    private static string Short(string? value) => string.IsNullOrEmpty(value) ? "?" : value.Length <= 8 ? value : value[..8];

    public static string StateLabel(string state) => state switch
    {
        ScenarioStates.Passed => "passou",
        ScenarioStates.Failed => "falhou",
        ScenarioStates.Blocked => "bloqueado",
        ScenarioStates.Inconclusive => "sem conclusão",
        ScenarioStates.NotRun => "não rodou",
        _ => state
    };

    private static string StepStateLabel(string state) => state switch
    {
        StepStates.Done => "feito",
        StepStates.Unmet => "não se cumpriu",
        StepStates.Blocked => "bloqueado",
        StepStates.Skipped => "não executado",
        _ => state
    };

    private static string ExecutionLabel(string state) => state switch
    {
        ExecutionStates.Finished => "terminou",
        ExecutionStates.Cancelled => "cancelada",
        ExecutionStates.Interrupted => "interrompida",
        ExecutionStates.Failed => "não chegou a rodar",
        ExecutionStates.Running => "em andamento",
        _ => state
    };

    private static string EnvironmentLabel(string kind) => kind switch
    {
        EnvironmentKinds.Local => "local",
        EnvironmentKinds.Development => "desenvolvimento",
        EnvironmentKinds.Staging => "homologação",
        _ => "outro ambiente"
    };

    private static string CriticalityLabel(string value) => value switch
    {
        Criticalities.Critical => "crítica",
        Criticalities.High => "alta",
        Criticalities.Medium => "média",
        Criticalities.Low => "baixa",
        _ => value
    };
}
