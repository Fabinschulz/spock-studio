using Mariliz.Application.Quality.Assessment;

namespace Mariliz.Application.Analysis.Parity;

/// <summary>
/// O desfecho de cada cenário de uma observação, das duas execuções gravadas. Função pura: não lê disco nem relógio. Quem diz verde ou vermelho é
/// o juiz da avaliação do sistema de cada lado; aqui só se compara um lado com o outro. Só verde nos dois lados concorda, só verde num e vermelho
/// no outro diverge, e todo o resto é "Sem dado": nunca reprovação.
/// </summary>
public static class ParityObservationReading
{
    /// <param name="legacyActive">A execução que a observação iniciou no legado ainda está em curso no motor, mesmo sem registro gravado.</param>
    public static ParityObservationView Derive(ParityObservation link, ExecutionRecord? legacy, ExecutionRecord? modern, bool legacyActive = false, bool modernActive = false)
    {
        var scenarios = link.Scenarios.Select(scenario =>
        {
            var legacySide = Side(link.Legacy, legacy, scenario.Id, legacyActive);
            var modernSide = Side(link.Modern, modern, scenario.Id, modernActive);
            var (outcome, reason) = Outcome(legacySide.State, modernSide.State);
            return new ParityScenarioOutcome(scenario.Id, scenario.Title, scenario.LegacyCapabilityId, scenario.ModernCapabilityId, legacySide, modernSide, outcome, reason);
        }).ToList();
        var facts = scenarios
            .GroupBy(scenario => (scenario.LegacyCapabilityId, scenario.ModernCapabilityId))
            .Select(group => new ParityObservedFact(
                group.Key.LegacyCapabilityId, group.Key.ModernCapabilityId, group.Count(scenario => scenario.Outcome == ParityOutcomes.Agree),
                group.Count(scenario => scenario.Outcome == ParityOutcomes.Diverge)))
            .Where(fact => fact.Passed + fact.Failed > 0)
            .ToList();
        var totals = new ParityObservationTotals(
            scenarios.Count(scenario => scenario.Outcome == ParityOutcomes.Agree), scenarios.Count(scenario => scenario.Outcome == ParityOutcomes.Diverge),
            scenarios.Count(scenario => scenario.Outcome == ParityOutcomes.NoData));
        var running = scenarios.Any(scenario => scenario.Legacy.State == ParitySideStates.Running || scenario.Modern.State == ParitySideStates.Running);
        return new ParityObservationView(
            link.Id, link.Sequence, link.ScenariosHash, link.Legacy, link.Modern, link.Author, link.RequestedAt,
            running ? ParityObservationStates.Running : ParityObservationStates.Finished, scenarios, facts, totals, BlindSpots(totals));
    }

    private static ParityScenarioSide Side(ParityObservedSide side, ExecutionRecord? execution, string scenarioId, bool active)
    {
        var own = execution is not null && string.Equals(execution.RunId, side.RunId, StringComparison.Ordinal);
        // Entre o pedido e o primeiro registro a avaliação ainda não tem nada desta execução, ou tem o resultado da anterior: ela está rodando.
        if (!own && active) return new ParityScenarioSide(ParitySideStates.Running, null);
        if (execution is null) return new ParityScenarioSide(ParitySideStates.Missing, ParitySideCodes.ExecutionMissing);
        // A avaliação guarda um resultado por vez, e o anterior só some quando a execução nova começa a gravar: o que está lá pode ser de antes da
        // observação, ou de uma execução que a pessoa rodou depois. Nenhum dos dois é o dos cenários que ela mandou observar.
        if (!own) return new ParityScenarioSide(ParitySideStates.Missing, ParitySideCodes.OtherExecution);
        // O resultado parcial de uma execução em andamento ainda muda: nada dele conta antes do fim.
        if (execution.State == ExecutionStates.Running) return new ParityScenarioSide(ParitySideStates.Running, null);
        var result = execution.Scenarios.FirstOrDefault(scenario => scenario.ScenarioId == scenarioId);
        if (result is null) return new ParityScenarioSide(ParitySideStates.Missing, ParitySideCodes.ScenarioMissing);
        // Um estado que este leitor não conhece não vira verde nem vermelho.
        return new ParityScenarioSide(ParitySideStates.Executed.Contains(result.State) ? result.State : ParitySideStates.Inconclusive, null);
    }

    private static (string Outcome, string? Reason) Outcome(string legacy, string modern)
    {
        var legacyObserved = ParitySideStates.Observed(legacy);
        var modernObserved = ParitySideStates.Observed(modern);
        if (!legacyObserved) return (ParityOutcomes.NoData, modernObserved ? ParityNoDataReasons.LegacyNotObserved : ParityNoDataReasons.NeitherObserved);
        if (!modernObserved) return (ParityOutcomes.NoData, ParityNoDataReasons.ModernNotObserved);
        if (legacy != modern) return (ParityOutcomes.Diverge, null);
        return legacy == ParitySideStates.Passed ? (ParityOutcomes.Agree, null) : (ParityOutcomes.NoData, ParityNoDataReasons.BothFailed);
    }

    private static List<ParityBlindSpot> BlindSpots(ParityObservationTotals totals)
    {
        var spots = new List<ParityBlindSpot>
        {
            new("observed_scope", "Só o que estes cenários exercitam foi observado: um cenário verde nos dois lados não diz que o resto da capacidade se comporta igual, e a capacidade sem cenário segue sem comportamento observado.", null),
            new("environment_version_unknown", "O Spock não sabe qual versão de cada aplicação estava publicada no ambiente quando os cenários rodaram: o resultado vale para o que estava lá naquele momento.", null)
        };
        if (totals.NoData > 0)
            spots.Add(new ParityBlindSpot("scenarios_without_data", $"{totals.NoData} cenário(s) sem dado: não rodaram até o fim num dos lados, ou ficaram vermelhos nos dois. Nenhum deles conta a favor nem contra.", null));
        return spots;
    }
}
