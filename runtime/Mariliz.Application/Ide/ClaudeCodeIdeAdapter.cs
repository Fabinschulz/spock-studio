using Mariliz.Application.Mcp;

namespace Mariliz.Application.Ide;

/// <summary>Matriz Claude Code (docs + projeção Spock). Sem promoção a Supported só por arquivo gerado.</summary>
public sealed class ClaudeCodeIdeAdapter : IIdeAdapter
{
    public string Id => IdeIds.ClaudeCode;
    public string Name => "Claude Code";

    public IReadOnlyList<IdeCapabilityDeclaration> Capabilities { get; } =
    [
        D(IdeCapabilities.Discovery, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.SpockProjection),
        D(IdeCapabilities.Configuration, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.SpockProjection,
            "CLAUDE.md, .mcp.json, hooks e skills via Harness."),
        D(IdeCapabilities.Session, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.Docs),
        D(IdeCapabilities.InitialContext, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.SpockProjection),
        D(IdeCapabilities.PromptInjection, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.Docs,
            "UserPromptSubmit projetado pelo Harness."),
        D(IdeCapabilities.Mcp, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.SpockProjection),
        D(IdeCapabilities.HookSessionStart, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.SpockProjection),
        D(IdeCapabilities.HookPrompt, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.SpockProjection),
        D(IdeCapabilities.HookStop, IdeCapabilitySupport.PartiallySupported, IdeCapabilityEvidence.SpockProjection,
            "O Spock projeta Stop com decision/reason. Ainda sem prova RealSession.",
            IdeHonestySurfaces.EndOfTurn, "Fim do turno"),
        D(IdeCapabilities.Tools, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.SpockProjection),
        D(IdeCapabilities.Events, IdeCapabilitySupport.PartiallySupported, IdeCapabilityEvidence.SpockProjection),
        D(IdeCapabilities.AgentExecution, IdeCapabilitySupport.PartiallySupported, IdeCapabilityEvidence.Docs,
            "SDK existe; Spock não o usa como API de controle."),
        D(IdeCapabilities.Streaming, IdeCapabilitySupport.NotVerified, IdeCapabilityEvidence.Docs),
        D(IdeCapabilities.History, IdeCapabilitySupport.NotVerified, IdeCapabilityEvidence.Docs),
        D(IdeCapabilities.Approvals, IdeCapabilitySupport.NotVerified, IdeCapabilityEvidence.Docs),
        D(IdeCapabilities.Cancel, IdeCapabilitySupport.NotVerified, IdeCapabilityEvidence.Docs),
        D(IdeCapabilities.Recovery, IdeCapabilitySupport.NotVerified, IdeCapabilityEvidence.Docs),
        D(IdeCapabilities.Result, IdeCapabilitySupport.NotVerified, IdeCapabilityEvidence.Docs),
        D(IdeCapabilities.Observability, IdeCapabilitySupport.PartiallySupported, IdeCapabilityEvidence.SpockProjection)
    ];

    private static IdeCapabilityDeclaration D(
        string capability, string support, string evidence, string? note = null, string? surface = null, string? title = null) =>
        new(capability, support, evidence, note, surface, title);
}
