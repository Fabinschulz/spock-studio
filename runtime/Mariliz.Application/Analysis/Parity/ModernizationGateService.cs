using System.Globalization;
using Mariliz.Application.Execution;
using Mariliz.Application.Quality.Checks;

namespace Mariliz.Application.Analysis.Parity;

/// <param name="Modernization">O plano depois da conclusão, com o passo marcado.</param>
public sealed record ModernizationCompleted(ProjectModernization Modernization, ModernizationGateReport Gates);

/// <summary>
/// Os portões de cada passo do plano de modernização e a conclusão do passo. Ler não grava nada e não executa nada: o estado de paridade vem da
/// leitura do par, o comportamento observado da observação guardada e as verificações do que já foi executado no projeto moderno. Concluir é só
/// da pessoa e só passa com os quatro portões aprovados na hora do pedido: o que quem pede diz sobre os portões não é lido.
/// </summary>
/// <param name="checks">As verificações que valem para o código de agora de um projeto.</param>
public sealed class ModernizationGateService(
    ModernizationService modernization, ModernizationPairService pairs, ModernizationParityService parity, ParityObservationReader observed,
    Func<string, CancellationToken, Task<CheckEvidenceReading>> checks)
{
    public const string GatesNotPassed = "MODERNIZATION_GATES_NOT_PASSED";
    public const string StepUnlinked = "MODERNIZATION_STEP_UNLINKED";

    // Conferir os portões e gravar a conclusão é uma operação só: duas ao mesmo tempo gravariam duas decisões do mesmo passo.
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<ModernizationGateReport> ReadAsync(string projectId, CancellationToken ct) => await ReadAsync(modernization.Read(projectId), projectId, ct);

    public async Task<ModernizationCompleted> CompleteAsync(string projectId, string stepId, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var current = modernization.Read(projectId);
            if (current.Plan is not { Valid: true })
                throw new EngineException(ModernizationService.PlanInvalid, "O plano de modernização não existe ou não passa nas verificações do Spock.");
            var report = await ReadAsync(current, projectId, ct);
            var step = report.Steps.FirstOrDefault(item => item.StepId == stepId)
                ?? throw new EngineException(ModernizationService.StepNotFound, "O passo não existe no plano atual.");
            if (!step.Completable) throw new EngineException(Refusal(current, step), step.Blocked!);

            var facts = string.Join(" ", step.Gates.Select(gate => $"[{gate.Id}: {gate.Status}] {gate.Reason}"));
            var completed = modernization.Complete(projectId, stepId, report.PairId!, facts);
            return new ModernizationCompleted(completed, await ReadAsync(completed, projectId, ct));
        }
        finally
        {
            _gate.Release();
        }
    }

    private static string Refusal(ProjectModernization current, ModernizationStepGates step)
    {
        var state = current.Steps.First(item => item.StepId == step.StepId);
        return state.Completion is not null ? ModernizationService.StepCompleted
            : step.Link == ModernizationStepLinks.Unlinked ? StepUnlinked
            : state.Status != ModernizationStepStatuses.Approved ? ModernizationService.StepNotApproved
            : GatesNotPassed;
    }

    private async Task<ModernizationGateReport> ReadAsync(ProjectModernization current, string projectId, CancellationToken ct)
    {
        if (current.Plan is not { Valid: true } plan)
            return new ModernizationGateReport(projectId, null, [], ["O plano de modernização não existe ou não passa nas verificações do Spock: nenhum portão foi avaliado."]);
        var states = current.Steps.ToDictionary(state => state.StepId, StringComparer.Ordinal);
        // Plano sem passo ligado a funcionalidade não lê par nem paridade: é o plano de antes do vínculo, e ele segue como era.
        if (plan.Steps.All(step => step.Capability is null))
            return new ModernizationGateReport(projectId, plan.PairId, [.. plan.Steps.Select(step => Unlinked(step, states[step.Id]))], []);

        var source = await SourceAsync(projectId, plan.PairId!, ct);
        return new ModernizationGateReport(projectId, plan.PairId,
            [.. plan.Steps.Select(step => step.Capability is null ? Unlinked(step, states[step.Id]) : Linked(step, states[step.Id], source))],
            source.Limitations);
    }

    private sealed record Source(string Link, string? Reason, ParityStateReport? Parity, ParityObservationView? Observation, CheckEvidenceReading? Checks,
        IReadOnlyList<string> Limitations);

    private async Task<Source> SourceAsync(string projectId, string pairId, CancellationToken ct)
    {
        ModernizationPair pair;
        try
        {
            pair = pairs.Require(pairId);
        }
        catch (EngineException refused) when (refused.Code is ModernizationPairService.NotFound or ModernizationPairService.ProjectNotAuthorized)
        {
            return new Source(ModernizationStepLinks.PairMissing, refused.Message, null, null, null, [refused.Message]);
        }
        if (!pair.Has(projectId))
        {
            const string other = "O par de modernização citado no plano não inclui este projeto.";
            return new Source(ModernizationStepLinks.PairMissing, other, null, null, null, [other]);
        }

        // As verificações são as do projeto moderno, que é onde a migração acontece, seja o plano do legado ou do moderno.
        var executed = await checks(pair.ModernProjectId, ct);
        var report = (await parity.ReadAsync(pair.Id, ct, ParityMatchWire.MaxLimit)).Parity;
        var limitations = executed.Notes.ToList();
        if (!report.Matching.Valid)
        {
            var reason = Unavailable(report);
            return new Source(ModernizationStepLinks.ParityUnavailable, reason, null, null, executed, [reason, .. limitations]);
        }
        if (report.Cut.Items > 0)
            limitations.Add($"A leitura da paridade foi cortada: {report.Cut.Items} funcionalidade(s) do legado ficaram de fora, e um passo que entrega uma delas sai sem dado.");
        return new Source(ModernizationStepLinks.Linked, null, report, observed.Latest(pair), executed, limitations);
    }

    private static string Unavailable(ParityStateReport report) => report.Matching.State switch
    {
        ParityMatchStates.Absent => "A paridade deste par ainda não foi calculada. Calcule na área Paridade.",
        ParityMatchStates.Stale => "A paridade deste par está desatualizada: o índice de um dos lados mudou depois do cálculo. Calcule de novo na área Paridade.",
        ParityMatchStates.Unverified => "A paridade deste par não pôde ser conferida contra a revisão atual dos dois índices.",
        _ => "A paridade deste par não foi lida: o runtime de IA não respondeu."
    };

    private static ModernizationStepGates Unlinked(ModernizationStep step, ModernizationStepState state) =>
        new(step.Id, null, ModernizationStepLinks.Unlinked, null, null, [], false,
            state.Completion is not null ? Completed(state.Completion)
                : "Este passo não diz qual funcionalidade entrega: não tem portões a avaliar e não é concluído por aqui.");

    private static ModernizationStepGates Linked(ModernizationStep step, ModernizationStepState state, Source source)
    {
        var capabilityId = step.Capability!;
        if (source.Parity is not { } report)
            return Blocked(step, state, source.Link, source.Reason!, ModernizationGates.Without(source.Reason!, source.Checks));
        var item = report.Items.FirstOrDefault(candidate => candidate.Capability.Id == capabilityId);
        if (item is null)
        {
            var (link, reason) = report.Cut.Items > 0
                ? (ModernizationStepLinks.ParityUnavailable, "A leitura da paridade foi cortada antes desta funcionalidade: não dá para dizer em que estado ela está.")
                : (ModernizationStepLinks.CapabilityMissing, "A funcionalidade citada no passo não existe na revisão atual do índice do legado. Ela pode ter sido removida ou ter mudado de arquivo: corrija o plano.");
            return Blocked(step, state, link, reason, ModernizationGates.Without(reason, source.Checks));
        }

        var withoutData = source.Observation?.Scenarios.Count(scenario => scenario.LegacyCapabilityId == capabilityId && scenario.Outcome == ParityOutcomes.NoData) ?? 0;
        var gates = ModernizationGates.Of(item, withoutData, source.Checks!);
        var failing = gates.Count(gate => gate.Status != ModernizationGateStatuses.Passed);
        var blocked = state.Completion is not null ? Completed(state.Completion)
            : state.Status != ModernizationStepStatuses.Approved ? "O passo precisa estar aprovado para o texto atual antes de ser concluído."
            : failing > 0 ? $"{failing} de {gates.Count} portões não passam: {string.Join(" ", gates.Where(gate => gate.Status != ModernizationGateStatuses.Passed).Select(gate => gate.Reason))}"
            : null;
        var reference = item.Capability;
        return new ModernizationStepGates(step.Id, capabilityId, ModernizationStepLinks.Linked, null,
            new StepCapability(reference.Id, reference.Kind, reference.Method, reference.Path, reference.Route, item.State, item.Validation), gates, blocked is null, blocked);
    }

    private static ModernizationStepGates Blocked(ModernizationStep step, ModernizationStepState state, string link, string reason, IReadOnlyList<ModernizationGate> gates) =>
        new(step.Id, step.Capability, link, reason, null, gates, false, state.Completion is not null ? Completed(state.Completion) : reason);

    private static string Completed(ModernizationCompletion completion) =>
        $"O passo já foi concluído em {completion.CompletedAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC.";
}
