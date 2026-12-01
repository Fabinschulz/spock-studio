using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Application.Harness;
using Mariliz.Application.Ports;
using Mariliz.Core.Discovery;
using Mariliz.Core.Plan;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Validation;

public sealed record ValidationContext(
    IProjectFiles Files,
    string RootPath,
    DiscoveryReport Discovery,
    ManagedLockFile? Lock,
    DeclaredConfig? Declared,
    string? DeclaredError,
    IProcessRunner Runner,
    Func<CancellationToken, Task<ConfigurationPlan>> Replan,
    IReadOnlyList<EvalSummary> PreviousEvals,
    IModelSettings? Models = null,
    IContextProbe? Context = null,
    string ProjectId = "")
{
    // Os mesclados e "kept" ficam no lock para a decisão não se perder, mas não são avaliados: as regras de conformidade valem para o que geramos.
    public HarnessNaming Naming { get; } = Files.Naming();

    public IEnumerable<ManagedLockFile.ManagedFileEntry> OwnedFiles() => Lock?.ManagedFiles.Where(f => f.Mode != "kept") ?? [];

    // C3: regras, agentes e o hook de política só existem para o Claude Code; num projeto só de Codex, cobrá-los reprovaria à toa.
    public bool ConfiguresClaudeCode =>
        (Declared?.Environments is { Count: > 0 } environments ? environments : [Lock?.AiEnvironment ?? ""]).Contains(global::Mariliz.Application.Discovery.AiEnvironments.ClaudeCode);
}
