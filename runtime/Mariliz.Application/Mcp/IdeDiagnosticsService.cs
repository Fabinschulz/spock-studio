using Mariliz.Application.Audit;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Harness;
using Mariliz.Application.Ide;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Mcp;

public static class IdeIds
{
    public const string ClaudeCode = "claude-code";
    public const string Cursor = "cursor";
    public const string Codex = "codex";
}

public static class IdeActivities
{
    public const string SessionHook = "session-hook";
    public const string PromptHook = "prompt-hook";
    public const string McpTool = "mcp-tool";
    public const string Boot = "boot";
}

// INT-05: o que garante a revisão ao encerrar. Imposto só onde há um hook de fim de turno gravado e íntegro; o resto é texto que o agente pode ignorar.
public static class IdeEndOfTurnModes
{
    public const string Enforced = "enforced";
    public const string Suggested = "suggested";
}

public static class IdeContextStates
{
    public const string Current = "current";
    public const string Stale = "stale";
    public const string Unknown = "unknown";
}

public static class IdeDivergenceCodes
{
    public const string NotConfigured = "not-configured";
    public const string FilesOutdated = "files-outdated";
    public const string ContextStale = "context-stale";
    public const string NeverSeen = "never-seen";
    public const string RecentDenials = "recent-denials";
    public const string NoPromptHook = "no-prompt-hook";
    public const string NoConnection = "no-connection";
    public const string AgentsMdMissing = "agents-md-missing";
}

public sealed record IdeDenialCount(string Code, int Count);

public sealed record IdeDenials(int Total, DateTimeOffset? LastAt, string? LastCode, IReadOnlyList<IdeDenialCount> ByCode);

public sealed record IdeDivergence(string Code, string Message);

/// <param name="Configured">Há arquivos do Spock para esta IDE no projeto e todos íntegros segundo o Harness.</param>
/// <param name="LastContextVersion">A versão que a IDE recebeu na última abertura de sessão (hook).</param>
/// <param name="EndOfTurn"><see cref="IdeEndOfTurnModes"/>: se o lembrete da revisão ao fim do turno é imposto por um hook gravado ou só sugerido pelo texto. Nulo em motor anterior.</param>
/// <param name="Capabilities">Matriz viva do <see cref="IIdeAdapter"/>; ausente em motor anterior à Fase 4.</param>
public sealed record IdeDiagnostic(
    string Id,
    string Name,
    bool Configured,
    DateTimeOffset? LastActivityAt,
    string? LastActivity,
    string? LastTool,
    string? LastContextVersion,
    string ContextState,
    IdeDenials Denials,
    IReadOnlyList<IdeDivergence> Divergences,
    string? EndOfTurn = null,
    IReadOnlyList<IdeCapabilityDeclaration>? Capabilities = null);

public sealed record IdeOtherClients(int Activity, int Denials);

public sealed record IdeDiagnosticsReport(
    string ProjectId,
    string? ContextVersion,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<IdeDiagnostic> Ides,
    IdeOtherClients Other,
    IReadOnlyList<string> Limitations);

// C4: cruza o que a trilha de auditoria registrou das IDEs com o estado dos arquivos do Harness e a versão atual do contexto. Só
// leitura: não abre IDE nem roda nada, e o que sai são códigos, contagens e datas (a trilha já não guarda conteúdo).
public sealed class IdeDiagnosticsService(
    WorkspaceAuthorizer workspace,
    IAuditReader? audit,
    IClock clock,
    Func<string, HarnessStatus> harness,
    Func<string, string?> contextVersion)
{
    public static readonly TimeSpan Window = TimeSpan.FromDays(14);
    public const int MaxEvents = 500;

    private sealed record IdeKind(string Id, string Name, string McpServer, string[] Components, string[] Hooks, string? StopHook = null);

    // Os componentes do Harness que ligam cada IDE ao Spock (arquivo de regra, servidor MCP e hooks); os de banco não contam.
    private static readonly IdeKind[] Kinds =
    [
        new(IdeIds.ClaudeCode, "Claude Code", Catalog.IdeMcpServer, [Catalog.IdeClaudeBootstrap, Catalog.IdeMcpServer, Catalog.HookSession, Catalog.HookPrompt, Catalog.HookStop],
            [Catalog.HookSession, Catalog.HookPrompt, Catalog.HookStop], Catalog.HookStop),
        // IdeCodexBootstrap (AGENTS.md) entra quando o Cursor é o dono do bloco (sem Codex): o terminal não carrega .mdc.
        new(IdeIds.Cursor, "Cursor", Catalog.IdeCursorMcp,
            [Catalog.IdeCursorRule, Catalog.IdeCodexBootstrap, Catalog.IdeCursorMcp, Catalog.HookCursorSession, Catalog.HookCursorStop],
            [Catalog.HookCursorSession, Catalog.HookCursorStop], Catalog.HookCursorStop),
        new(IdeIds.Codex, "Codex", Catalog.IdeCodexMcp,
            [Catalog.IdeCodexBootstrap, Catalog.IdeCodexMcp, Catalog.HookCodexSession, Catalog.HookCodexPrompt, Catalog.HookCodexStop],
            [Catalog.HookCodexSession, Catalog.HookCodexPrompt, Catalog.HookCodexStop], Catalog.HookCodexStop)
    ];

    private static readonly HashSet<string> IdeActions = new(StringComparer.Ordinal)
    {
        AuditActions.IdeContextRead, AuditActions.IdeBootstrap, AuditActions.IdePrompt, AuditActions.IdeBoot, AuditActions.IdeDenied
    };

    private static readonly string[] Broken = ["modified", "missing", "outOfScope"];

    private sealed record IdeEvent(string? Ide, DateTimeOffset At, int Line, string Activity, string? Tool, string? ContextVersion, string? DenialCode);

    // INT-03: aviso da primeira sessão quando só as instruções foram gravadas e o servidor MCP não.
    // ide "cursor" = marca do comando; null = hook sem marca (Claude Code ou Codex).
    public string? FirstSessionTip(string projectId, string? ide)
    {
        if (!workspace.IsAuthorized(projectId)) return null;
        try
        {
            var report = Read(projectId);
            var diagnostic = ide == IdeIds.Cursor
                ? report.Ides.First(item => item.Id == IdeIds.Cursor)
                : report.Ides.FirstOrDefault(item => item.Id is (IdeIds.ClaudeCode or IdeIds.Codex)
                    && item.Divergences.Any(divergence => divergence.Code == IdeDivergenceCodes.NoConnection))
                  ?? report.Ides.First(item => item.Id == IdeIds.ClaudeCode);
            if (diagnostic.Divergences.All(item => item.Code != IdeDivergenceCodes.NoConnection)) return null;
            return IdeConnectionTips.SessionStart(diagnostic.Name);
        }
        catch (Exception ex) when (ex is EngineException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
    }

    public IdeDiagnosticsReport Read(string projectId)
    {
        if (!workspace.IsAuthorized(projectId)) throw EngineErrors.ProjectNotAuthorized();
        var now = clock.UtcNow;
        var limitations = new List<string>
        {
            "O nome do cliente MCP é declarado pela própria IDE no início da conversa; o Spock o registra sem conferir identidade.",
            "A atividade só aparece depois da primeira chamada: uma IDE recém-preparada fica sem registro até alguém usá-la.",
            "Os hooks do Claude Code e do Codex chamam o mesmo comando e não se distinguem no registro; só o hook de sessão do Cursor leva marca. " +
            "Um hook sem marca é do Claude Code, ou do Codex quando só ele tem hooks neste projeto.",
            "O hook por prompt só deixa registro quando avisa algo; um prompt sem aviso não aparece aqui.",
            $"Entram os eventos dos últimos {Window.Days} dias, no máximo {MaxEvents}."
        };

        var status = Safely(() => harness(projectId));
        if (status is null) limitations.Add("O estado dos arquivos do Harness não pôde ser lido agora; por isso nenhuma IDE aparece como preparada.");
        var current = Safely(() => contextVersion(projectId));
        if (current is null) limitations.Add("A versão atual do contexto não pôde ser calculada agora; o estado do contexto de cada IDE fica desconhecido.");

        var states = (status?.Components ?? []).ToDictionary(component => component.Id, component => component.State, StringComparer.Ordinal);
        var unmarkedHookIde = UnmarkedHookIde(states);

        var all = ReadEvents(projectId, now, unmarkedHookIde, out var truncated);
        if (truncated) limitations.Add($"Havia mais de {MaxEvents} eventos na janela; só os {MaxEvents} mais recentes foram lidos.");

        var ides = Kinds.Select(kind => Diagnose(kind, states, all.Where(item => item.Ide == kind.Id).ToList(), current, now)).ToList();
        var others = all.Where(item => item.Ide is null).ToList();
        return new IdeDiagnosticsReport(projectId, current, now, ides,
            new IdeOtherClients(others.Count(item => item.DenialCode is null), others.Count(item => item.DenialCode is not null)), limitations);
    }

    private IdeDiagnostic Diagnose(IdeKind kind, Dictionary<string, string> states, IReadOnlyList<IdeEvent> events, string? current, DateTimeOffset now)
    {
        var present = kind.Components.Where(states.ContainsKey).ToList();
        var broken = present.Where(id => Broken.Contains(states[id])).ToList();
        var configured = present.Count > 0 && broken.Count == 0;

        var last = events.FirstOrDefault();
        var lastTool = last is { Activity: IdeActivities.McpTool or IdeActivities.Boot } ? last.Tool : null;
        var lastVersion = events.FirstOrDefault(item => item is { Activity: IdeActivities.SessionHook, DenialCode: null })?.ContextVersion;
        var state = lastVersion is null || current is null ? IdeContextStates.Unknown
            : lastVersion == current ? IdeContextStates.Current : IdeContextStates.Stale;

        var denied = events.Where(item => item.DenialCode is not null).ToList();
        var byCode = denied.GroupBy(item => item.DenialCode!, StringComparer.Ordinal)
            .Select(group => new IdeDenialCount(group.Key, group.Count()))
            .OrderByDescending(item => item.Count).ThenBy(item => item.Code, StringComparer.Ordinal).ToList();
        var denials = new IdeDenials(denied.Count, denied.Count == 0 ? null : denied[0].At, denied.Count == 0 ? null : denied[0].DenialCode, byCode);

        var divergences = new List<IdeDivergence>();
        if (present.Count == 0)
            divergences.Add(new(IdeDivergenceCodes.NotConfigured,
                $"O Spock ainda não preparou os arquivos do {kind.Name} neste projeto. Aplique o Harness com esta IDE na tela Configurar."));
        else if (broken.Count > 0)
            divergences.Add(new(IdeDivergenceCodes.FilesOutdated,
                $"Arquivos do Spock do {kind.Name} foram alterados ou apagados: {Labels(broken)}. Reaplique o Harness na tela Configurar para voltar ao plano atual."));
        if (state == IdeContextStates.Stale)
            divergences.Add(new(IdeDivergenceCodes.ContextStale,
                $"A última sessão do {kind.Name} recebeu a versão {lastVersion} do contexto, e a atual é {current}. Reinicie a sessão para a IDE receber o contexto novo."));
        // Sem o comando spock na máquina que preparou o Harness, o plano grava só as instruções (o servidor e os hooks ficam de fora).
        // A IDE parece preparada, mas não tem como chamar o Spock; só uma chamada MCP vista prova que alguém a conectou por outro caminho.
        var noConnection = configured && !states.ContainsKey(kind.McpServer)
            && !events.Any(item => item is { Activity: IdeActivities.McpTool or IdeActivities.Boot, DenialCode: null });
        if (noConnection)
            divergences.Add(new(IdeDivergenceCodes.NoConnection, IdeConnectionTips.NoConnectionMessage(kind.Name)));
        else if (configured && last is null)
            divergences.Add(new(IdeDivergenceCodes.NeverSeen,
                $"O {kind.Name} está preparado, mas o Spock não registrou nenhuma atividade dele nos últimos {Window.Days} dias. Abra uma sessão nesta pasta e confira se o servidor MCP e os hooks estão ativos na IDE."));
        if (denied.Count > 0)
            divergences.Add(new(IdeDivergenceCodes.RecentDenials,
                $"O Spock recusou {(denied.Count == 1 ? "1 pedido" : $"{denied.Count} pedidos")} do {kind.Name} nos últimos {Window.Days} dias; o motivo mais frequente foi {byCode[0].Code}: {DenialAdvice(byCode[0].Code)}"));
        if (kind.Id == IdeIds.Cursor && present.Count > 0 && !states.ContainsKey(Catalog.IdeCodexBootstrap))
            divergences.Add(new(IdeDivergenceCodes.AgentsMdMissing,
                "Falta o bloco do Spock no AGENTS.md: o terminal do Cursor não carrega a regra .mdc. Reaplique o Harness na tela Configurar com o Cursor entre os ambientes (sem o Codex, ou o Codex assume o AGENTS.md)."));
        if (kind.Id == IdeIds.Cursor && configured)
        {
            var stopProjected = kind.StopHook is { } stop && states.ContainsKey(stop) && !Broken.Contains(states[stop]);
            divergences.Add(new(IdeDivergenceCodes.NoPromptHook,
                stopProjected
                    ? "O Cursor não tem hook por prompt: o contexto de sessão pode chegar depois do primeiro pedido; se mudar no meio, chame spock_context_bootstrap. O fim de turno usa followup_message (janela; ainda sem prova RealSession)."
                    : "O Cursor não tem hook por prompt: o contexto de sessão pode chegar depois do primeiro pedido; se mudar no meio, chame spock_context_bootstrap. A revisão ao fim do turno é só sugerida (não há hook de stop)."));
        }

        // Imposto só com o hook de fim de turno gravado e íntegro; sem ele, a revisão é só pedida no texto.
        var endOfTurn = kind.StopHook is { } stopHook && states.TryGetValue(stopHook, out var stopState) && !Broken.Contains(stopState)
            ? IdeEndOfTurnModes.Enforced : IdeEndOfTurnModes.Suggested;
        // A matriz vem do adaptador tipado, nunca do fato de o Harness ter gravado arquivos.
        var capabilities = IdeAdapterCatalog.CapabilitiesOf(kind.Id);
        return new IdeDiagnostic(kind.Id, kind.Name, configured, last?.At, last?.Activity, lastTool, lastVersion, state, denials, divergences, endOfTurn,
            capabilities);
    }

    private IReadOnlyList<IdeEvent> ReadEvents(string projectId, DateTimeOffset now, string unmarkedHookIde, out bool truncated)
    {
        var since = now - Window;
        IReadOnlyList<AuditRecord> records;
        try
        {
            records = audit?.ReadAll() ?? [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            truncated = false;
            return [];
        }

        var inWindow = records
            .Where(record => IdeActions.Contains(record.Action) && record.At >= since
                             && JsonRead.Text(record.Detail, "projectId") == projectId)
            .OrderByDescending(record => record.At).ThenByDescending(record => record.Line)
            .ToList();
        truncated = inWindow.Count > MaxEvents;
        return inWindow.Take(MaxEvents).Select(record => Classify(record, unmarkedHookIde)).ToList();
    }

    private static IdeEvent Classify(AuditRecord record, string unmarkedHookIde)
    {
        var d = record.Detail;
        var denial = record.Action == AuditActions.IdeDenied ? JsonRead.Text(d, "code") ?? "UNKNOWN" : null;
        var hook = record.Action switch
        {
            AuditActions.IdeBootstrap => IdeActivities.SessionHook,
            AuditActions.IdePrompt => IdeActivities.PromptHook,
            AuditActions.IdeDenied when JsonRead.Text(d, "hook") == "session" => IdeActivities.SessionHook,
            AuditActions.IdeDenied when JsonRead.Text(d, "hook") == "prompt" => IdeActivities.PromptHook,
            _ => null
        };
        var activity = hook ?? (record.Action == AuditActions.IdeBoot ? IdeActivities.Boot : IdeActivities.McpTool);
        // O hook diz quem é pela marca do comando; o resto, pelo nome que a IDE deu de si ao abrir a conversa MCP.
        var ide = hook is not null ? (JsonRead.Text(d, "ide") == IdeIds.Cursor ? IdeIds.Cursor : unmarkedHookIde) : IdeOfClient(JsonRead.Text(d, "client"));
        var tool = activity is IdeActivities.McpTool or IdeActivities.Boot ? JsonRead.Text(d, "tool") : null;
        var version = record.Action == AuditActions.IdeBootstrap ? JsonRead.NonBlank(d["contextVersion"]) : null;
        return new IdeEvent(ide, record.At, record.Line, activity, tool, version, denial);
    }

    // O nome varia por versão e por plataforma; a regra é tolerante. O Claude Desktop (claude-ai) é outro produto e não tem Harness.
    internal static string? IdeOfClient(string? client)
    {
        if (string.IsNullOrWhiteSpace(client)) return null;
        var name = client.ToLowerInvariant();
        if (name.Contains("cursor", StringComparison.Ordinal)) return IdeIds.Cursor;
        if (name.Contains("codex", StringComparison.Ordinal)) return IdeIds.Codex;
        if (name.Contains("claude", StringComparison.Ordinal)
            && !name.Contains("desktop", StringComparison.Ordinal) && !name.StartsWith("claude-ai", StringComparison.Ordinal)
            && !name.StartsWith("claude.ai", StringComparison.Ordinal))
            return IdeIds.ClaudeCode;
        return null;
    }

    // Os dois comandos são iguais: sem outra pista, o hook sem marca é do Claude Code, salvo quando só o Codex tem hooks no projeto.
    private static string UnmarkedHookIde(Dictionary<string, string> states)
    {
        bool Has(IdeKind kind) => kind.Hooks.Any(states.ContainsKey);
        var claude = Kinds.Single(kind => kind.Id == IdeIds.ClaudeCode);
        var codex = Kinds.Single(kind => kind.Id == IdeIds.Codex);
        return !Has(claude) && Has(codex) ? IdeIds.Codex : IdeIds.ClaudeCode;
    }

    private static string Labels(IReadOnlyList<string> ids)
    {
        var labels = ids.Select(HarnessLabels.Of).ToList();
        return labels.Count <= 4 ? string.Join(", ", labels) : $"{string.Join(", ", labels.Take(4))} e mais {labels.Count - 4}";
    }

    private static string DenialAdvice(string code) => code switch
    {
        McpErrorCodes.ProjectNotFound => "o projeto pedido não está aberto no Spock ou está fora do escopo da conexão. Abra a pasta no Spock Studio ou confira o projeto do servidor MCP.",
        McpErrorCodes.ProjectAmbiguous => "mais de uma cópia responde pelo mesmo nome. Peça pelo id da cópia (p-), que spock_list_projects mostra.",
        McpErrorCodes.ProjectNotAuthorized => "o projeto não está autorizado no Spock. Autorize a pasta pelo aplicativo.",
        McpErrorCodes.PolicyDenied => "a política do projeto não libera esta leitura para agentes. Ajuste o que a conexão libera na tela do projeto.",
        _ => "veja a trilha de auditoria do projeto."
    };

    private static T? Safely<T>(Func<T?> read) where T : class
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is EngineException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
    }
}
