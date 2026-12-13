using System.Globalization;
using System.Text;
using Mariliz.Application.Quality.Assessment.Data;

namespace Mariliz.Application.Quality.Assessment;

// As 15 seções do relatório. Cada uma diz o dado gravado ou diz que não há; nenhuma consulta a aplicação, o git ou a memória de credenciais.
public static partial class AssessmentReportRenderer
{
    private sealed record ReportContext(AssessmentRecord Assessment, ExecutionRecord Execution, StoredPlan? Plan, DataInventory? Data, IReadOnlyList<PlanVersion>? Versions, StoredSurface? Map)
    {
        public AssessmentVerdict Verdict { get; } = VerdictRules.Decide(Execution, Plan)
            ?? new AssessmentVerdict(VerdictCodes.Inconclusive, VerdictCodes.Label(VerdictCodes.Inconclusive), VerdictRules.Statements[0], []);

        public PassRate Rate { get; } = PassRate.Of(Execution.Totals);

        public bool PlanIsCurrent => CoverageCalculator.ResultsMatch(Execution, Plan);

        // O plano só fala desta execução se é o que rodou: sem isso, o texto dele (criticidade, origem) não vale para o resultado.
        public PlanScenario? Planned(string scenarioId) => PlanIsCurrent ? Plan!.Plan.Scenarios.FirstOrDefault(item => item.Id == scenarioId) : null;
    }

    private static void Sections(StringBuilder text, ReportContext context)
    {
        Summary(text, context);
        PlanContext(text, context);
        Scope(text, context);
        EnvironmentSection(text, context);
        Impact(text, context);
        Results(text, context);
        ExpectedObserved(text, context);
        Failures(text, context);
        Evidence(text, context);
        TestData(text, context);
        Metrics(text, context);
        Coverage(text, context);
        Limits(text, context);
        Recommendations(text, context);
        HistoryAndNext(text, context);
    }

    // 1
    private static void Summary(StringBuilder text, ReportContext context)
    {
        void Line(string value = "") => text.Append(value).Append('\n');
        var execution = context.Execution;
        Line("## 1. Resumo executivo");
        Line();
        Line($"**Veredito: {context.Verdict.Label}.** Regra que decidiu: {context.Verdict.Rule}");
        Line();
        Line(Verdict(execution));
        Line();
        Line(RateSentence(context.Rate));
        Line();
        Line($"Fórmula: {PassRate.Formula}");
        Line();
        Line("| Passou | Falhou | Bloqueado | Sem conclusão | Não rodou |");
        Line("| --- | --- | --- | --- | --- |");
        var totals = execution.Totals;
        Line($"| {totals.Passed} | {totals.Failed} | {totals.Blocked} | {totals.Inconclusive} | {totals.NotRun} |");
        Line();
        if (context.Verdict.Findings.Count > 0)
        {
            Line("O que pesou no veredito (cenários que não passaram e a criticidade de cada um):");
            Line();
            foreach (var item in context.Verdict.Findings)
                Line($"- {Inline(item.Title)}: {ScenarioLabel(item.State)}, criticidade {CriticalityLabel(item.Criticality)}{(item.Declared ? "" : " (o plano não diz: vale média)")}.");
            Line();
        }
        Line($"As regras do veredito valem nesta ordem. {VerdictRules.CriticalityNote}");
        Line();
        for (var index = 0; index < VerdictRules.Statements.Count; index++) Line($"{index + 1}. {VerdictRules.Statements[index]}");
        Line();
        Line("O estado de cada cenário vem de uma regra do Spock, que olha o que cada passo devolveu e o que está gravado como evidência. "
            + "\"Passou\" quer dizer que as expectativas do plano se cumpriram. Não quer dizer que o sistema inteiro foi coberto.");
        Line();
    }

    private static string RateSentence(PassRate rate) => rate.Rate is { } value
        ? $"Taxa de aprovação: {Percent(value)} ({rate.Passed} ÷ {rate.Base}). Bloqueados: {rate.Blocked}. Não rodados: {rate.NotRun}."
        : $"Taxa de aprovação: sem valor, porque nenhum cenário passou, falhou ou ficou sem conclusão. Bloqueados: {rate.Blocked}. Não rodados: {rate.NotRun}.";

    private static string Percent(double value) => (value * 100).ToString("0.#", CultureInfo.InvariantCulture) + "%";

    private static string CriticalityLabel(string value) => value switch
    {
        Criticalities.Critical => "crítica",
        Criticalities.High => "alta",
        Criticalities.Medium => "média",
        Criticalities.Low => "baixa",
        _ => Inline(value)
    };

    // 2
    private static void PlanContext(StringBuilder text, ReportContext context)
    {
        void Line(string value = "") => text.Append(value).Append('\n');
        var (assessment, execution) = (context.Assessment, context.Execution);
        Line("## 2. Contexto e versão do plano");
        Line();
        Line($"- Avaliação: `{assessment.Id}`");
        Line($"- Código: {SourceText(assessment.Source)}");
        // A versão que rodou, pela impressão do plano: um resultado de antes das versões não tem, e o relatório só diz a impressão.
        var version = context.Versions is null ? null : PlanVersions.Of(context.Versions, execution.PlanHash);
        Line($"- Plano: {(version is null ? "" : $"versão {version.Number}, ")}`{Short(execution.PlanHash)}`" + (version is null ? "" : $", aprovado em {At(version.ApprovedAt)}"));
        Line($"- Execução: `{execution.RunId}`, {ExecutionLabel(execution.State)}");
        Line($"- Início: {At(execution.StartedAt)}");
        if (execution.FinishedAt is { } finished) Line($"- Fim: {At(finished)}");
        if (!context.PlanIsCurrent)
            Line("- O plano gravado agora não é o que rodou (foi trocado depois): a criticidade e a origem dos cenários não foram conferidas para este resultado.");
        Line();
    }

    // 3
    private static void Scope(StringBuilder text, ReportContext context)
    {
        void Line(string value = "") => text.Append(value).Append('\n');
        Line("## 3. Escopo e o que ficou de fora");
        Line();
        Line($"- Cenários no resultado: {context.Execution.Scenarios.Count}.");
        if (context.Plan is null) Line("- O plano gravado não está disponível: não há como dizer que telas e endpoints ele percorre.");
        else
        {
            if (!context.PlanIsCurrent) Line("- O plano gravado agora não é o que rodou: o escopo abaixo é o do plano de agora, e não o desta execução.");
            var targets = context.Plan.Plan.Scenarios.SelectMany(RegressionSelector.TargetsOf).DistinctBy(target => (target.Endpoint, target.Path, target.Method)).ToList();
            var pages = targets.Where(target => !target.Endpoint).Select(target => target.Path).Order(StringComparer.Ordinal).ToList();
            var endpoints = targets.Where(target => target.Endpoint).Select(target => $"{target.Method} {target.Path}").Order(StringComparer.Ordinal).ToList();
            Line($"- Telas que o plano abre ou espera: {Listed(pages)}");
            Line($"- Endpoints que o plano chama, espera ou declara escrever: {Listed(endpoints)}");
        }
        var notRun = context.Execution.Scenarios.Where(item => item.State == ScenarioStates.NotRun).ToList();
        Line(notRun.Count == 0 ? "- Cenários que ficaram sem rodar: nenhum." : $"- Cenários que ficaram sem rodar: {string.Join(", ", notRun.Select(item => Inline(item.Title)))}.");
        Line(context.Map is null
            ? "- O que o plano não percorre: sem dado, porque o mapa de rotas desta avaliação não foi lido (aba Mapa). Sem ele o relatório não diz o que ficou de fora."
            : "- O que o plano não percorre está na seção 12, contra o mapa de rotas lido do código.");
        Line("- Fora do escopo por construção: o relatório nada afirma sobre o que o plano não abre nem chama, nem sobre outros ambientes, navegadores ou tamanhos de janela.");
        Line();
    }

    private static string Listed(IReadOnlyList<string> values)
    {
        const int Max = 20;
        if (values.Count == 0) return "nenhum.";
        var shown = string.Join(", ", values.Take(Max).Select(value => $"`{Code(value)}`"));
        return values.Count > Max ? $"{shown} e mais {values.Count - Max}." : shown + ".";
    }

    // 4
    private static void EnvironmentSection(StringBuilder text, ReportContext context)
    {
        void Line(string value = "") => text.Append(value).Append('\n');
        var environment = context.Assessment.Environment;
        var check = context.Assessment.Check;
        Line("## 4. Ambiente");
        Line();
        Line($"- Ambiente: {Inline(EnvironmentLabel(environment.Kind))}, {Inline(environment.BaseUrl)}");
        Line($"- Origens permitidas: {string.Join(", ", environment.AllowedOrigins.Select(origin => $"`{Code(origin)}`"))}.");
        Line(environment.ReadOnlyOrigins.Count == 0
            ? "- Origens só de leitura: nenhuma."
            : $"- Origens só de leitura (nada é escrito nelas): {string.Join(", ", environment.ReadOnlyOrigins.Select(origin => $"`{Code(origin)}`"))}.");
        Line($"- Rede privada permitida: {(environment.AllowPrivateNetwork ? "sim" : "não")}.");
        Line($"- Conferência do ambiente em {At(check.At)}: " + (check.Reachable
            ? $"respondeu{(check.Status is { } status ? $" com {status}" : "")}; sinal de autenticação: {AuthLabel(check.AuthenticationHint)}."
            : $"não respondeu{(check.ProblemCode is { } problem ? $" (`{Code(problem)}`)" : "")}."));
        Line();
    }

    private static string AuthLabel(string hint) => hint switch
    {
        AuthenticationHints.Challenge => "a aplicação pediu credencial (401, 403 ou cabeçalho de autenticação)",
        AuthenticationHints.LoginRedirect => "a aplicação redirecionou para uma tela de entrada",
        AuthenticationHints.None => "nenhum",
        _ => Inline(hint)
    };

    // 5
    private static void Impact(StringBuilder text, ReportContext context)
    {
        void Line(string value = "") => text.Append(value).Append('\n');
        Line("## 5. Análise de impacto");
        Line();
        var origins = context.Execution.Scenarios.Select(item => (item.Title, Planned: context.Planned(item.ScenarioId))).Where(item => item.Planned?.Origin is { Length: > 0 }).ToList();
        if (origins.Count > 0)
        {
            Line("Origem declarada no plano para cada cenário (o texto é de quem escreveu o plano):");
            Line();
            foreach (var (title, planned) in origins) Line($"- {Inline(title)}: {Inline(planned!.Origin!)}");
        }
        else Line("Nenhum cenário deste resultado declara de onde veio (campo de origem do plano).");
        Line();
        Line("A análise do que mudou no código e das telas e endpoints que a mudança toca (natureza, confiança e fonte) é calculada na hora a partir do diff do projeto e **não é gravada com a execução**. "
            + "Este relatório não a repete: abra a aba Plano para ver o impacto de agora.");
        Line();
    }

    // 6
    private static void Results(StringBuilder text, ReportContext context)
    {
        void Line(string value = "") => text.Append(value).Append('\n');
        Line("## 6. Cenários e resultado");
        Line();
        if (context.Execution.Scenarios.Count == 0) Line("Nenhum cenário chegou a ser executado.");
        for (var index = 0; index < context.Execution.Scenarios.Count; index++)
        {
            var scenario = context.Execution.Scenarios[index];
            Scenario(text, index + 1, scenario, context.Plan?.Plan.Scenarios.FirstOrDefault(item => item.Id == scenario.ScenarioId), context.Planned(scenario.ScenarioId));
        }
    }

    // 7
    private static void ExpectedObserved(StringBuilder text, ReportContext context)
    {
        void Line(string value = "") => text.Append(value).Append('\n');
        Line("## 7. Esperado × observado");
        Line();
        var rows = new List<string>();
        foreach (var scenario in context.Execution.Scenarios)
        {
            var planned = context.Plan?.Plan.Scenarios.FirstOrDefault(item => item.Id == scenario.ScenarioId);
            foreach (var step in scenario.Steps.Where(step => step.State != StepStates.Done))
            {
                var expected = planned is not null && step.Index >= 0 && step.Index < planned.Steps.Count ? Describe(planned.Steps[step.Index]) : step.Kind;
                var observed = StepLabel(step.State) + (step.Detail is { Length: > 0 } ? $": {Inline(step.Detail)}" : "") + (step.Code is { } code ? $" (`{Code(code)}`)" : "");
                rows.Add($"| {Inline(scenario.Title)} | {step.Index + 1} | {expected} | {observed} |");
            }
        }
        if (rows.Count == 0) Line("Nenhum passo deixou de se cumprir: tudo o que o plano esperou, em cada passo que rodou, foi observado.");
        else
        {
            Line("Só os passos em que o esperado e o observado não coincidem (os que se cumpriram estão na tabela de cada cenário, na seção 6):");
            Line();
            Line("| Cenário | Passo | Esperado | Observado |");
            Line("| --- | --- | --- | --- |");
            foreach (var row in rows) Line(row);
        }
        Line();
        var criteria = context.Execution.Scenarios.Select(item => (item.Title, Planned: context.Planned(item.ScenarioId))).Where(item => item.Planned?.Acceptance is { Count: > 0 }).ToList();
        if (criteria.Count == 0) return;
        Line("Critérios de aceite declarados no plano. O Spock **não os executa**: são o que a pessoa confere ao ler este resultado.");
        Line();
        foreach (var (title, planned) in criteria)
        {
            Line($"- {Inline(title)}:");
            foreach (var item in planned!.Acceptance!) Line($"  - {Inline(item)}");
        }
        Line();
    }

    // 8
    private static void Failures(StringBuilder text, ReportContext context)
    {
        void Line(string value = "") => text.Append(value).Append('\n');
        Line("## 8. Falhas classificadas");
        Line();
        var classes = FailureClassifier.Count(context.Execution.Scenarios);
        if (classes.Count == 0)
        {
            Line(context.Execution.Scenarios.Any(item => item.State != ScenarioStates.Passed)
                ? "Os cenários que não passaram não trazem código de motivo que a tabela do Spock classifique (por exemplo, os que a pessoa cancelou ou que o encerramento do Spock interrompeu)."
                : "Nenhum cenário deixou de passar: não há falha a classificar.");
            Line();
            return;
        }
        Line("Os cenários que não passaram, por tipo de problema:");
        Line();
        Line("| Tipo | Cenários | O que fazer |");
        Line("| --- | --- | --- |");
        foreach (var (name, count) in classes) Line($"| {FailureClassifier.Label(name)} | {count} | {FailureClassifier.Hint(name)} |");
        Line();
        Line("O tipo sai do código de motivo de cada cenário, por uma tabela do Spock. Um problema de infraestrutura não diz nada sobre a aplicação.");
        Line();
    }

    // 9
    private static void Evidence(StringBuilder text, ReportContext context)
    {
        void Line(string value = "") => text.Append(value).Append('\n');
        Line("## 9. Evidências");
        Line();
        var all = context.Execution.Scenarios.SelectMany(item => item.Evidence).ToList();
        if (all.Count == 0)
        {
            Line("Nenhuma evidência foi gravada nesta execução.");
            Line();
            return;
        }
        var images = all.Count(item => item.Kind == "screenshot");
        Line($"{all.Count} arquivo(s), {all.Sum(item => (long)item.Bytes)} bytes: {images} imagem(ns) da tela e {all.Count - images} de texto. O relatório lista o arquivo e o hash, nunca o conteúdo.");
        Line();
        foreach (var scenario in context.Execution.Scenarios.Where(item => item.Evidence.Count > 0))
        {
            Line($"Cenário {Inline(scenario.Title)}:");
            Line();
            foreach (var evidence in scenario.Evidence)
                Line($"- passo {evidence.StepIndex + 1}, `{Code(evidence.File)}`, {evidence.Bytes} bytes, sha256 `{Short(evidence.Sha256)}`");
            Line();
        }
    }

    // 10
    private static void TestData(StringBuilder text, ReportContext context)
    {
        void Line(string value = "") => text.Append(value).Append('\n');
        Line("## 10. Dados de teste e limpeza");
        Line();
        // Só aparece com o plano de dados que rodou: sem ele, o Spock não escreveu em banco nenhum.
        if (context.Data is not null)
        {
            DataReportSection.Write(text, context.Data);
            return;
        }
        Line("Esta execução não usou plano de dados de teste: o Spock não criou nem apagou linha de banco nenhum. Qualquer dado usado veio da própria aplicação.");
        Line();
    }

    // 11
    private static void Metrics(StringBuilder text, ReportContext context)
    {
        void Line(string value = "") => text.Append(value).Append('\n');
        var execution = context.Execution;
        Line("## 11. Métricas e fórmulas");
        Line();
        var steps = execution.Scenarios.SelectMany(item => item.Steps).ToList();
        var ran = steps.Where(step => step.State != StepStates.Skipped).ToList();
        Line($"- {RateSentence(context.Rate)}");
        Line($"- Fórmula da taxa: {PassRate.Formula}");
        Line($"- Passos: {steps.Count}, dos quais {steps.Count(step => step.State != StepStates.Done)} não terminaram como feitos (expectativa não cumprida, bloqueio ou passo pulado).");
        Line(ran.Count == 0
            ? "- Tempo dos passos: sem dado, porque nenhum passo rodou."
            : $"- Tempo dos passos que rodaram: {ran.Sum(step => step.DurationMs)} ms no total, {(long)Math.Round(ran.Average(step => (double)step.DurationMs))} ms em média.");
        if (execution.FinishedAt is { } finished) Line($"- Duração da execução, do início ao fim: {(long)(finished - execution.StartedAt).TotalMilliseconds} ms.");
        var rules = steps.Where(step => step.Accessibility is not null).SelectMany(step => step.Accessibility!).ToList();
        Line(rules.Count == 0
            ? "- Acessibilidade: nenhuma regra foi conferida nesta execução."
            : $"- Acessibilidade: {rules.Count} conferência(s) de regra, {rules.Count(rule => rule.Status == A11yStatuses.Violated)} com violação.");
        Line();
    }

    // 12
    private static void Coverage(StringBuilder text, ReportContext context)
    {
        void Line(string value = "") => text.Append(value).Append('\n');
        Line("## 12. Riscos e lacunas de cobertura");
        Line();
        if (context.Map is null)
        {
            Line("Sem dado: o mapa de rotas desta avaliação não foi lido (aba Mapa), e sem ele não há como dizer que telas e endpoints do sistema o plano deixou de percorrer.");
            Line();
            return;
        }
        var (summary, items) = CoverageCalculator.Calculate(context.Map.Items, context.Plan?.Plan, CoverageCalculator.ResultsOf(context.Execution, context.Plan), null);
        Line($"**Fato:** cobertura do mapa = {summary.Covered} de {summary.Total} telas e endpoints"
            + (summary.Rate is { } rate ? $" ({Percent(rate)})" : "")
            + $"; telas {summary.PagesCovered} de {summary.Pages}, endpoints {summary.EndpointsCovered} de {summary.Endpoints}. Com cenário no plano, tenha passado ou não: {summary.WithScenario}.");
        Line();
        Line($"Fórmula: {CoverageCalculator.Formula}.");
        Line();
        Line($"**Fato:** o mapa foi lido do código em {At(context.Map.ScannedAt)}. Itens do código com caminho montado em execução ou curinga ficam fora da conta ({summary.OutOfCalculation}); o que o mapa não leu não está nem coberto nem descoberto.");
        Line();
        if (!context.PlanIsCurrent)
        {
            Line("**Inferência:** o plano gravado agora não é o que rodou, então o resultado de antes não é ligado aos itens e a cobertura é zero.");
            Line();
        }
        var gaps = items.Where(item => !item.Covered).ToList();
        if (summary.Total == 0) Line("O mapa não tem tela nem endpoint com caminho conhecido: não há o que cobrir.");
        else if (summary.Covered == summary.Total) Line("Todas as telas e endpoints do mapa têm um cenário que passou.");
        else
        {
            Line("**Inferência:** os itens abaixo ainda não têm um cenário que passou, e são o risco que o relatório consegue apontar. São dois sinais lado a lado, sem nota única, com os que falharam primeiro. "
                + "O terceiro sinal, quantas vezes o arquivo que declara o item mudou, vem do histórico do git e está no painel do projeto: este relatório só lê o que o motor gravou e não consulta o git.");
            Line();
            Line("| Item | Cenário no plano | Último resultado |");
            Line("| --- | --- | --- |");
            foreach (var item in gaps.Take(20))
                Line($"| {(item.Item.Kind == SurfaceKinds.Endpoint ? $"{Code(item.Item.Method ?? "GET")} " : "")}`{Code(item.Item.Path ?? "")}` | {(item.HasScenario ? "sim" : "não")} | {ResultLabel(item.LastResult)} |");
            if (summary.Total - summary.Covered - Math.Min(gaps.Count, 20) is > 0 and var rest) Line($"| e mais {rest} item(ns) | | |");
        }
        Line();
    }

    private static string ResultLabel(string result) => result == CoverageResults.None ? "sem resultado" : ScenarioLabel(result);

    // 13
    private static void Limits(StringBuilder text, ReportContext context)
    {
        void Line(string value = "") => text.Append(value).Append('\n');
        Line("## 13. Limites da execução");
        Line();
        foreach (var limit in context.Assessment.Limitations.Concat(context.Execution.Limitations).Distinct(StringComparer.Ordinal))
            Line($"- {Inline(limit)}");
        if (context.Data is not null)
            Line("- O Spock não confirma que o banco marcado como de teste é de teste: vale o que a pessoa marcou. A credencial de escrita ficou só na memória e não está neste relatório nem em nenhum arquivo da avaliação.");
        Line($"- {CredentialsText(context.Execution.State)}");
        Line("- As evidências são o texto e as imagens que a página mostrou, guardados na pasta de dados do Spock, e não no repositório do projeto. Apagar a avaliação apaga as evidências.");
        Line("- O veredito, a taxa e a cobertura são contas sobre o que o plano pediu. Não medem a qualidade do sistema nem substituem a leitura de quem conhece o produto.");
        Line();
    }

    // 14
    private static void Recommendations(StringBuilder text, ReportContext context)
    {
        void Line(string value = "") => text.Append(value).Append('\n');
        Line("## 14. Recomendações");
        Line();
        var advice = new List<string>();
        switch (context.Verdict.Code)
        {
            case VerdictCodes.Rejected:
                advice.Add("Não liberar: abrir um defeito para cada cenário crítico ou de criticidade alta que falhou por comportamento da aplicação.");
                break;
            case VerdictCodes.Inconclusive:
                advice.Add("Não liberar com base neste resultado: resolver o que impediu a conclusão e rodar de novo, pelo menos, os cenários críticos que não concluíram.");
                break;
            case VerdictCodes.ApprovedWithCaveats:
                advice.Add("Liberar só depois de ler as ressalvas: cada cenário que não passou está listado na seção 1, com a criticidade que pesou.");
                break;
        }
        foreach (var (name, count) in FailureClassifier.Count(context.Execution.Scenarios))
            advice.Add($"{count} cenário(s) do tipo {FailureClassifier.Label(name)}: {FailureClassifier.Hint(name)}");
        if (context.Map is not null)
        {
            var (summary, _) = CoverageCalculator.Calculate(context.Map.Items, context.Plan?.Plan, CoverageCalculator.ResultsOf(context.Execution, context.Plan), null);
            if (summary.Total > summary.WithScenario)
                advice.Add($"{summary.Total - summary.WithScenario} tela(s) ou endpoint(s) do mapa não têm cenário: criar cenário para os que importam (aba Plano, \"Criar cenário no rascunho\").");
        }
        if (context.PlanIsCurrent && context.Execution.Scenarios.Any(item => context.Planned(item.ScenarioId)?.Criticality is null))
            advice.Add("Dizer a criticidade de cada cenário no plano: sem ela, todos valem média e o veredito não distingue o que é crítico.");
        if (advice.Count == 0) Line("Nenhuma recomendação a partir deste resultado.");
        foreach (var item in advice) Line($"- **Recomendação:** {item}");
        Line();
    }

    // 15
    private static void HistoryAndNext(StringBuilder text, ReportContext context)
    {
        void Line(string value = "") => text.Append(value).Append('\n');
        Line("## 15. Histórico e próximos passos");
        Line();
        if (context.Versions is { Count: > 0 } versions)
        {
            Line("Versões aprovadas do plano desta avaliação:");
            Line();
            Line("| Versão | Impressão | Aprovada em | O que mudou |");
            Line("| --- | --- | --- | --- |");
            foreach (var version in versions)
                Line($"| {version.Number}{(version.Hash == context.Execution.PlanHash ? " (a que rodou)" : "")} | `{Short(version.Hash)}` | {At(version.ApprovedAt)} | {Changes(version)} |");
            Line();
        }
        else
        {
            Line("Esta avaliação não tem versão de plano gravada (a execução é anterior às versões).");
            Line();
        }
        if (context.Execution.Timeline is { Count: > 0 } timeline) Timeline(text, timeline, context.Execution);
        else
        {
            Line("Esta execução não tem linha do tempo gravada (o resultado é anterior a ela).");
            Line();
        }
        Line("Esta é a última execução da avaliação: rodar de novo a substitui. A comparação entre avaliações está em \"Painel e histórico\", na lista ao lado.");
        Line();
        Line("**Recomendação:** corrigir o que o veredito apontou, rodar de novo e comparar com esta execução no painel.");
        Line();
    }

    private static string Changes(PlanVersion version) => version.Changes switch
    {
        null => "primeira versão",
        { Any: false } => "nada",
        var changes => $"{changes.Added.Count} novo(s), {changes.Changed.Count} alterado(s), {changes.Removed.Count} removido(s)"
    };
}
