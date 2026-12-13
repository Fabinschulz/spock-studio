namespace Mariliz.Application.Ide;

/// <summary>Estados honestos da matriz de adaptadores (ADR-0017 / Fase 4).</summary>
public static class IdeCapabilitySupport
{
    public const string Supported = "supported";
    public const string PartiallySupported = "partially_supported";
    public const string Unsupported = "unsupported";
    public const string NotVerified = "not_verified";
}

/// <summary>Prova exigida para marcar <see cref="IdeCapabilitySupport.Supported"/>.</summary>
public static class IdeCapabilityEvidence
{
    public const string Docs = "docs";
    public const string SpockProjection = "spock_projection";
    public const string RealSession = "real_session";
}

/// <summary>Superfícies de honestidade na UI (janela × terminal × meio × fim de turno).</summary>
public static class IdeHonestySurfaces
{
    public const string Window = "window";
    public const string Terminal = "terminal";
    public const string MidSession = "mid_session";
    public const string EndOfTurn = "end_of_turn";
}

/// <summary>Capacidades mínimas do Intelligence Gateway (spock-intelligence-gateway.md §2).</summary>
public static class IdeCapabilities
{
    public const string Discovery = "discovery";
    public const string Configuration = "configuration";
    public const string Session = "session";
    public const string InitialContext = "initial_context";
    public const string PromptInjection = "prompt_injection";
    public const string Mcp = "mcp";
    public const string HookSessionStart = "hook_session_start";
    public const string HookPrompt = "hook_prompt";
    public const string HookStop = "hook_stop";
    public const string Tools = "tools";
    public const string Events = "events";
    public const string AgentExecution = "agent_execution";
    public const string Streaming = "streaming";
    public const string History = "history";
    public const string Approvals = "approvals";
    public const string Cancel = "cancel";
    public const string Recovery = "recovery";
    public const string Result = "result";
    public const string Observability = "observability";

    public static readonly IReadOnlyList<string> All =
    [
        Discovery, Configuration, Session, InitialContext, PromptInjection, Mcp,
        HookSessionStart, HookPrompt, HookStop, Tools, Events, AgentExecution,
        Streaming, History, Approvals, Cancel, Recovery, Result, Observability
    ];
}
