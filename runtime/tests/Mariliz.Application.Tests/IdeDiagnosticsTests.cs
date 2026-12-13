using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Harness;
using Mariliz.Application.Integrations;
using Mariliz.Application.Mcp;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// C4: o diagnóstico de IDE cruza a trilha de auditoria com o estado dos arquivos do Harness e a versão atual do contexto.
public sealed class IdeDiagnosticsTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private const string Current = "ctx-aaaaaaaaaaaaaaaa";
    private const string Older = "ctx-bbbbbbbbbbbbbbbb";

    private readonly TempProject _project = TempProject.Dotnet();
    private readonly List<AuditRecord> _records = [];
    private readonly Dictionary<string, string> _components = new(StringComparer.Ordinal);
    private string? _version = Current;
    private int _line;

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private string Authorize() => Workspace().Authorize(_project.Root).Project!.ProjectId;

    private sealed class ListAudit(List<AuditRecord> records) : IAuditReader
    {
        public IReadOnlyList<AuditRecord> ReadAll() => [.. records];
    }

    private IdeDiagnosticsService Service() => new(Workspace(), new ListAudit(_records), new FakeClock { UtcNow = Now },
        projectId => new HarnessStatus(projectId, Now, _components.Count > 0, true, null, null, null,
            [.. _components.Select(pair => new HarnessComponentStatus(pair.Key, pair.Key, "hook", "1", pair.Value, true, []))], [], 0, 0, 0, 0),
        _ => _version);

    private void Add(string action, JsonObject detail, TimeSpan? ago = null) =>
        _records.Add(new AuditRecord(++_line, Now - (ago ?? TimeSpan.FromHours(1)), action, detail));

    private static JsonObject Detail(string? projectId, params (string Key, string Value)[] fields)
    {
        var detail = new JsonObject();
        if (projectId is not null) detail["projectId"] = projectId;
        foreach (var (key, value) in fields) detail[key] = value;
        return detail;
    }

    private void Read(string projectId, string tool, string? client, TimeSpan? ago = null) =>
        Add(AuditActions.IdeContextRead, client is null ? Detail(projectId, ("tool", tool)) : Detail(projectId, ("tool", tool), ("client", client)), ago);

    private void Session(string projectId, string version, string? ide = null, TimeSpan? ago = null) =>
        Add(AuditActions.IdeBootstrap, ide is null ? Detail(projectId, ("contextVersion", version)) : Detail(projectId, ("contextVersion", version), ("ide", ide)), ago);

    private void Denied(string? projectId, string code, string? client = "claude-code", string tool = "project_briefing", TimeSpan? ago = null) =>
        Add(AuditActions.IdeDenied, client is null ? Detail(projectId, ("code", code), ("tool", tool)) : Detail(projectId, ("code", code), ("tool", tool), ("client", client)), ago);

    private void Prepare(params string[] ids)
    {
        foreach (var id in ids) _components[id] = "intact";
    }

    private static IdeDiagnostic Of(IdeDiagnosticsReport report, string id) => report.Ides.Single(ide => ide.Id == id);

    private static IReadOnlyList<string> Codes(IdeDiagnostic ide) => ide.Divergences.Select(item => item.Code).ToList();

    // INT-05: "imposto" só para quem tem o hook de fim de turno gravado e íntegro; o resto é texto que o agente pode ignorar.
    [Fact]
    public void Revisao_ao_encerrar_e_imposta_nas_tres_IDEs_com_o_hook_gravado()
    {
        var projectId = Authorize();
        Prepare(Catalog.IdeClaudeBootstrap, Catalog.IdeMcpServer, Catalog.HookSession, Catalog.HookPrompt, Catalog.HookStop,
            Catalog.IdeCursorRule, Catalog.IdeCursorMcp, Catalog.HookCursorSession, Catalog.HookCursorStop,
            Catalog.IdeCodexBootstrap, Catalog.IdeCodexMcp, Catalog.HookCodexSession, Catalog.HookCodexStop);

        var report = Service().Read(projectId);

        Assert.Equal(IdeEndOfTurnModes.Enforced, Of(report, "claude-code").EndOfTurn);
        Assert.Equal(IdeEndOfTurnModes.Enforced, Of(report, "cursor").EndOfTurn);
        Assert.Equal(IdeEndOfTurnModes.Enforced, Of(report, "codex").EndOfTurn);
    }

    [Fact]
    public void Revisao_ao_encerrar_e_so_sugerida_sem_o_hook_ou_com_ele_apagado_a_mao()
    {
        var projectId = Authorize();
        Prepare(Catalog.IdeClaudeBootstrap, Catalog.IdeMcpServer, Catalog.HookSession, Catalog.HookPrompt);
        Assert.Equal(IdeEndOfTurnModes.Suggested, Of(Service().Read(projectId), "claude-code").EndOfTurn);

        _components[Catalog.HookStop] = "missing";
        var report = Service().Read(projectId);

        Assert.Equal(IdeEndOfTurnModes.Suggested, Of(report, "claude-code").EndOfTurn);
        Assert.Contains("files-outdated", Codes(Of(report, "claude-code")));
    }

    [Fact]
    public void Projeto_sem_nenhuma_atividade_mostra_as_tres_IDEs_na_ordem_e_sem_inventar_nada()
    {
        var projectId = Authorize();

        var report = Service().Read(projectId);

        Assert.Equal(["claude-code", "cursor", "codex"], report.Ides.Select(ide => ide.Id));
        Assert.Equal(["Claude Code", "Cursor", "Codex"], report.Ides.Select(ide => ide.Name));
        Assert.All(report.Ides, ide =>
        {
            Assert.False(ide.Configured);
            Assert.Null(ide.LastActivityAt);
            Assert.Null(ide.LastActivity);
            Assert.Null(ide.LastTool);
            Assert.Null(ide.LastContextVersion);
            Assert.Equal("unknown", ide.ContextState);
            Assert.Equal(0, ide.Denials.Total);
            Assert.Empty(ide.Denials.ByCode);
            Assert.Equal(["not-configured"], Codes(ide));
        });
        Assert.Equal(new IdeOtherClients(0, 0), report.Other);
        Assert.Equal(Current, report.ContextVersion);
        Assert.Equal(Now, report.GeneratedAt);
    }

    [Fact]
    public void Limitacoes_dizem_que_o_client_e_declarado_e_que_a_atividade_so_aparece_depois_da_primeira_chamada()
    {
        var projectId = Authorize();
        var report = Service().Read(projectId);

        Assert.Contains(report.Limitations, text => text.Contains("declarado pela própria IDE", StringComparison.Ordinal));
        Assert.Contains(report.Limitations, text => text.Contains("depois da primeira chamada", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("claude-code", "claude-code")]
    [InlineData("Claude Code", "claude-code")]
    [InlineData("cursor-vscode", "cursor")]
    [InlineData("Cursor", "cursor")]
    [InlineData("codex-mcp-client", "codex")]
    [InlineData("codex", "codex")]
    [InlineData("claude-ai", null)]
    [InlineData("Claude Desktop", null)]
    [InlineData("teste", null)]
    [InlineData(null, null)]
    public void O_client_do_initialize_decide_a_IDE_e_o_resto_vai_para_outros(string? client, string? expected) =>
        Assert.Equal(expected, IdeDiagnosticsService.IdeOfClient(client));

    [Fact]
    public void Chamadas_MCP_sao_atribuidas_pelo_client_e_a_ultima_diz_a_ferramenta()
    {
        var projectId = Authorize();
        Read(projectId, "project_briefing", "claude-code", TimeSpan.FromHours(5));
        Read(projectId, "search_project", "claude-code", TimeSpan.FromHours(2));
        Read(projectId, "decisions", "cursor-vscode", TimeSpan.FromHours(3));
        Add(AuditActions.IdeBoot, Detail(projectId, ("tool", "spock_boot"), ("client", "codex-mcp-client")), TimeSpan.FromHours(4));
        Read(projectId, "list_projects", "Claude Desktop");
        Read(projectId, "list_projects", null);

        var report = Service().Read(projectId);

        var claude = Of(report, "claude-code");
        Assert.Equal(("mcp-tool", "search_project", Now.AddHours(-2)), (claude.LastActivity, claude.LastTool, claude.LastActivityAt));
        var cursor = Of(report, "cursor");
        Assert.Equal(("mcp-tool", "decisions"), (cursor.LastActivity, cursor.LastTool));
        var codex = Of(report, "codex");
        Assert.Equal(("boot", "spock_boot"), (codex.LastActivity, codex.LastTool));
        Assert.Equal(new IdeOtherClients(2, 0), report.Other);
    }

    [Fact]
    public void Hook_de_sessao_leva_a_marca_do_Cursor_e_o_sem_marca_e_do_Claude_Code()
    {
        var projectId = Authorize();
        Session(projectId, Older, ago: TimeSpan.FromHours(6));
        Session(projectId, Current, ide: "cursor", ago: TimeSpan.FromHours(2));
        Add(AuditActions.IdePrompt, Detail(projectId, ("contextVersion", Current)), TimeSpan.FromHours(1));

        var report = Service().Read(projectId);

        var claude = Of(report, "claude-code");
        Assert.Equal(("prompt-hook", Older), (claude.LastActivity, claude.LastContextVersion));
        var cursor = Of(report, "cursor");
        Assert.Equal(("session-hook", Current), (cursor.LastActivity, cursor.LastContextVersion));
        Assert.Null(cursor.LastTool);
        Assert.Null(Of(report, "codex").LastActivity);
    }

    [Fact]
    public void Hook_sem_marca_vai_para_o_Codex_so_quando_ele_e_o_unico_com_hooks_no_projeto()
    {
        var projectId = Authorize();
        Session(projectId, Current);

        Prepare(Catalog.HookCodexSession);
        Assert.Equal("session-hook", Of(Service().Read(projectId), "codex").LastActivity);
        Assert.Null(Of(Service().Read(projectId), "claude-code").LastActivity);

        Prepare(Catalog.HookSession);
        var both = Service().Read(projectId);
        Assert.Equal("session-hook", Of(both, "claude-code").LastActivity);
        Assert.Null(Of(both, "codex").LastActivity);
    }

    [Fact]
    public void Recusas_sao_contadas_por_codigo_na_janela_de_14_dias()
    {
        var projectId = Authorize();
        Denied(projectId, "POLICY_DENIED", ago: TimeSpan.FromDays(1));
        Denied(projectId, "PROJECT_NOT_FOUND", ago: TimeSpan.FromHours(3));
        Denied(projectId, "POLICY_DENIED", ago: TimeSpan.FromDays(10));
        Denied(projectId, "PROJECT_AMBIGUOUS", ago: TimeSpan.FromDays(15));
        Denied(projectId, "POLICY_DENIED", client: "cursor", ago: TimeSpan.FromDays(2));
        Denied(projectId, "PROJECT_NOT_FOUND", client: null);

        var report = Service().Read(projectId);

        var denials = Of(report, "claude-code").Denials;
        Assert.Equal(3, denials.Total);
        Assert.Equal([new IdeDenialCount("POLICY_DENIED", 2), new IdeDenialCount("PROJECT_NOT_FOUND", 1)], denials.ByCode);
        Assert.Equal(("PROJECT_NOT_FOUND", Now.AddHours(-3)), (denials.LastCode, denials.LastAt));
        Assert.Equal(1, Of(report, "cursor").Denials.Total);
        Assert.Equal(0, Of(report, "codex").Denials.Total);
        Assert.Equal(new IdeOtherClients(0, 1), report.Other);
        var divergence = Assert.Single(Of(report, "claude-code").Divergences, item => item.Code == "recent-denials");
        Assert.Contains("3 pedidos", divergence.Message, StringComparison.Ordinal);
        Assert.Contains("POLICY_DENIED", divergence.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Recusa_de_hook_e_atribuida_pela_marca_e_conta_como_atividade_do_hook()
    {
        var projectId = Authorize();
        Add(AuditActions.IdeDenied, Detail(projectId, ("code", "PROJECT_NOT_AUTHORIZED"), ("hook", "session"), ("ide", "cursor")));

        var cursor = Of(Service().Read(projectId), "cursor");

        Assert.Equal(("session-hook", 1), (cursor.LastActivity, cursor.Denials.Total));
        Assert.Null(cursor.LastContextVersion);
    }

    [Fact]
    public void Estado_do_contexto_e_atual_defasado_ou_desconhecido()
    {
        var projectId = Authorize();

        Assert.Equal("unknown", Of(Service().Read(projectId), "claude-code").ContextState);

        Session(projectId, Current);
        Assert.Equal("current", Of(Service().Read(projectId), "claude-code").ContextState);

        _version = "ctx-cccccccccccccccc";
        var stale = Of(Service().Read(projectId), "claude-code");
        Assert.Equal("stale", stale.ContextState);
        Assert.Equal(Current, stale.LastContextVersion);

        _version = null;
        var unknown = Service().Read(projectId);
        Assert.Equal("unknown", Of(unknown, "claude-code").ContextState);
        Assert.Null(unknown.ContextVersion);
        Assert.Contains(unknown.Limitations, text => text.Contains("versão atual do contexto", StringComparison.Ordinal));
    }

    // INT-03: sem o comando spock no PATH o plano grava só as instruções. A IDE parece preparada, mas não tem como chamar o Spock.
    [Theory]
    [InlineData("claude-code", "Claude Code")]
    [InlineData("cursor", "Cursor")]
    [InlineData("codex", "Codex")]
    public void IDE_com_so_as_instrucoes_e_sem_o_servidor_MCP_diz_no_connection_em_vez_de_never_seen(string ide, string name)
    {
        var projectId = Authorize();
        Prepare(ide switch { "cursor" => Catalog.IdeCursorRule, "codex" => Catalog.IdeCodexBootstrap, _ => Catalog.IdeClaudeBootstrap });

        var diagnostic = Of(Service().Read(projectId), ide);

        Assert.Contains("no-connection", Codes(diagnostic));
        Assert.DoesNotContain("never-seen", Codes(diagnostic));
        var message = diagnostic.Divergences.Single(item => item.Code == "no-connection").Message;
        Assert.Equal(IdeConnectionTips.NoConnectionMessage(name), message);
        Assert.Contains(name, message);
        Assert.Contains("servidor MCP", message);
        Assert.Contains("tela Agentes", message);
    }

    // INT-03: o mesmo critério alimenta o aviso do SessionStart / additional_context (primeira sessão sem MCP).
    [Theory]
    [InlineData("claude-code", null, "Claude Code")]
    [InlineData("cursor", "cursor", "Cursor")]
    [InlineData("codex", null, "Codex")]
    public void FirstSessionTip_avisa_quando_so_as_instrucoes_foram_gravadas(string ide, string? hookIde, string name)
    {
        var projectId = Authorize();
        Prepare(ide switch { "cursor" => Catalog.IdeCursorRule, "codex" => Catalog.IdeCodexBootstrap, _ => Catalog.IdeClaudeBootstrap });

        var tip = Service().FirstSessionTip(projectId, hookIde);

        Assert.Equal(IdeConnectionTips.SessionStart(name), tip);
        Assert.StartsWith("Spock:", tip);
        Assert.Contains("ferramentas MCP", tip);
        Assert.DoesNotContain("RealSession", tip, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void FirstSessionTip_fica_nulo_quando_o_servidor_MCP_foi_gravado_ou_ja_houve_chamada()
    {
        var projectId = Authorize();
        Prepare(Catalog.IdeClaudeBootstrap, Catalog.IdeMcpServer);
        Assert.Null(Service().FirstSessionTip(projectId, null));

        _components.Clear();
        Prepare(Catalog.IdeClaudeBootstrap);
        Read(projectId, "project_briefing", "claude-code");
        Assert.Null(Service().FirstSessionTip(projectId, null));
    }

    [Fact]
    public void FirstSessionTip_texto_compartilha_a_mensagem_da_tela_Agentes()
    {
        Assert.Contains(IdeConnectionTips.NoConnectionMessage("Cursor"), IdeConnectionTips.SessionStart("Cursor"));
        Assert.EndsWith("\n", IdeConnectionTips.SessionStart("Cursor"));
    }

    [Fact]
    public void Servidor_MCP_gravado_ou_atividade_MCP_vista_nao_acusam_falta_de_conexao()
    {
        var projectId = Authorize();
        Prepare(Catalog.IdeClaudeBootstrap, Catalog.IdeMcpServer);
        Prepare(Catalog.IdeCodexBootstrap);
        Prepare(Catalog.IdeCursorRule);

        // O servidor veio de fora do Harness (conectado pela tela Agentes): a IDE chamou o Spock, então a conexão existe.
        Read(projectId, "project_briefing", "codex-cli");

        var report = Service().Read(projectId);

        Assert.DoesNotContain("no-connection", Codes(Of(report, "claude-code")));
        Assert.DoesNotContain("no-connection", Codes(Of(report, "codex")));
        Assert.Contains("no-connection", Codes(Of(report, "cursor")));
    }

    [Fact]
    public void Quem_nunca_foi_preparado_continua_dizendo_so_not_configured()
    {
        var projectId = Authorize();

        Assert.Equal(["not-configured"], Codes(Of(Service().Read(projectId), "codex")));
    }

    [Fact]
    public void A_ultima_sessao_vale_e_chamada_MCP_nao_muda_a_versao_recebida()
    {
        var projectId = Authorize();
        Session(projectId, Older, ago: TimeSpan.FromHours(8));
        Session(projectId, Current, ago: TimeSpan.FromHours(4));
        Read(projectId, "project_briefing", "claude-code", TimeSpan.FromHours(1));

        var claude = Of(Service().Read(projectId), "claude-code");

        Assert.Equal((Current, "current", "mcp-tool"), (claude.LastContextVersion, claude.ContextState, claude.LastActivity));
    }

    [Fact]
    public void IDE_nunca_preparada_diz_not_configured_e_a_preparada_sem_uso_diz_never_seen()
    {
        var projectId = Authorize();
        Prepare(Catalog.IdeClaudeBootstrap, Catalog.IdeMcpServer, Catalog.HookSession);

        var report = Service().Read(projectId);

        var claude = Of(report, "claude-code");
        Assert.True(claude.Configured);
        Assert.Equal(["never-seen"], Codes(claude));
        Assert.Equal(["not-configured"], Codes(Of(report, "codex")));
        Assert.False(Of(report, "codex").Configured);

        Session(projectId, Current);
        Assert.Empty(Of(Service().Read(projectId), "claude-code").Divergences);
    }

    [Fact]
    public void Arquivo_alterado_ou_apagado_diz_files_outdated_e_tira_o_configured()
    {
        var projectId = Authorize();
        Prepare(Catalog.IdeClaudeBootstrap, Catalog.IdeMcpServer);
        _components[Catalog.HookSession] = "modified";
        _components[Catalog.IdeCodexMcp] = "missing";
        _components[Catalog.IdeCodexBootstrap] = "kept";
        Session(projectId, Current);

        var report = Service().Read(projectId);

        var claude = Of(report, "claude-code");
        Assert.False(claude.Configured);
        var outdated = Assert.Single(claude.Divergences);
        Assert.Equal("files-outdated", outdated.Code);
        Assert.Contains(HarnessLabels.Of(Catalog.HookSession), outdated.Message, StringComparison.Ordinal);
        var codex = Of(report, "codex");
        Assert.False(codex.Configured);
        Assert.Equal(["files-outdated"], Codes(codex));
        Assert.Contains(HarnessLabels.Of(Catalog.IdeCodexMcp), codex.Divergences[0].Message, StringComparison.Ordinal);
        Assert.DoesNotContain(HarnessLabels.Of(Catalog.IdeCodexBootstrap), codex.Divergences[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Contexto_defasado_pede_para_reiniciar_a_sessao()
    {
        var projectId = Authorize();
        Prepare(Catalog.IdeClaudeBootstrap, Catalog.IdeMcpServer);
        Session(projectId, Older);

        var claude = Of(Service().Read(projectId), "claude-code");

        var stale = Assert.Single(claude.Divergences);
        Assert.Equal("context-stale", stale.Code);
        Assert.Contains(Older, stale.Message, StringComparison.Ordinal);
        Assert.Contains(Current, stale.Message, StringComparison.Ordinal);
        Assert.Contains("Reinicie a sessão", stale.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Cursor_preparado_traz_a_limitacao_do_hook_por_prompt_como_informativa()
    {
        var projectId = Authorize();
        Prepare(Catalog.IdeCursorRule, Catalog.IdeCodexBootstrap, Catalog.IdeCursorMcp, Catalog.HookCursorSession);
        Session(projectId, Current, ide: "cursor");

        var cursor = Of(Service().Read(projectId), "cursor");

        Assert.True(cursor.Configured);
        Assert.Equal(["no-prompt-hook"], Codes(cursor));
        Assert.False(Codes(Of(Service().Read(projectId), "claude-code")).Contains("no-prompt-hook"));
    }

    [Fact]
    public void Cursor_sem_AGENTS_md_avisa_que_o_terminal_fica_sem_o_bloco()
    {
        var projectId = Authorize();
        Prepare(Catalog.IdeCursorRule, Catalog.IdeCursorMcp, Catalog.HookCursorSession);

        var cursor = Of(Service().Read(projectId), "cursor");

        Assert.True(cursor.Configured);
        Assert.Contains("agents-md-missing", Codes(cursor));
        Assert.Contains("AGENTS.md", cursor.Divergences.Single(item => item.Code == "agents-md-missing").Message);
    }

    [Fact]
    public void Eventos_de_outro_projeto_e_recusa_sem_projeto_nao_aparecem()
    {
        var projectId = Authorize();
        Read("p-outroprojeto", "project_briefing", "claude-code");
        Session("p-outroprojeto", Current);
        Denied("p-outroprojeto", "POLICY_DENIED");
        Denied(null, "PROJECT_NOT_FOUND");
        Add(AuditActions.IdeDenied, Detail(null, ("code", "PROJECT_NOT_FOUND"), ("hook", "session")));
        Add(AuditActions.IdeContextRead, Detail(null, ("tool", "list_projects"), ("client", "claude-code")));

        var report = Service().Read(projectId);

        Assert.All(report.Ides, ide =>
        {
            Assert.Null(ide.LastActivityAt);
            Assert.Equal(0, ide.Denials.Total);
        });
        Assert.Equal(new IdeOtherClients(0, 0), report.Other);
    }

    [Fact]
    public void Eventos_fora_da_janela_de_14_dias_e_acoes_que_nao_sao_de_IDE_ficam_de_fora()
    {
        var projectId = Authorize();
        Read(projectId, "project_briefing", "claude-code", TimeSpan.FromDays(14) + TimeSpan.FromMinutes(1));
        Add(AuditActions.DecisionRecorded, Detail(projectId));

        Assert.Null(Of(Service().Read(projectId), "claude-code").LastActivityAt);

        Read(projectId, "project_briefing", "claude-code", TimeSpan.FromDays(13));
        Assert.Equal(Now.AddDays(-13), Of(Service().Read(projectId), "claude-code").LastActivityAt);
    }

    [Fact]
    public void Passando_de_500_eventos_ficam_os_mais_recentes_e_a_limitacao_avisa()
    {
        var projectId = Authorize();
        for (var index = 0; index < 510; index++)
            Read(projectId, "project_briefing", "claude-code", TimeSpan.FromMinutes(index + 1));
        Denied(projectId, "POLICY_DENIED", ago: TimeSpan.FromDays(5));

        var report = Service().Read(projectId);

        Assert.Contains(report.Limitations, text => text.Contains("só os 500 mais recentes", StringComparison.Ordinal));
        Assert.Equal(Now.AddMinutes(-1), Of(report, "claude-code").LastActivityAt);
        Assert.Equal(0, Of(report, "claude-code").Denials.Total);
    }

    [Fact]
    public void Sem_o_estado_do_Harness_nenhuma_IDE_aparece_como_preparada_e_a_limitacao_diz_por_que()
    {
        var projectId = Authorize();
        var service = new IdeDiagnosticsService(Workspace(), new ListAudit(_records), new FakeClock { UtcNow = Now },
            _ => throw new IOException("lock ilegível"), _ => Current);

        var report = service.Read(projectId);

        Assert.All(report.Ides, ide => Assert.False(ide.Configured));
        Assert.Contains(report.Limitations, text => text.Contains("estado dos arquivos do Harness", StringComparison.Ordinal));
    }

    [Fact]
    public void Projeto_nao_autorizado_e_recusado()
    {
        var error = Assert.Throws<EngineException>(() => Service().Read("p-000000000000"));

        Assert.Equal("PROJECT_NOT_AUTHORIZED", error.Code);
    }

    [Fact]
    public void Protocolo_anuncia_o_metodo_e_devolve_o_diagnostico_no_formato_do_contrato()
    {
        var projectId = Authorize();
        Prepare(Catalog.IdeClaudeBootstrap, Catalog.IdeMcpServer, Catalog.HookSession, Catalog.IdeCursorRule, Catalog.IdeCursorMcp, Catalog.HookCursorSession);
        Session(projectId, Older, ago: TimeSpan.FromHours(30));
        Session(projectId, Current, ide: "cursor", ago: TimeSpan.FromHours(5));
        Read(projectId, "project_briefing", "claude-code", TimeSpan.FromHours(2));
        Denied(projectId, "POLICY_DENIED", ago: TimeSpan.FromHours(3));
        Denied(projectId, "PROJECT_NOT_FOUND", ago: TimeSpan.FromHours(4));
        Read(projectId, "list_projects", null);
        var session = new EngineSession("test", workspace: Workspace(), ideDiagnostics: Service());

        var hello = session.Handle("""{"v":1,"kind":"request","id":"1","method":"engine.hello","params":{"protocol":[1],"hostVersion":"t"}}""").Response;
        var response = session.Handle(new JsonObject
        {
            ["v"] = 1, ["kind"] = "request", ["id"] = "2", ["method"] = ProtocolMethods.IdeDiagnostics, ["params"] = new JsonObject { ["projectId"] = projectId }
        }.ToJsonString()).Response;

        Assert.Contains("ide.diagnostics", hello["result"]!["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()));
        var diagnostics = response["result"]!["diagnostics"]!;
        Assert.Equal(projectId, diagnostics["projectId"]!.GetValue<string>());
        Assert.Equal(["claude-code", "cursor", "codex"], diagnostics["ides"]!.AsArray().Select(ide => ide!["id"]!.GetValue<string>()));
        var claude = diagnostics["ides"]![0]!;
        Assert.Equal(["id", "name", "configured", "lastActivityAt", "lastActivity", "lastTool", "lastContextVersion", "contextState", "denials", "divergences", "endOfTurn", "capabilities"],
            claude.AsObject().Select(pair => pair.Key));
        Assert.Equal(["total", "lastAt", "lastCode", "byCode"], claude["denials"]!.AsObject().Select(pair => pair.Key));
        Assert.Equal(["projectId", "contextVersion", "generatedAt", "ides", "other", "limitations"], diagnostics.AsObject().Select(pair => pair.Key));
        Assert.Equal(["activity", "denials"], diagnostics["other"]!.AsObject().Select(pair => pair.Key));
        Assert.Equal(["code", "message"], diagnostics["ides"]![0]!["divergences"]![0]!.AsObject().Select(pair => pair.Key));
        Assert.NotEmpty(claude["capabilities"]!.AsArray());
        Assert.Equal(["capability", "support", "evidence", "note", "surface", "title"],
            claude["capabilities"]![0]!.AsObject().Select(pair => pair.Key));

        var normalized = GoldenFixtures.Normalize(response["result"]!, projectId, Path.GetFileName(_project.Root));
        GoldenFixtures.Check("ide-diagnostics", normalized);
    }

    [Fact]
    public void Protocolo_exige_projectId_e_recusa_projeto_nao_autorizado()
    {
        var session = new EngineSession("test", workspace: Workspace(), ideDiagnostics: Service());

        var missing = session.Handle("""{"v":1,"kind":"request","id":"1","method":"ide.diagnostics","params":{}}""").Response;
        var unknown = session.Handle("""{"v":1,"kind":"request","id":"2","method":"ide.diagnostics","params":{"projectId":"p-000000000000"}}""").Response;

        Assert.NotNull(missing["error"]);
        Assert.Equal("PROJECT_NOT_AUTHORIZED", unknown["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public void O_metodo_nao_e_anunciado_quando_o_servico_nao_foi_montado()
    {
        var session = new EngineSession("test", ide: new IdeConnection(null));

        var hello = session.Handle("""{"v":1,"kind":"request","id":"1","method":"engine.hello","params":{"protocol":[1],"hostVersion":"t"}}""").Response;

        Assert.DoesNotContain("ide.diagnostics", hello["result"]!["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()));
    }

    [Fact]
    public void ide_denied_tem_descricao_propria_na_trilha_do_projeto_e_so_diz_codigo_ferramenta_e_cliente()
    {
        var record = new AuditRecord(1, Now, AuditActions.IdeDenied, Detail("p-1", ("code", "POLICY_DENIED"), ("tool", "aws_ec2_vpcs"), ("client", "claude-code")));

        var entry = Assert.Single(ProjectAuditService.Describe(record, [], []));

        Assert.Equal(AuditCategories.Access, entry.Category);
        Assert.Equal("Pedido da IDE recusado pelo Spock", entry.Title);
        Assert.Equal("Recusa POLICY_DENIED em ferramenta aws_ec2_vpcs. Cliente MCP informado: claude-code.", entry.Detail);

        var hook = new AuditRecord(2, Now, AuditActions.IdeDenied, Detail("p-1", ("code", "PROJECT_NOT_FOUND"), ("hook", "prompt")));
        Assert.Equal("Recusa PROJECT_NOT_FOUND em hook de prompt.", Assert.Single(ProjectAuditService.Describe(hook, [], [])).Detail);
    }
}
