namespace Mariliz.Application.Analysis.Parity;

/// <summary>Se os pares de capacidades dos cenários foram conferidos contra a leitura da paridade.</summary>
public static class ParityCapabilityChecks
{
    public const string Checked = "checked";
    // A leitura veio cortada: um id que não aparece nela não pôde ser conferido.
    public const string Partial = "partial";
    public const string NotChecked = "not_checked";
}

public static class ParityScenarioNoteCodes
{
    public const string LegacyUnknown = "LEGACY_CAPABILITY_UNKNOWN";
    public const string PairNotProposed = "PAIR_NOT_PROPOSED";
    public const string PairNotSustaining = "PAIR_NOT_SUSTAINING";

    public static readonly IReadOnlyList<string> All = [LegacyUnknown, PairNotProposed, PairNotSustaining];
}

/// <summary>Um aviso sobre o par de capacidades de um cenário. Não recusa o arquivo: o cenário roda, mas o resultado pode não contar em estado nenhum.</summary>
public sealed record ParityScenarioNote(string Scenario, string Code, string Message);

/// <summary>
/// O que a leitura da paridade diz dos pares de capacidades que os cenários citam. É a mesma conferência para o agente e para a pessoa: função
/// pura, sem disco e sem relógio.
/// </summary>
public sealed record ParityScenarioNotes(string Capabilities, IReadOnlyList<ParityScenarioNote> Notes)
{
    public static readonly ParityScenarioNotes NotChecked = new(ParityCapabilityChecks.NotChecked, []);

    public static ParityScenarioNotes Of(IReadOnlyList<ParityScenario> scenarios, ParityStateReport report)
    {
        if (!report.Matching.Valid) return NotChecked;
        var items = report.Items.ToDictionary(item => item.Capability.Id, StringComparer.Ordinal);
        var cut = report.Cut.Items > 0;
        var notes = new List<ParityScenarioNote>();
        foreach (var scenario in scenarios)
        {
            if (!items.TryGetValue(scenario.Legacy, out var item))
            {
                if (!cut) notes.Add(new ParityScenarioNote(scenario.Id, ParityScenarioNoteCodes.LegacyUnknown, "A capacidade do legado não existe na leitura atual da paridade: o resultado não conta em estado nenhum."));
                continue;
            }
            var counterpart = item.Counterparts.FirstOrDefault(pair => pair.Modern.Id == scenario.Modern);
            if (counterpart is null)
                notes.Add(new ParityScenarioNote(scenario.Id, ParityScenarioNoteCodes.PairNotProposed, "O casamento não propõe este par e a pessoa não o confirmou: o resultado não conta em estado nenhum."));
            else if (counterpart.Role != ParityCounterpartRoles.Sustains)
                notes.Add(new ParityScenarioNote(scenario.Id, ParityScenarioNoteCodes.PairNotSustaining, "O par não sustenta presença no destino (está em aberto ou foi recusado): o resultado fica dito no par, mas não valida a capacidade."));
        }
        return new ParityScenarioNotes(cut ? ParityCapabilityChecks.Partial : ParityCapabilityChecks.Checked, notes);
    }
}

/// <summary>
/// Os cenários como a pessoa os lê antes de mandar executar: o arquivo conferido, o que a paridade diz de cada par citado e como cada capacidade
/// se chama. Só leitura.
/// </summary>
/// <param name="Proposal">Nulo quando não há arquivo.</param>
/// <param name="Capabilities">As capacidades citadas que a leitura da paridade conhece, pelo id; a que não está aqui aparece só pelo id.</param>
public sealed record ParityScenarioReview(ParityScenarioProposal? Proposal, ParityScenarioNotes Notes, IReadOnlyDictionary<string, ParityCapabilityRef> Capabilities)
{
    public static ParityScenarioReview Of(ParityScenarioProposal? proposal, ParityStateReport? report)
    {
        if (proposal?.Set is not { } set || !proposal.Valid || report is null) return new ParityScenarioReview(proposal, ParityScenarioNotes.NotChecked, new Dictionary<string, ParityCapabilityRef>());
        var known = new Dictionary<string, ParityCapabilityRef>(StringComparer.Ordinal);
        foreach (var item in report.Items)
        {
            known.TryAdd(item.Capability.Id, item.Capability);
            foreach (var counterpart in item.Counterparts) known.TryAdd(counterpart.Modern.Id, counterpart.Modern);
        }
        foreach (var capability in report.ModernOnly) known.TryAdd(capability.Id, capability);
        var cited = set.Scenarios.SelectMany(scenario => new[] { scenario.Legacy, scenario.Modern }).ToHashSet(StringComparer.Ordinal);
        return new ParityScenarioReview(proposal, ParityScenarioNotes.Of(set.Scenarios, report), known.Where(entry => cited.Contains(entry.Key)).ToDictionary(StringComparer.Ordinal));
    }
}
