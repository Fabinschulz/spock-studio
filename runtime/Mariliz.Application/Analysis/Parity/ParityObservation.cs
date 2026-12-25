namespace Mariliz.Application.Analysis.Parity;

/// <summary>O que a execução de um cenário deu num lado. Verde é <see cref="Passed"/>, vermelho é <see cref="Failed"/>, e todo o resto é "Sem dado".</summary>
public static class ParitySideStates
{
    public const string Passed = "passed";
    public const string Failed = "failed";
    public const string Blocked = "blocked";
    public const string Inconclusive = "inconclusive";
    public const string NotRun = "not_run";
    public const string Running = "running";
    // Não há resultado deste cenário para o plano que a pessoa mandou observar.
    public const string Missing = "missing";

    internal static readonly string[] Executed = [Passed, Failed, Blocked, Inconclusive, NotRun];

    public static bool Observed(string state) => state is Passed or Failed;
}

/// <summary>Por que um lado ficou <see cref="ParitySideStates.Missing"/>.</summary>
public static class ParitySideCodes
{
    public const string ExecutionMissing = "execution_missing";
    // A avaliação tem resultado, mas de outra execução: de antes da observação, ou de uma que rodou depois.
    public const string OtherExecution = "other_execution";
    public const string ScenarioMissing = "scenario_missing";
}

public static class ParityOutcomes
{
    // Verde no legado e no moderno.
    public const string Agree = "agree";
    // Verde num lado e vermelho no outro.
    public const string Diverge = "diverge";
    public const string NoData = "no_data";
}

/// <summary>Por que um cenário ficou sem dado. Vermelho nos dois lados não diz que os lados se comportam igual nem diferente: diz que o cenário não descreve o legado.</summary>
public static class ParityNoDataReasons
{
    public const string BothFailed = "both_failed";
    public const string LegacyNotObserved = "legacy_not_observed";
    public const string ModernNotObserved = "modern_not_observed";
    public const string NeitherObserved = "neither_observed";
}

public static class ParityObservationStates
{
    public const string Running = "running";
    public const string Finished = "finished";
}

public sealed record ParityObservedScenario(string Id, string Title, string LegacyCapabilityId, string ModernCapabilityId);

/// <param name="PlanHash">O hash do plano que a pessoa mandou executar neste lado.</param>
/// <param name="RunId">A execução que a observação iniciou: só o resultado dela conta, nunca o de outra execução da mesma avaliação.</param>
/// <param name="DataPlanHash">O plano de dados de teste que a pessoa aprovou para este lado; nulo quando a avaliação não tinha plano de dados.</param>
public sealed record ParityObservedSide(string ProjectId, string AssessmentId, string PlanHash, string RunId, string? DataPlanHash = null);

/// <summary>
/// O vínculo de uma observação: quais cenários a pessoa mandou executar e em qual avaliação do sistema de cada lado. Não guarda resultado: o
/// resultado é lido da execução de cada avaliação, que é quem executa e julga. Não se altera nem se apaga: observar de novo grava outro, e vale o
/// mais novo.
/// </summary>
/// <param name="Sequence">A ordem de gravação dentro do par, a partir de 1.</param>
/// <param name="Author">Quem mandou executar. Só a pessoa manda: o valor é sempre o papel dela.</param>
public sealed record ParityObservation(string Contract, string Id, string PairId, int Sequence, string ScenariosHash, IReadOnlyList<ParityObservedScenario> Scenarios,
    ParityObservedSide Legacy, ParityObservedSide Modern, string Author, DateTimeOffset RequestedAt)
{
    public const string Version = "parity.observation.v1";
    public const string IdPrefix = "pob-";
}

/// <param name="Code">Só quando o estado é <see cref="ParitySideStates.Missing"/>.</param>
public sealed record ParityScenarioSide(string State, string? Code);

/// <param name="Reason">Só quando o desfecho é <see cref="ParityOutcomes.NoData"/>.</param>
public sealed record ParityScenarioOutcome(string Id, string Title, string LegacyCapabilityId, string ModernCapabilityId, ParityScenarioSide Legacy, ParityScenarioSide Modern,
    string Outcome, string? Reason);

/// <summary>O fato que os estados de paridade leem, por par de capacidades.</summary>
/// <param name="Passed">Quantos cenários ficaram verdes nos dois lados.</param>
/// <param name="Failed">Quantos cenários ficaram verdes num lado e vermelhos no outro.</param>
public sealed record ParityObservedFact(string Legacy, string Modern, int Passed, int Failed);

public sealed record ParityObservationTotals(int Agree, int Diverge, int NoData);

/// <summary>
/// A observação que vale para o par, com o desfecho de cada cenário lido das duas execuções. Nenhum campo é nota nem percentual, e
/// <see cref="BlindSpots"/> nunca vem vazia: um cenário verde nos dois lados diz só o que ele exercita.
/// </summary>
/// <param name="State">"running" enquanto a execução de algum lado ainda roda.</param>
public sealed record ParityObservationView(string Id, int Sequence, string ScenariosHash, ParityObservedSide Legacy, ParityObservedSide Modern, string Author,
    DateTimeOffset RequestedAt, string State, IReadOnlyList<ParityScenarioOutcome> Scenarios, IReadOnlyList<ParityObservedFact> Facts, ParityObservationTotals Totals,
    IReadOnlyList<ParityBlindSpot> BlindSpots);

/// <param name="Scenarios">Os cenários gravados no projeto moderno; nulo quando não há arquivo.</param>
/// <param name="Observation">A observação que vale; nula quando a pessoa ainda não mandou executar.</param>
public sealed record ParityObservationState(ParityScenarioProposal? Scenarios, ParityObservationView? Observation)
{
    /// <summary>Falso quando os cenários do arquivo mudaram depois da observação: o que foi observado é o que o vínculo guarda.</summary>
    public bool? Current => Observation is null || Scenarios?.Hash is null ? null : Scenarios.Hash == Observation.ScenariosHash;
}
