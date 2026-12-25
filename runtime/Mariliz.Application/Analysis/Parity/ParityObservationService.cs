using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Assessment.Data;
using Mariliz.Core.Text;

namespace Mariliz.Application.Analysis.Parity;

/// <summary>A observação que vale para um par: o vínculo mais novo, com o desfecho lido das duas execuções gravadas. Só lê.</summary>
/// <param name="activeRun">A execução em curso de uma avaliação, pelo id dela; só o motor que executa sabe. Sem isso, o lado que ainda não gravou nada aparece como sem execução.</param>
public sealed class ParityObservationReader(IParityObservationStore store, IAssessmentArtifacts artifacts, Func<string, string?>? activeRun = null)
{
    public ParityObservationView? Latest(ModernizationPair pair)
    {
        // Um vínculo que aponta para outro projeto não é deste par: fica de fora, como um arquivo ilegível.
        var link = store.List(pair.Id).LastOrDefault(item => item.Legacy.ProjectId == pair.LegacyProjectId && item.Modern.ProjectId == pair.ModernProjectId);
        return link is null ? null : ParityObservationReading.Derive(link, Execution(link.Legacy), Execution(link.Modern), Active(link.Legacy), Active(link.Modern));
    }

    private bool Active(ParityObservedSide side) => activeRun?.Invoke(side.AssessmentId) == side.RunId;

    /// <summary>Os fatos que os estados de paridade leem; nulo quando nenhum cenário foi observado nos dois lados.</summary>
    public IReadOnlyList<ParityObservedFact>? Facts(ModernizationPair pair) => Latest(pair)?.Facts is { Count: > 0 } facts ? facts : null;

    private ExecutionRecord? Execution(ParityObservedSide side) => artifacts.FindExecution(side.ProjectId, side.AssessmentId);
}

/// <summary>A aprovação dos dados de teste de cada lado, dada pela pessoa; nula no lado cuja avaliação não tem plano de dados.</summary>
public sealed record ParityDataApprovals(DataApproval? Legacy, DataApproval? Modern)
{
    public static readonly ParityDataApprovals None = new(null, null);
}

/// <summary>
/// O comportamento observado de um par. O agente escreve os cenários de caixa-preta no projeto moderno e o Spock os confere. Mandar executar é
/// só da pessoa: os cenários rodam na avaliação do sistema de cada lado, que é quem executa, guarda a evidência e julga. Aqui se grava só o
/// vínculo entre o par e as duas avaliações; o desfecho é sempre lido do resultado gravado, nunca do que o agente escreveu.
/// </summary>
public sealed class ParityObservationService(
    ModernizationPairService pairs, ParityScenarioReader scenarios, AssessmentExecutionService executions, IParityObservationStore store, ParityObservationReader reader,
    IClock clock, ModernizationParityService parity)
{
    public const string ScenariosMissing = "PARITY_SCENARIOS_MISSING";
    public const string ScenariosInvalid = "PARITY_SCENARIOS_INVALID";
    public const string ScenariosChanged = "PARITY_SCENARIOS_CHANGED";
    public const string SecondSideNotStarted = "PARITY_OBSERVATION_SECOND_SIDE_NOT_STARTED";

    private readonly object _gate = new();

    /// <summary>Os cenários gravados e a observação que vale. Só lê.</summary>
    public ParityObservationState Read(string pairId)
    {
        var pair = pairs.Require(pairId);
        return new ParityObservationState(scenarios.Read(pair), reader.Latest(pair));
    }

    /// <summary>Os cenários como a pessoa os lê antes de aprovar: os passos de cada lado e o que a paridade diz de cada par citado. Só lê.</summary>
    public async Task<ParityScenarioReview> ReviewAsync(string pairId, CancellationToken ct)
    {
        var pair = pairs.Require(pairId);
        var proposal = scenarios.Read(pair);
        // Um arquivo que não passa não tem par de capacidades para conferir: a leitura da paridade nem é pedida.
        if (proposal is not { Valid: true }) return ParityScenarioReview.Of(proposal, null);
        return ParityScenarioReview.Of(proposal, (await parity.ReadAsync(pair.Id, ct, ParityMatchWire.MaxLimit)).Parity);
    }

    /// <param name="scenariosHash">O hash dos cenários que a pessoa viu: se o arquivo mudou depois, nada roda.</param>
    /// <param name="confirmedScenarios">Os cenários com escrita declarada que a pessoa confirmou, como na avaliação do sistema.</param>
    /// <param name="data">A aprovação do plano de dados de teste de cada lado, como a avaliação do sistema a pede.</param>
    public ParityObservationState Observe(string pairId, string scenariosHash, string legacyAssessmentId, string modernAssessmentId, IReadOnlyList<string> confirmedScenarios,
        ParityDataApprovals? data = null)
    {
        var pair = pairs.Require(pairId);
        var approvals = data ?? ParityDataApprovals.None;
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
            // E os dois lados são conferidos antes de qualquer um começar: o que um deles recusaria na hora volta agora, com o lado dito.
            Side("legado", () => executions.RequireStartable(pair.LegacyProjectId, legacyAssessmentId, legacy.Hash, approvals.Legacy));
            Side("moderno", () => executions.RequireStartable(pair.ModernProjectId, modernAssessmentId, modern.Hash, approvals.Modern));
            var legacyRun = executions.Start(pair.LegacyProjectId, legacyAssessmentId, legacy.Hash, confirmedScenarios, approvals.Legacy);
            RunHandle modernRun;
            try
            {
                modernRun = executions.Start(pair.ModernProjectId, modernAssessmentId, modern.Hash, confirmedScenarios, approvals.Modern);
            }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            {
                // Entre a conferência e o início a vaga do moderno foi ocupada, ou o diário dele não gravou: o legado sozinho não é observação, e
                // não fica rodando sem vínculo. O texto de uma falha que não é do motor pode trazer caminho de disco: não vai para a pessoa.
                executions.StopRun(pair.LegacyProjectId, legacyAssessmentId);
                var why = failure is EngineException refused ? refused.Message : "O registro da execução não pôde ser gravado.";
                throw new EngineException(SecondSideNotStarted, $"A execução no moderno não começou: {why} A do legado foi interrompida e nada foi observado. Mande executar de novo.");
            }
            var existing = store.List(pair.Id);
            store.Add(new ParityObservation(
                ParityObservation.Version, Ids.New(ParityObservation.IdPrefix), pair.Id, existing.Count == 0 ? 1 : existing.Max(item => item.Sequence) + 1, proposal.Hash!,
                [.. proposal.Set!.Scenarios.Select(scenario => new ParityObservedScenario(scenario.Id, scenario.Title, scenario.Legacy, scenario.Modern))],
                new ParityObservedSide(pair.LegacyProjectId, legacyAssessmentId, legacy.Hash, legacyRun.RunId, executions.DataPlanHash(pair.LegacyProjectId, legacyAssessmentId)),
                new ParityObservedSide(pair.ModernProjectId, modernAssessmentId, modern.Hash, modernRun.RunId, executions.DataPlanHash(pair.ModernProjectId, modernAssessmentId)),
                ApprovalOrigins.Person, clock.UtcNow));
        }
        return new ParityObservationState(proposal, reader.Latest(pair));
    }

    private static void Side(string side, Action check)
    {
        try
        {
            check();
        }
        catch (EngineException refused)
        {
            // O código é o da recusa original: quem lê sabe o que corrigir, e em qual lado.
            throw new EngineException(refused.Code, $"A avaliação do {side} não pode executar agora: {refused.Message} Nada foi executado em nenhum dos lados.");
        }
    }

    private StoredPlan Plan(string projectId, string assessmentId, AssessmentPlan plan)
    {
        var submitted = executions.SetPlan(projectId, assessmentId, IntegrationJson.Node(plan));
        if (submitted.Stored is { } stored) return stored;
        var first = submitted.Problems.FirstOrDefault();
        throw new EngineException(ScenariosInvalid, $"A avaliação do sistema recusou os cenários: {first?.Message ?? "plano não aceito"} ({first?.Where ?? "plano"}).");
    }
}
