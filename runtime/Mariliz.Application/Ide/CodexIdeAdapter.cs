using Mariliz.Application.Mcp;

namespace Mariliz.Application.Ide;

/// <summary>Matriz Codex (docs). Stop projetado no Harness com decision/reason (mesmo comando do Claude).</summary>
public sealed class CodexIdeAdapter : IIdeAdapter
{
    public string Id => IdeIds.Codex;
    public string Name => "Codex";

    public IReadOnlyList<IdeCapabilityDeclaration> Capabilities { get; } =
    [
        D(IdeCapabilities.Discovery, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.SpockProjection),
        D(IdeCapabilities.Configuration, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.SpockProjection,
            "AGENTS.md, .codex/config.toml, hooks SessionStart/UserPromptSubmit/Stop."),
        D(IdeCapabilities.Session, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.Docs),
        D(IdeCapabilities.InitialContext, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.SpockProjection),
        D(IdeCapabilities.PromptInjection, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.Docs),
        D(IdeCapabilities.Mcp, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.SpockProjection),
        D(IdeCapabilities.HookSessionStart, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.SpockProjection),
        D(IdeCapabilities.HookPrompt, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.SpockProjection),
        D(IdeCapabilities.HookStop, IdeCapabilitySupport.PartiallySupported, IdeCapabilityEvidence.SpockProjection,
            "O Spock projeta Stop com decision/reason (mesmo formato Claude). Ainda sem prova RealSession.",
            IdeHonestySurfaces.EndOfTurn, "Fim do turno"),
        D(IdeCapabilities.Tools, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.SpockProjection),
        D(IdeCapabilities.Events, IdeCapabilitySupport.PartiallySupported, IdeCapabilityEvidence.SpockProjection),
        D(IdeCapabilities.AgentExecution, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.Docs,
            "App Server/SDK documentados; Spock ainda não integra o controle."),
        D(IdeCapabilities.Streaming, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.Docs),
        D(IdeCapabilities.History, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.Docs),
        D(IdeCapabilities.Approvals, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.Docs),
        D(IdeCapabilities.Cancel, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.Docs),
        D(IdeCapabilities.Recovery, IdeCapabilitySupport.NotVerified, IdeCapabilityEvidence.Docs),
        D(IdeCapabilities.Result, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.Docs),
        D(IdeCapabilities.Observability, IdeCapabilitySupport.PartiallySupported, IdeCapabilityEvidence.SpockProjection)
    ];

    private static IdeCapabilityDeclaration D(
        string capability, string support, string evidence, string? note = null, string? surface = null, string? title = null) =>
        new(capability, support, evidence, note, surface, title);
}
