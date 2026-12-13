using Mariliz.Application.Mcp;

namespace Mariliz.Application.Ide;

/// <summary>Matriz viva Cursor (janela × terminal). Supported só com docs/projeção; sem sessão real.</summary>
public sealed class CursorIdeAdapter : IIdeAdapter
{
    public string Id => IdeIds.Cursor;
    public string Name => "Cursor";

    public IReadOnlyList<IdeCapabilityDeclaration> Capabilities { get; } =
    [
        Row(IdeCapabilities.Discovery, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.SpockProjection,
            "Detectado pela conexão MCP e pela tela Agentes."),
        Row(IdeCapabilities.Configuration, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.SpockProjection,
            "mcp.json do usuário e Harness (.cursor/mcp.json, regra .mdc, AGENTS.md)."),
        Row(IdeCapabilities.Session, IdeCapabilitySupport.PartiallySupported, IdeCapabilityEvidence.Docs,
            "Sessão na janela e no terminal; sem controle programático do agente da UI."),
        Row(IdeCapabilities.InitialContext, IdeCapabilitySupport.PartiallySupported, IdeCapabilityEvidence.Docs,
            "A regra .mdc (alwaysApply) e o MCP spock entregam o contexto. O hook de sessão pode chegar depois do primeiro pedido.",
            IdeHonestySurfaces.Window, "Janela de agentes"),
        Row(IdeCapabilities.InitialContext, IdeCapabilitySupport.PartiallySupported, IdeCapabilityEvidence.Docs,
            "O terminal não carrega .mdc. O bloco do Spock no AGENTS.md (e o MCP) é o que vale ali.",
            IdeHonestySurfaces.Terminal, "Terminal"),
        Row(IdeCapabilities.PromptInjection, IdeCapabilitySupport.Unsupported, IdeCapabilityEvidence.Docs,
            "Não há hook por prompt. Se o contexto mudar, chame spock_context_bootstrap de novo.",
            IdeHonestySurfaces.MidSession, "Contexto no meio da sessão"),
        Row(IdeCapabilities.Mcp, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.SpockProjection,
            "Servidor MCP do projeto via stdio."),
        Row(IdeCapabilities.HookSessionStart, IdeCapabilitySupport.PartiallySupported, IdeCapabilityEvidence.Docs,
            "sessionStart da janela é fire-and-forget: o Spock projeta o hook, mas a janela não espera o bootstrap."),
        Row(IdeCapabilities.HookPrompt, IdeCapabilitySupport.Unsupported, IdeCapabilityEvidence.Docs,
            "Cursor não documenta hook por prompt."),
        Row(IdeCapabilities.HookStop, IdeCapabilitySupport.PartiallySupported, IdeCapabilityEvidence.SpockProjection,
            "O Spock projeta stop com followup_message (só status=completed na janela). Ainda sem prova RealSession; o terminal não foi homologado.",
            IdeHonestySurfaces.EndOfTurn, "Fim do turno"),
        Row(IdeCapabilities.Tools, IdeCapabilitySupport.Supported, IdeCapabilityEvidence.SpockProjection,
            "Ferramentas agentFacing do catálogo MCP."),
        Row(IdeCapabilities.Events, IdeCapabilitySupport.PartiallySupported, IdeCapabilityEvidence.SpockProjection,
            "Auditoria de hooks/MCP; sem stream de eventos da UI do Cursor."),
        Row(IdeCapabilities.AgentExecution, IdeCapabilitySupport.Unsupported, IdeCapabilityEvidence.Docs,
            "Sem API pública para dirigir o agente da janela."),
        Row(IdeCapabilities.Streaming, IdeCapabilitySupport.NotVerified, IdeCapabilityEvidence.Docs),
        Row(IdeCapabilities.History, IdeCapabilitySupport.NotVerified, IdeCapabilityEvidence.Docs),
        Row(IdeCapabilities.Approvals, IdeCapabilitySupport.NotVerified, IdeCapabilityEvidence.Docs),
        Row(IdeCapabilities.Cancel, IdeCapabilitySupport.NotVerified, IdeCapabilityEvidence.Docs),
        Row(IdeCapabilities.Recovery, IdeCapabilitySupport.NotVerified, IdeCapabilityEvidence.Docs),
        Row(IdeCapabilities.Result, IdeCapabilitySupport.NotVerified, IdeCapabilityEvidence.Docs),
        Row(IdeCapabilities.Observability, IdeCapabilitySupport.PartiallySupported, IdeCapabilityEvidence.SpockProjection,
            "ide.diagnostics + audit MCP; sem observabilidade nativa da sessão Cursor.")
    ];

    private static IdeCapabilityDeclaration Row(
        string capability, string support, string evidence, string? note = null, string? surface = null, string? title = null) =>
        new(capability, support, evidence, note, surface, title);
}
