using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Core.Text;

namespace Mariliz.Application.Analysis.Parity;

/// <summary>A observação que vale para um par: o vínculo mais novo, com o desfecho lido das duas execuções gravadas. Só lê.</summary>
public sealed class ParityObservationReader(IParityObservationStore store, IAssessmentArtifacts artifacts)
{
    public ParityObservationView? Latest(ModernizationPair pair)
    {
        // Um vínculo que aponta para outro projeto não é deste par: fica de fora, como um arquivo ilegível.
        var link = store.List(pair.Id).LastOrDefault(item => item.Legacy.ProjectId == pair.LegacyProjectId && item.Modern.ProjectId == pair.ModernProjectId);
        return link is null ? null : ParityObservationReading.Derive(link, Execution(link.Legacy), Execution(link.Modern));
    }

    /// <summary>Os fatos que os estados de paridade leem; nulo quando nenhum cenário foi observado nos dois lados.</summary>
    public IReadOnlyList<ParityObservedFact>? Facts(ModernizationPair pair) => Latest(pair)?.Facts is { Count: > 0 } facts ? facts : null;

    private ExecutionRecord? Execution(ParityObservedSide side) => artifacts.FindExecution(side.ProjectId, side.AssessmentId);
}

/// <summary>
/// O comportamento observado de um par. O agente escreve os cenários de caixa-preta no projeto moderno e o Spock os confere. Mandar executar é
/// só da pessoa: os mesmos cenários rodam na avaliação do sistema de cada lado, que é quem executa, guarda a evidência e julga. Aqui se grava
/// só o vínculo entre o par e as duas avaliações; o desfecho é sempre lido do resultado gravado, nunca do que o agente escreveu.
/// </summary>
public sealed class ParityObservationService(
    ModernizationPairService pairs, ParityScenarioReader scenarios, AssessmentExecutionService executions, IParityObservationStore store, ParityObservationReader reader,
    IClock clock)
{
    public const string ScenariosMissing = "PARITY_SCENARIOS_MISSING";
    public const string ScenariosInvalid = "PARITY_SCENARIOS_INVALID";
    public const string ScenariosChanged = "PARITY_SCENARIOS_CHANGED";

    private readonly object _gate = new();

    /// <summary>Os cenários gravados e a observação que vale. Só lê.</summary>
    public ParityObservationState Read(string pairId)
    {
        var pair = pairs.Require(pairId);
        return new ParityObservationState(scenarios.Read(pair), reader.Latest(pair));
    }

    /// <param name="scenariosHash">O hash dos cenários que a pessoa viu: se o arquivo mudou depois, nada roda.</param>
    /// <param name="confirmedScenarios">Os cenários com escrita declarada que a pessoa confirmou, como na avaliação do sistema.</param>
    public ParityObservationState Observe(string pairId, string scenariosHash, string legacyAssessmentId, string modernAssessmentId, IReadOnlyList<string> confirmedScenarios)
    {
        var pair = pairs.Require(pairId);
        var proposal = scenarios.Read(pair)
            ?? throw new EngineException(ScenariosMissing, "Este par não tem cenários de comportamento gravados no projeto moderno.");
        if (!proposal.Valid)
            throw new EngineException(ScenariosInvalid, $"Os cenários gravados não passam na conferência: {proposal.Problems.Count} problema(s). Corrija o arquivo antes de executar.");
        if (!string.Equals(proposal.Hash, scenariosHash, StringComparison.Ordinal))
            throw new EngineException(ScenariosChanged, "Os cenários mudaram depois que você os viu. Revise e mande executar de novo.");

        lock (_gate)
        {
            // Os dois planos são gravados antes de qualquer execução: se um lado recusa o plano, nenhum roda.
            var legacy = Plan(pair.LegacyProjectId, legacyAssessmentId, proposal.LegacyPlan!);
            var modern = Plan(pair.ModernProjectId, modernAssessmentId, proposal.ModernPlan!);
            // Se o segundo lado não começa, o primeiro segue rodando na avaliação dele; sem o vínculo, nada dela conta como observação.
            var legacyRun = executions.Start(pair.LegacyProjectId, legacyAssessmentId, legacy.Hash, confirmedScenarios);
            var modernRun = executions.Start(pair.ModernProjectId, modernAssessmentId, modern.Hash, confirmedScenarios);
            var existing = store.List(pair.Id);
            store.Add(new ParityObservation(
                ParityObservation.Version, Ids.New(ParityObservation.IdPrefix), pair.Id, existing.Count == 0 ? 1 : existing.Max(item => item.Sequence) + 1, proposal.Hash!,
                [.. proposal.Set!.Scenarios.Select(scenario => new ParityObservedScenario(scenario.Id, scenario.Title, scenario.Legacy, scenario.Modern))],
                new ParityObservedSide(pair.LegacyProjectId, legacyAssessmentId, legacy.Hash, legacyRun.RunId),
                new ParityObservedSide(pair.ModernProjectId, modernAssessmentId, modern.Hash, modernRun.RunId),
                ApprovalOrigins.Person, clock.UtcNow));
        }
        return new ParityObservationState(proposal, reader.Latest(pair));
    }

    private StoredPlan Plan(string projectId, string assessmentId, AssessmentPlan plan)
    {
        var submitted = executions.SetPlan(projectId, assessmentId, IntegrationJson.Node(plan));
        if (submitted.Stored is { } stored) return stored;
        var first = submitted.Problems.FirstOrDefault();
        throw new EngineException(ScenariosInvalid, $"A avaliação do sistema recusou os cenários: {first?.Message ?? "plano não aceito"} ({first?.Where ?? "plano"}).");
    }
}
