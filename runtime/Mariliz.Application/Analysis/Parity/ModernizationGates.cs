using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Checks;

namespace Mariliz.Application.Analysis.Parity;

/// <summary>Os portões do documento 5, seção 7, que um passo do plano precisa passar antes de ser concluído.</summary>
public static class ModernizationGateIds
{
    public const string Contract = "contract";
    public const string Behavior = "behavior";
    public const string Checks = "checks";
    public const string Review = "review";

    internal static readonly string[] All = [Contract, Behavior, Checks, Review];
    // Os três que saem da leitura da paridade: sem ela, ficam sem dado juntos.
    internal static readonly string[] FromParity = [Contract, Behavior, Review];
}

/// <summary>Só <see cref="Passed"/> deixa concluir. <see cref="NoData"/> nunca vale como aprovação.</summary>
public static class ModernizationGateStatuses
{
    public const string Passed = "passed";
    public const string Failed = "failed";
    public const string NoData = "no_data";

    internal static readonly string[] All = [Passed, Failed, NoData];
}

/// <param name="Reason">O porquê do estado, em uma frase que a pessoa lê na tela.</param>
public sealed record ModernizationGate(string Id, string Status, string Reason);

/// <summary>Em que pé está o vínculo do passo com a funcionalidade que ele entrega.</summary>
public static class ModernizationStepLinks
{
    public const string Linked = "linked";
    // O passo não diz qual funcionalidade entrega: é o caso de todo plano gravado antes do vínculo existir.
    public const string Unlinked = "unlinked";
    public const string PairMissing = "pair_missing";
    public const string ParityUnavailable = "parity_unavailable";
    // A funcionalidade citada não existe na revisão lida do índice do legado.
    public const string CapabilityMissing = "capability_missing";

    internal static readonly string[] All = [Linked, Unlinked, PairMissing, ParityUnavailable, CapabilityMissing];
}

/// <summary>A funcionalidade do legado que o passo entrega, como a leitura da paridade a devolve hoje.</summary>
/// <param name="Validation">Só nos estados que afirmam presença no destino; nulo nos outros.</param>
public sealed record StepCapability(string Id, string Kind, string? Method, string? Path, string? Route, string State, string? Validation);

/// <param name="CapabilityId">O id escrito no plano; nulo no passo sem vínculo.</param>
/// <param name="LinkReason">Por que o vínculo não vale; nulo quando vale.</param>
/// <param name="Gates">Os quatro portões do passo com vínculo; vazia no passo sem vínculo, que não tem portão a avaliar.</param>
/// <param name="Completable">Verdadeiro só com os quatro portões passando, o passo aprovado para o texto de hoje e ainda não concluído.</param>
/// <param name="Blocked">O que impede concluir agora; nulo quando <paramref name="Completable"/>.</param>
public sealed record ModernizationStepGates(string StepId, string? CapabilityId, string Link, string? LinkReason, StepCapability? Capability,
    IReadOnlyList<ModernizationGate> Gates, bool Completable, string? Blocked);

/// <param name="PairId">O par que o plano cita; nulo quando nenhum passo entrega funcionalidade.</param>
/// <param name="Limitations">O que esta leitura não pôde avaliar, em frases.</param>
public sealed record ModernizationGateReport(string ProjectId, string? PairId, IReadOnlyList<ModernizationStepGates> Steps, IReadOnlyList<string> Limitations);

/// <summary>
/// Os quatro portões de um passo, calculados só do que já existe: o estado de paridade da funcionalidade (contrato, comportamento observado e
/// declaração da pessoa) e as verificações do projeto que o Spock executou. Nada aqui executa nem guarda: cada chamada relê.
/// </summary>
public static class ModernizationGates
{
    public static IReadOnlyList<ModernizationGate> Of(ParityStateItem item, int scenariosWithoutData, CheckEvidenceReading checks) =>
        [Contract(item), Behavior(item, scenariosWithoutData), Checks(checks), Review(item)];

    /// <summary>Os três portões da paridade sem dado, pelo mesmo motivo, e o das verificações avaliado como sempre.</summary>
    public static IReadOnlyList<ModernizationGate> Without(string reason, CheckEvidenceReading? checks) =>
    [
        new(ModernizationGateIds.Contract, ModernizationGateStatuses.NoData, reason),
        new(ModernizationGateIds.Behavior, ModernizationGateStatuses.NoData, reason),
        checks is null ? new(ModernizationGateIds.Checks, ModernizationGateStatuses.NoData, reason) : Checks(checks),
        new(ModernizationGateIds.Review, ModernizationGateStatuses.NoData, reason)
    ];

    // O que a 5.7 e a 5.8 calculam: há quem sustente a funcionalidade no destino e nenhuma chamada do legado ficou sem cobertura.
    internal static ModernizationGate Contract(ParityStateItem item)
    {
        if (item.Missing.Calls.Count > 0)
            return Gate(ModernizationGateIds.Contract, ModernizationGateStatuses.Failed,
                $"{item.Missing.Calls.Count}{(item.Missing.Truncated ? " ou mais" : "")} chamada(s) do legado sem cobertura em nenhum correspondente que sustenta a funcionalidade.");
        if (item.State is ParityStates.Replaced or ParityStates.NotApplicable)
            return Gate(ModernizationGateIds.Contract, ModernizationGateStatuses.NoData,
                "A funcionalidade foi declarada substituída por outra solução ou não aplicável ao destino: não há contrato a comparar.");
        if (item.State == ParityStates.NeedsHumanValidation)
            return item.Reason == ParityStateReasons.EvidenceConflict
                ? Gate(ModernizationGateIds.Contract, ModernizationGateStatuses.Failed, "As evidências de contrato estão em conflito: parte coincide e parte contradiz.")
                : Gate(ModernizationGateIds.Contract, ModernizationGateStatuses.NoData,
                    "O contrato aponta um grupo ou só um candidato, não um correspondente: falta a pessoa escolher na área Paridade.");

        var sustaining = item.Counterparts.Where(counterpart => counterpart.Role == ParityCounterpartRoles.Sustains).ToList();
        if (sustaining.Count == 0 || item.State is not (ParityStates.Implemented or ParityStates.DifferentBehavior))
            return Gate(ModernizationGateIds.Contract, ModernizationGateStatuses.Failed,
                item.State == ParityStates.NotImplemented
                    ? "Nenhum correspondente sustenta a funcionalidade no moderno: o casamento não achou, ou a pessoa recusou todos."
                    : $"O estado da funcionalidade ({item.State}) não afirma que o contrato está coberto no moderno.");
        return Gate(ModernizationGateIds.Contract, ModernizationGateStatuses.Passed,
            sustaining.Any(counterpart => counterpart.Kind == ParityCorrespondenceKinds.Matched)
                ? $"{sustaining.Count} correspondente(s) sustentam a funcionalidade pelo contrato, sem chamada do legado descoberta."
                : $"{sustaining.Count} correspondente(s) sustentam a funcionalidade pela confirmação da pessoa: o casamento não comparou o contrato deles.");
    }

    // O que a 5.11 guarda: só o qualificador "validado" da 5.8 passa, e ele pede cenário verde no legado e no moderno, sem divergente.
    internal static ModernizationGate Behavior(ParityStateItem item, int scenariosWithoutData)
    {
        if (item.Observed.Failed > 0 || item.State == ParityStates.DifferentBehavior)
            return Gate(ModernizationGateIds.Behavior, ModernizationGateStatuses.Failed,
                $"{item.Observed.Failed} cenário(s) divergem: verde num lado e vermelho no outro.");
        if (item.Validation == ParityValidations.Validated)
        {
            var sustaining = item.Counterparts.Where(counterpart => counterpart.Role == ParityCounterpartRoles.Sustains).ToList();
            var observed = sustaining.Count(counterpart => counterpart.Observed is { Passed: > 0 });
            // A regra da 5.8 valida com um só dos correspondentes observado: o portão segue a regra e diz quantos ficaram sem cenário.
            var uncovered = observed < sustaining.Count ? $" {sustaining.Count - observed} dos {sustaining.Count} correspondentes que sustentam não têm cenário observado." : "";
            return Gate(ModernizationGateIds.Behavior, ModernizationGateStatuses.Passed,
                $"{item.Observed.Passed} cenário(s) verdes no legado e no moderno, nenhum divergente.{uncovered}");
        }
        var without = scenariosWithoutData > 0 ? $" {scenariosWithoutData} cenário(s) desta funcionalidade ficaram sem dado: não rodaram até o fim num dos lados, ou ficaram vermelhos nos dois." : "";
        return Gate(ModernizationGateIds.Behavior, ModernizationGateStatuses.NoData,
            $"Nenhum cenário verde no legado e no moderno num correspondente que sustenta a funcionalidade.{without}");
    }

    // O que as verificações já gravam: a execução mais recente de cada uma, só quando é do código que está na pasta do projeto moderno.
    // Como no DG-004, só conta a execução que chegou ao fim: a bloqueada, a cancelada e a que não rodou não aprovam nem reprovam.
    internal static ModernizationGate Checks(CheckEvidenceReading checks)
    {
        var failed = checks.Current.Where(gate => gate.State == GateStates.Failed).ToList();
        if (failed.Count > 0)
            return Gate(ModernizationGateIds.Checks, ModernizationGateStatuses.Failed,
                $"{failed.Count} verificação(ões) do projeto moderno falharam: {string.Join(", ", failed.Select(gate => gate.Command).Distinct(StringComparer.Ordinal).Take(3))}.");
        var passed = checks.Current.Where(gate => gate.State == GateStates.Passed).ToList();
        if (passed.Count > 0)
            return Gate(ModernizationGateIds.Checks, ModernizationGateStatuses.Passed,
                $"{passed.Count} verificação(ões) do projeto moderno passaram no código de agora: {string.Join(", ", passed.Select(gate => gate.Kind).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))}.");
        return Gate(ModernizationGateIds.Checks, ModernizationGateStatuses.NoData,
            checks.Current.Count > 0 ? "As verificações do projeto moderno não chegaram ao fim: foram bloqueadas, canceladas ou não rodaram."
            : checks.Notes.Count > 0 ? "As verificações executadas no projeto moderno são de outra versão do código: nenhuma vale para o que está na pasta agora."
            : "Nenhuma verificação do projeto moderno foi executada pelo Spock.");
    }

    // A declaração da pessoa da 5.8 é o que tira a funcionalidade de "necessita validação humana"; "comportamento diferente" só sai com o
    // moderno corrigido e observado de novo, ou com a pessoa declarando a funcionalidade substituída ou não aplicável.
    internal static ModernizationGate Review(ParityStateItem item)
    {
        var open = item.Counterparts.Count(counterpart => counterpart.Role == ParityCounterpartRoles.Open);
        return item.State switch
        {
            ParityStates.NeedsHumanValidation => Gate(ModernizationGateIds.Review, ModernizationGateStatuses.Failed,
                $"A funcionalidade está em \"necessita validação humana\": confirme ou recuse os {open} correspondente(s) em aberto na área Paridade."),
            ParityStates.DifferentBehavior => Gate(ModernizationGateIds.Review, ModernizationGateStatuses.Failed,
                "A funcionalidade está em \"comportamento diferente\": a diferença precisa ser resolvida no moderno e observada de novo, ou declarada pela pessoa na área Paridade."),
            _ => Gate(ModernizationGateIds.Review, ModernizationGateStatuses.Passed,
                Declared(item)
                    ? "O estado da funcionalidade foi decidido por declaração da pessoa e não pede outra revisão."
                    : $"O estado da funcionalidade não pede revisão humana.{(open > 0 ? $" {open} correspondente(s) seguem em aberto, sem mudar o estado." : "")}")
        };
    }

    private static bool Declared(ParityStateItem item) => item.Declaration is not null || item.Counterparts.Any(counterpart => counterpart.Declaration is not null);

    private static ModernizationGate Gate(string id, string status, string reason) => new(id, status, reason);
}
