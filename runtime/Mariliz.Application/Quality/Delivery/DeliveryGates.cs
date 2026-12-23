using System.Globalization;
using Mariliz.Application.Quality.Rules;

namespace Mariliz.Application.Quality.Delivery;

/// <summary>
/// Aplica a política aos indicadores. Cada gate mede um fato (atendido, falhou ou desconhecido) e o modo diz o que a falha faz: blocking
/// bloqueia, warning pede uma pessoa, informative só registra. Faltar o insumo nunca é aprovação: é "desconhecido", e pede entrada. Todo
/// resultado traz o porquê (o que foi observado, o limite e o efeito). Bloquear aqui impede a conclusão automática da tarefa pelo Spock;
/// impedir o merge ou o PR no provedor é outra entrega, e este resultado não faz isso.
/// </summary>
internal static class DeliveryGates
{
    private enum Fact { Met, Failed, Unknown }

    private sealed record GateMeasure(Fact Fact, string Observed, string Limit);

    public static DeliveryGateReport Evaluate(GatePolicy policy, DeliveryInputs inputs, DeliveryIndicators indicators)
    {
        var results = new List<GateOutcome>();
        foreach (var gate in policy.Gates)
        {
            var measure = Measure(gate, inputs, indicators);
            var status = Status(measure.Fact, gate.Mode);
            results.Add(new GateOutcome(gate.Definition.Id, gate.Definition.Name, gate.Definition.Indicator, status, gate.Mode, gate.Definition.Mandatory, gate.Source,
                measure.Observed, measure.Limit, Why(gate, measure, status)));
        }

        var outcome = results.Any(result => result.Status == DeliveryGateStatuses.Blocked) ? DeliveryGateStatuses.Blocked
            : results.Any(result => result.Status == DeliveryGateStatuses.NeedsInput) ? DeliveryGateStatuses.NeedsInput
            : DeliveryGateStatuses.Passed;
        return new DeliveryGateReport(outcome, outcome == DeliveryGateStatuses.Blocked, results, policy.Issues, policy.Source);
    }

    private static string Status(Fact fact, string mode) => fact switch
    {
        Fact.Met => DeliveryGateStatuses.Passed,
        Fact.Failed => mode switch
        {
            RuleModes.Blocking => DeliveryGateStatuses.Blocked,
            RuleModes.Warning => DeliveryGateStatuses.NeedsInput,
            _ => DeliveryGateStatuses.Passed
        },
        _ => mode == RuleModes.Informative ? DeliveryGateStatuses.Passed : DeliveryGateStatuses.NeedsInput
    };

    private static string Why(ResolvedGate gate, GateMeasure measure, string status)
    {
        var effect = measure.Fact switch
        {
            Fact.Met => "Dentro do limite.",
            Fact.Failed when gate.Mode == RuleModes.Informative => "Fora do limite, mas o gate é informativo: não bloqueia nem pede entrada.",
            Fact.Failed => status == DeliveryGateStatuses.Blocked ? "Fora do limite e o gate bloqueia: a conclusão automática não segue." : "Fora do limite: uma pessoa precisa conferir.",
            _ when gate.Mode == RuleModes.Informative => "Não deu para medir, mas o gate é informativo: não bloqueia nem pede entrada.",
            _ => "Não deu para medir: falta o insumo, e a falta nunca vale como aprovação. Uma pessoa precisa fornecê-lo."
        };
        return $"{gate.Definition.Id} ({gate.Definition.Indicator}): {measure.Observed}; limite: {measure.Limit}. {effect}";
    }

    private static GateMeasure Measure(ResolvedGate gate, DeliveryInputs inputs, DeliveryIndicators indicators) => gate.Definition.Id switch
    {
        DeliveryGateIds.CriteriaPresent => indicators.Coverage.State == IndicatorStates.Measured
            ? new(Fact.Met, $"{indicators.Coverage.Total} critério(s) identificado(s), origem {indicators.Coverage.CriteriaOrigin}", "ao menos 1 critério")
            : new(Fact.Unknown, "nenhum critério de aceite identificado", "ao menos 1 critério"),
        DeliveryGateIds.ReviewFresh => inputs.Freshness switch
        {
            DeliveryFreshnessValues.Fresh => new(Fact.Met, "a pasta de trabalho é a que a revisão leu", "revisão fresca"),
            DeliveryFreshnessValues.NotApplicable => new(Fact.Met, "a revisão é de ramo ou de commit, que não se compara com a pasta de agora", "revisão fresca"),
            DeliveryFreshnessValues.Stale => new(Fact.Failed, "a pasta de trabalho mudou depois da revisão", "revisão fresca"),
            _ => new(Fact.Unknown, "não deu para saber se a pasta de trabalho mudou depois da revisão", "revisão fresca")
        },
        DeliveryGateIds.NoOpenCritical => OpenCritical(inputs),
        DeliveryGateIds.TestsObserved => indicators.Tests.Execution switch
        {
            TestExecutionStates.Passed => new(Fact.Met, "execução de testes observada e aprovada", "execução observada e aprovada"),
            TestExecutionStates.Failed => new(Fact.Failed, "uma execução de testes concluída falhou", "execução observada e aprovada"),
            _ => new(Fact.Unknown, "tests_not_observed: nenhuma execução de testes foi observada", "execução observada e aprovada")
        },
        DeliveryGateIds.CriteriaWithEvidence => indicators.Coverage is { State: IndicatorStates.Measured, Ratio: { } ratio }
            ? new(ratio >= gate.MinCoverage ? Fact.Met : Fact.Failed, $"cobertura {Percent(ratio)} ({indicators.Coverage.Covered} de {indicators.Coverage.Total} critérios)", $"cobertura de ao menos {Percent(gate.MinCoverage)}")
            : new(Fact.Unknown, "sem critérios, a cobertura não foi medida", $"cobertura de ao menos {Percent(gate.MinCoverage)}"),
        DeliveryGateIds.ScopeWithinPlan => indicators.Plan.State == IndicatorStates.Measured
            ? new(indicators.Plan.ExtraScope.Count <= gate.MaxExtraFiles ? Fact.Met : Fact.Failed, $"{indicators.Plan.ExtraScope.Count} arquivo(s) fora de qualquer passo do plano", $"no máximo {gate.MaxExtraFiles} arquivo(s) fora do plano")
            : new(Fact.Unknown, "sem plano conferível, o escopo não foi medido", $"no máximo {gate.MaxExtraFiles} arquivo(s) fora do plano"),
        DeliveryGateIds.ScreensChecked => ScreensChecked(inputs),
        _ => new(Fact.Unknown, "gate sem medição neste motor", "sem limite")
    };

    // Só há o que conferir quando o projeto oferece a conferência e a alteração mexe em tela; sem o diff, vale conferir.
    private static GateMeasure ScreensChecked(DeliveryInputs inputs)
    {
        const string limit = "conferência observada e aprovada";
        if (!inputs.VisualCheckOffered) return new(Fact.Met, "não se aplica: o projeto não tem o script check:visual", limit);
        // Revisão de branch ou de commit não relê o diff: vale a lista de arquivos que ela gravou.
        List<string> paths = [.. inputs.Changes?.Select(file => file.Path) ?? inputs.View.Review.Files.Select(file => file.Path)];
        if ((inputs.Changes is not null || paths.Count > 0) && !paths.Any(TouchesScreen)) return new(Fact.Met, "não se aplica: a alteração não mexe em tela", limit);

        var runs = (inputs.View.Review.Gates ?? []).Concat(inputs.ExtraGates ?? []).Where(gate => gate.Kind == GateKinds.Visual).ToList();
        if (runs.Any(gate => gate.State == GateStates.Failed)) return new(Fact.Failed, "a conferência das telas falhou: há corte, aperto ou sobreposição", limit);
        return runs.Any(gate => gate.State == GateStates.Passed)
            ? new(Fact.Met, "telas conferidas em celular e computador, sem problema", limit)
            : new(Fact.Unknown, "visual_not_observed: nenhuma conferência das telas foi observada", limit);
    }

    private static bool TouchesScreen(string path) =>
        InterfaceDetectors.IsScreenFile(path) || path.EndsWith(".css", StringComparison.OrdinalIgnoreCase) || path.Replace('\\', '/').EndsWith("/shared/ui/theme.ts", StringComparison.Ordinal);

    private static GateMeasure OpenCritical(DeliveryInputs inputs)
    {
        var view = inputs.View;
        var resolved = view.Decisions.Where(decision => FindingDecisions.Resolves(decision.Decision)).Select(decision => decision.FindingId).ToHashSet(StringComparer.Ordinal);
        var blocking = view.Review.Findings.Count(finding => ReviewJudges.IsBlocking(finding) && !resolved.Contains(finding.Id));
        var critical = view.Review.Findings.Count(finding => finding.Severity == QualitySeverities.Critical && !resolved.Contains(finding.Id));
        var fact = blocking == 0 && critical == 0 ? Fact.Met : Fact.Failed;
        return new(fact, $"{blocking} achado(s) bloqueante(s) e {critical} crítico(s) em aberto", "nenhum em aberto");
    }

    private static string Percent(double value) => (value * 100).ToString("0.#", CultureInfo.InvariantCulture) + "%";
}
