using Mariliz.Application.Integrations;

namespace Mariliz.Application.Preflight;

// O que a pessoa vai fazer com a execução decide o que vale conferir: quem só vai ler tarefas não precisa de permissão para abrir PR.
public static class PreflightPurposes
{
    public const string ReadTasks = "read_tasks";
    public const string Implement = "implement";
    public const string DeliverPr = "deliver_pr";
    public const string Qa = "qa";

    public static readonly IReadOnlyList<string> All = [ReadTasks, Implement, DeliverPr, Qa];
}

/// <param name="Code">Um de <see cref="PreflightReasons"/>.</param>
/// <param name="Message">Em linguagem clara; nunca texto vindo do provedor.</param>
public sealed record PreflightReason(string Code, string Message);

/// <param name="Id">Um de <see cref="PreflightCapabilities"/>.</param>
/// <param name="Status">Um de <see cref="PreflightStatus"/>.</param>
/// <param name="Required">Falta dela impede o propósito pedido; as outras só avisam.</param>
/// <param name="Fix">O que a pessoa faz para resolver; nulo quando está tudo certo.</param>
/// <param name="Target">Onde resolver na interface: <c>connections</c>, <c>agents</c>, <c>models</c> ou <c>harness</c>.</param>
/// <param name="Note">Um limite do que foi conferido, dito mesmo quando o resultado é bom.</param>
public sealed record PreflightCapability(
    string Id, string Group, string Label, string Status, bool Required, PreflightReason? Reason, string? Fix, string? Target, string? Note);

public sealed record PreflightSummary(int Ok, int Missing, int NotVerified, int NotApplicable);

/// <param name="Partial">O orçamento de tempo acabou antes de tudo ser conferido; o que sobrou voltou como não verificado.</param>
/// <param name="CanProceed">Nenhuma capacidade obrigatória está faltando. Não verificado não impede.</param>
/// <param name="Blocking">As capacidades obrigatórias que faltam.</param>
public sealed record PreflightReport(
    string ProjectId,
    IReadOnlyList<string> Purposes,
    DateTimeOffset CheckedAt,
    bool Partial,
    bool CanProceed,
    PreflightSummary Summary,
    IReadOnlyList<string> Blocking,
    IReadOnlyList<PreflightCapability> Capabilities,
    IReadOnlyList<string> Limitations);

/// <param name="PerCall">O teto de cada conferência (uma chamada ao provedor, ao disco ou a um programa).</param>
/// <param name="Total">O teto da pré-checagem inteira; passado dele, volta o que já foi conferido.</param>
public sealed record PreflightBudget(TimeSpan PerCall, TimeSpan Total)
{
    public static PreflightBudget Default { get; } = new(TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(25));
}
