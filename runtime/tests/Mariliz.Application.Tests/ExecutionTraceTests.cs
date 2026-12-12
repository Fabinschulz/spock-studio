using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Audit;
using Mariliz.Application.Boot;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Mcp;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality;
using Mariliz.Application.Registry;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Trace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// INT-10: o trace é uma leitura do que já existe. Estes testes montam a auditoria, o Boot, as entregas de contexto e as revisões que uma sessão
// de IDE deixaria e conferem a ordem, o estado e as lacunas, sem que nada seja gravado.
public sealed class ExecutionTraceTests : IDisposable
{
    private static readonly DateTimeOffset Base = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private const string Cx = "cx-0123456789ab";
    private const string OtherCx = "cx-ba9876543210";
    private const string BootId = "boot-0123456789ab";
    private const string ReviewId = "rev-000000000001";

    private readonly IntegrationHarness _h = new();
    private readonly FileBootStore _boots;
    private readonly FileContextDeliveryStore _deliveries;
    private readonly FileReviewStore _reviews;
    private readonly FileKnowledgeStore _knowledge;

    public ExecutionTraceTests()
    {
        _boots = new FileBootStore(_h.DataDir);
        _deliveries = new FileContextDeliveryStore(_h.DataDir);
        _reviews = new FileReviewStore(_h.DataDir);
        _knowledge = new FileKnowledgeStore(_h.DataDir);
    }

    public void Dispose() => _h.Dispose();

    private void At(double minutes) => _h.Clock.UtcNow = Base.AddMinutes(minutes);

    // Uma linha que o servidor MCP gravaria: com a marca da conexão (INT-01) e o projeto.
    private void Mcp(double minutes, string action, JsonObject detail, string connection = Cx, string client = "claude-code")
    {
        At(minutes);
        detail["projectId"] = _h.ProjectId;
        detail["connectionId"] = connection;
        detail["origin"] = "mcp";
        detail["client"] = client;
        _h.Audit.Record(action, detail);
    }

    // Uma linha de outro processo (hook ou tela): sem a marca da conexão.
    private void Other(double minutes, string action, JsonObject detail)
    {
        At(minutes);
        detail["projectId"] = _h.ProjectId;
        _h.Audit.Record(action, detail);
    }

    private void Tool(double minutes, string tool, long ms = 40, string connection = Cx) =>
        Mcp(minutes, AuditActions.IdeContextRead, new JsonObject { ["tool"] = tool, ["items"] = 3, ["paths"] = new JsonArray("src/Orders/Checkout.cs"), ["files"] = 1, ["durationMs"] = ms }, connection);

    private void Boot(double minutes, string kind = "bugfix", string[]? steps = null, string[]? required = null, string bootId = BootId)
    {
        steps ??= ["context", "tests", "review", "delivery"];
        required ??= ["review"];
        _boots.Save(new BootRecord
        {
            Id = bootId, ProjectId = _h.ProjectId, State = BootStates.Completed, CreatedAt = Base.AddMinutes(minutes) - TimeSpan.FromMilliseconds(310), UpdatedAt = Base.AddMinutes(minutes),
            FinishedAt = Base.AddMinutes(minutes), Request = "Corrigir o frete da rua Secreta 123 com a senha hunter2"
        });
        Mcp(minutes, AuditActions.IdeBoot, new JsonObject
        {
            ["tool"] = "spock_boot", ["mode"] = "request", ["bootId"] = bootId, ["state"] = "completed", ["outcome"] = "handoff",
            ["capabilities"] = new JsonArray(),
            ["brief"] = new JsonObject
            {
                ["capability"] = "agent.task_brief", ["outcome"] = "prepared", ["kind"] = kind, ["risk"] = "medium",
                ["steps"] = new JsonArray(steps.Select(step => (JsonNode)step).ToArray()), ["required"] = new JsonArray(required.Select(step => (JsonNode)step).ToArray())
            }
        });
    }

    private void Review(double minutes, string verdict = ReviewVerdicts.Approved, string id = ReviewId, string connection = Cx)
    {
        var created = Base.AddMinutes(minutes);
        _reviews.Save(new ReviewRecord(ReviewContract.Version, id, _h.ProjectId, "working_tree", "main", null, null, "abc123", created - TimeSpan.FromSeconds(2), created,
            verdict, "Resumo.", new ReviewCounts(1, 1, 0, 0, 0, 0, new Dictionary<string, int>()), [], [], [], [], [], [], [], TreeId: "0123456789abcdef"));
        Mcp(minutes, AuditActions.QualityReviewed, new JsonObject { ["reviewId"] = id, ["mode"] = "working_tree", ["verdict"] = verdict, ["files"] = 1, ["findings"] = 0, ["packagesSent"] = 0 }, connection);
    }

    private void Delivery(double minutes, string decision, string id = ReviewId) =>
        Other(minutes, AuditActions.QualityDeliveryDecided, new JsonObject { ["reviewId"] = id, ["decision"] = decision });

    private ExecutionTraceService Service(IAuditReader? audit = null, bool stores = true) =>
        new(_h.Workspace, _h.Clock, audit ?? _h.Audit, stores ? _boots : null, stores ? _deliveries : null, stores ? _reviews : null, stores ? _knowledge : null);

    private ExecutionTraces Read(double nowMinutes, string? connection = null, int? limit = null)
    {
        At(nowMinutes);
        return Service().Read(_h.ProjectId, connection, limit);
    }

    private ExecutionTrace Single(double nowMinutes) => Assert.Single(Read(nowMinutes).Traces);

    private void Deliver(double minutes, string channel, string? client = null)
    {
        var at = Base.AddMinutes(minutes);
        _deliveries.Append(new ContextDeliveryRecord(ContextDeliveryIds.New(at), at, _h.ProjectId, ContextIntents.Bootstrap, null, new ContextDestination(channel, client),
            ContextConsumer.Ide, "ctx-abc", null, 4000, 1490, "tiktoken", at, false, "0123456789abcdef",
            [new ContextDeliverySource("code", "file", "ref", "0123456789abcdef", "inferred", "current", null)], 0));
    }

    [Fact]
    public void Uma_sessao_completa_lista_boot_contexto_ferramentas_revisao_e_entrega_em_ordem_com_tempos_e_desfechos()
    {
        Other(0, AuditActions.IdeBootstrap, new JsonObject { ["contextVersion"] = "ctx-abc", ["items"] = 13, ["usedTokens"] = 1490 });
        Deliver(0.1, ContextChannels.SessionHook);
        Boot(1);
        Deliver(1.5, ContextChannels.McpTool, "claude-code");
        Tool(2, ContextBootstrapTool.Name, 120);
        Tool(3, ImpactTool.Name, 90);
        Review(10);
        Tool(11, DeliveryCheckTool.Name, 30);
        Delivery(12, "approved");

        var trace = Single(20);

        Assert.Equal(Cx, trace.ConnectionId);
        Assert.Equal("claude-code", trace.Client);
        Assert.Equal("mcp", trace.Origin);
        Assert.Equal(new TraceTask("bugfix", "medium"), trace.Task);
        Assert.Equal(
            [("hook", "session"), ("context", "ide.hook"), ("boot", "request"), ("context", "ide.mcp"), ("tool", ContextBootstrapTool.Name), ("tool", ImpactTool.Name),
             ("review", "working_tree"), ("tool", DeliveryCheckTool.Name), ("decision", "delivery_approved")],
            trace.Steps.Select(step => (step.Kind, step.Name)));
        Assert.Equal(TraceStates.Delivered, trace.State);
        Assert.Empty(trace.Gaps);

        var boot = trace.Steps.Single(step => step.Kind == "boot");
        Assert.Equal(("handoff", 310L, BootId, "exact"), (boot.Outcome, boot.Ms, boot.Ref, boot.Link));
        var context = trace.Steps.Single(step => step is { Kind: "tool", Name: ContextBootstrapTool.Name });
        Assert.Equal((120L, 3), (context.Ms, context.Items));
        var review = trace.Steps.Single(step => step.Kind == "review");
        Assert.Equal((ReviewVerdicts.Approved, 2000L, ReviewId, "0123456789abcdef"), (review.Outcome, review.Ms, review.Ref, review.Tree));
        var delivery = trace.Steps.Single(step => step is { Kind: "context", Name: "ide.mcp" });
        Assert.Equal(("composed", 1, 1490, "ctx-abc", "window"), (delivery.Outcome, delivery.Items, delivery.Tokens, delivery.Version, delivery.Link));
        Assert.All(trace.Steps.Where(step => step.Kind is "hook" or "context"), step => Assert.Equal("window", step.Link));
        Assert.Equal(["context", "review", "delivery"], trace.Plan!.Done);
    }

    [Fact]
    public void Revisao_nao_rodada_aparece_como_lacuna_e_a_tarefa_segue_aberta()
    {
        Boot(1);
        Tool(2, ContextBootstrapTool.Name);

        var trace = Single(10);

        Assert.Equal(["required_step_not_seen:review"], trace.Gaps);
        Assert.Equal(TraceStates.Open, trace.State);
        Assert.Equal(["context"], trace.Plan!.Done);
    }

    [Fact]
    public void Alteracao_lida_sem_revisao_depois_vira_implementando_e_a_revisao_fecha_a_lacuna()
    {
        Boot(1);
        Tool(2, GitChangesTool.Name);

        var open = Single(5);
        Assert.Equal(TraceStates.Implementing, open.State);
        Assert.Contains("review_not_run_after_changes", open.Gaps);
        Assert.Contains("required_step_not_seen:review", open.Gaps);

        Review(6);
        var reviewed = Single(7);
        Assert.Equal(TraceStates.Verifying, reviewed.State);
        Assert.Empty(reviewed.Gaps);

        Tool(8, GitChangesTool.Name);
        Assert.Contains("review_not_run_after_changes", Single(9).Gaps);
        Assert.Equal(TraceStates.Implementing, Single(9).State);
    }

    [Fact]
    public void Revisao_reprovada_fica_em_verificacao_com_lacuna_e_um_pedido_de_correcao_volta_a_implementando()
    {
        Review(5, ReviewVerdicts.Rejected);

        var rejected = Single(6);
        Assert.Equal(TraceStates.Verifying, rejected.State);
        Assert.Equal(["last_review_rejected"], rejected.Gaps);

        Other(7, AuditActions.QualityFindingDecided, new JsonObject { ["reviewId"] = ReviewId, ["ruleId"] = "QR-SEC-001", ["decision"] = "fix_requested" });
        var asked = Single(8);
        Assert.Equal(TraceStates.Implementing, asked.State);
        Assert.Equal(["fix_requested_not_rechecked"], asked.Gaps);

        Review(9, ReviewVerdicts.Approved, "rev-000000000002");
        Assert.Equal(TraceStates.Verifying, Single(10).State);
    }

    [Fact]
    public void A_entrega_aprovada_da_revisao_antiga_nao_vale_para_uma_revisao_nova()
    {
        Review(5);
        Delivery(6, "approved");
        Assert.Equal(TraceStates.Delivered, Single(7).State);

        Review(8, ReviewVerdicts.Approved, "rev-000000000002");
        Assert.Equal(TraceStates.Verifying, Single(9).State);
    }

    [Fact]
    public void Entrega_recusada_nao_conta_como_entregue()
    {
        Review(5);
        Delivery(6, "rejected");

        Assert.Equal(TraceStates.Verifying, Single(7).State);
    }

    [Fact]
    public void Decisao_de_revisao_de_outra_sessao_nao_entra_neste_trace()
    {
        Review(5);
        Delivery(6, "approved", "rev-0000000000ff");

        var trace = Single(7);

        Assert.Equal(TraceStates.Verifying, trace.State);
        Assert.DoesNotContain(trace.Steps, step => step.Kind == "decision");
    }

    [Fact]
    public void Parada_ha_mais_de_um_dia_com_pendencia_vira_abandonada()
    {
        Boot(1);
        Tool(2, ContextBootstrapTool.Name);

        Assert.Equal(TraceStates.Open, Single(10).State);
        Assert.Equal(TraceStates.Abandoned, Single(2 + 25 * 60).State);
    }

    [Fact]
    public void Investigacao_parada_ha_mais_de_um_dia_sem_pendencia_vira_encerrada()
    {
        Boot(1, "investigation", ["context"], ["context"]);
        Tool(2, ContextBootstrapTool.Name);

        var trace = Single(2 + 25 * 60);

        Assert.Equal(TraceStates.Closed, trace.State);
        Assert.Empty(trace.Gaps);
    }

    [Fact]
    public void Entregue_continua_entregue_depois_de_um_dia()
    {
        Review(5);
        Delivery(6, "approved");

        Assert.Equal(TraceStates.Delivered, Single(6 + 48 * 60).State);
    }

    [Fact]
    public void Sessoes_diferentes_viram_traces_diferentes_filtra_por_conexao_e_avisa_quando_as_janelas_se_cruzam()
    {
        Tool(1, ContextBootstrapTool.Name);
        Tool(2, ContextBootstrapTool.Name, connection: OtherCx);
        Tool(30, ImpactTool.Name);

        var all = Read(40);
        Assert.Equal([Cx, OtherCx], all.Traces.Select(trace => trace.ConnectionId));
        var first = all.Traces.Single(trace => trace.ConnectionId == Cx);
        Assert.Equal(2, first.Steps.Count);
        Assert.Contains("overlapping_connections", first.Gaps);

        var only = Read(40, OtherCx);
        Assert.Equal(OtherCx, Assert.Single(only.Traces).ConnectionId);
        Assert.Empty(Read(40, "cx-ffffffffffff").Traces);
    }

    [Fact]
    public void Sessao_sozinha_nao_tem_aviso_de_janela()
    {
        Tool(1, ContextBootstrapTool.Name);

        Assert.DoesNotContain("overlapping_connections", Single(5).Gaps);
    }

    [Fact]
    public void Linhas_sem_conexao_ou_de_outro_projeto_nao_viram_trace()
    {
        Other(1, AuditActions.IdeContextRead, new JsonObject { ["tool"] = "search_project" });
        _h.Audit.Record(AuditActions.IdeContextRead, new JsonObject { ["projectId"] = _h.OtherProjectId, ["tool"] = "search_project", ["connectionId"] = Cx, ["origin"] = "mcp" });
        Mcp(2, AuditActions.IdeContextRead, new JsonObject { ["tool"] = "list_projects" }, "cx-nao-e-hex");

        Assert.Empty(Read(5).Traces);
    }

    [Fact]
    public void O_filtro_de_conexao_fora_do_formato_e_recusado_com_codigo_estavel()
    {
        var error = Assert.Throws<EngineException>(() => Service().Read(_h.ProjectId, "../../etc/passwd", null));
        Assert.Equal("TRACE_CONNECTION_INVALID", error.Code);
        Assert.Throws<EngineException>(() => Service().Read("p-inexistente0", null, null));
    }

    [Fact]
    public void O_limite_corta_do_mais_recente_para_o_mais_antigo()
    {
        for (var i = 0; i < 5; i++) Tool(i * 10, ContextBootstrapTool.Name, connection: $"cx-00000000000{i}");

        var page = Read(100, null, 2);

        Assert.Equal(["cx-000000000004", "cx-000000000003"], page.Traces.Select(trace => trace.ConnectionId));
    }

    [Fact]
    public void Registro_podado_do_boot_vira_lacuna_sem_derrubar_o_trace()
    {
        Boot(1);
        Assert.True(_boots.Delete(_h.ProjectId, BootId));
        Tool(2, ContextBootstrapTool.Name);
        Review(3);

        var trace = Single(5);

        Assert.Equal(["boot_record_not_found"], trace.Gaps);
        Assert.Null(trace.Steps.Single(step => step.Kind == "boot").Ms);
        Assert.Equal(TraceStates.Verifying, trace.State);
    }

    [Fact]
    public void Fonte_que_falha_aparece_como_indisponivel_e_as_outras_seguem()
    {
        Tool(1, ContextBootstrapTool.Name);
        At(5);

        var broken = Service(new BrokenAudit()).Read(_h.ProjectId, null, null);
        Assert.Empty(broken.Traces);
        Assert.Contains(broken.Sources, source => source is { Kind: "audit", Available: false });
        Assert.Contains(broken.Sources, source => source is { Kind: "boot", Available: true });

        var noStores = Service(stores: false).Read(_h.ProjectId, null, null);
        Assert.Single(noStores.Traces);
        Assert.DoesNotContain(noStores.Sources, source => source.Kind is "context" or "review" or "boot");
    }

    [Fact]
    public void A_projecao_so_le_e_nao_grava_nada()
    {
        Boot(1);
        Tool(2, ContextBootstrapTool.Name);
        Review(3);
        var before = (_h.Audit.ReadAll().Count, Directory.GetFiles(_h.DataDir, "*", SearchOption.AllDirectories).Length);

        Read(10);
        Read(10, Cx);

        Assert.Equal(before, (_h.Audit.ReadAll().Count, Directory.GetFiles(_h.DataDir, "*", SearchOption.AllDirectories).Length));
    }

    [Fact]
    public void O_trace_nao_leva_pedido_caminho_cliente_hostil_nem_segredo()
    {
        Boot(1);
        Mcp(2, AuditActions.IdeContextRead, new JsonObject
        {
            ["tool"] = "search_project", ["items"] = 1, ["paths"] = new JsonArray("C:\\Users\\fulano\\projeto\\segredo.cs", "src/Orders/Checkout.cs"), ["files"] = 2,
            ["focus"] = "token=ghp_abcdefghijklmnopqrstuvwxyz0123456789", ["intent"] = "development"
        }, client: "claude-code");
        Mcp(3, AuditActions.IdeContextRead, new JsonObject { ["tool"] = "C:\\Users\\fulano\\x.exe", ["outcome"] = "ok; DROP TABLE" }, client: "evil/client\\..\\name");
        Mcp(4, AuditActions.IdeDenied, new JsonObject { ["code"] = "POLICY_DENIED", ["tool"] = "aws_ec2_vpcs" });
        Review(5);

        var text = JsonSerializer.Serialize(Read(10), IntegrationJson.Options);

        foreach (var forbidden in new[] { "hunter2", "rua Secreta", "Corrigir o frete", "fulano", "ghp_", "Checkout.cs", "src/Orders", "DROP TABLE", "evil", "paths", "focus" })
            Assert.DoesNotContain(forbidden, text);
        Assert.DoesNotContain("\u2014", text);
        Assert.DoesNotMatch(new Regex(@"[A-Za-z]:[\\/]"), text);
        var trace = JsonNode.Parse(text)!["traces"]![0]!;
        Assert.Equal("claude-code", trace["client"]!.GetValue<string>());
        Assert.Contains(trace["steps"]!.AsArray(), step => step!["name"]!.GetValue<string>() == "unknown");
    }

    [Fact]
    public void A_leitura_atravessa_os_arquivos_de_auditoria_que_a_rotacao_deixou()
    {
        var clock = new FakeClock { UtcNow = Base };
        var log = new FileAuditLog(_h.DataDir, clock, new AuditRotationPolicy(MaxBytes: 1_000, KeepFiles: 100));
        var connection = new McpConnection();
        connection.Remember("claude-code");
        var stamped = new ConnectionAuditLog(log, connection);
        for (var i = 0; i < 40; i++)
        {
            clock.UtcNow = Base.AddSeconds(i);
            stamped.Record(AuditActions.IdeContextRead, new JsonObject { ["projectId"] = _h.ProjectId, ["tool"] = ContextBootstrapTool.Name, ["items"] = i, ["durationMs"] = 5 });
        }
        Assert.NotEmpty(Directory.GetFiles(_h.DataDir, "audit.*.ndjson"));

        clock.UtcNow = Base.AddMinutes(5);
        var trace = Assert.Single(new ExecutionTraceService(_h.Workspace, clock, log).Read(_h.ProjectId, connection.Id, null).Traces);

        Assert.Equal(40, trace.Steps.Count);
        Assert.Equal(Enumerable.Range(0, 40), trace.Steps.Select(step => step.Items!.Value));
        Assert.Equal("claude-code", trace.Client);
    }

    [Fact]
    public void O_metodo_do_protocolo_responde_e_recusa_o_que_nao_entende()
    {
        Boot(1);
        Review(3);
        At(10);
        var session = new EngineSession("test", traces: Service());

        JsonObject Call(JsonObject parameters) =>
            session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = "timeline.traces", ["params"] = parameters }.ToJsonString()).Response;

        var ok = Call(new JsonObject { ["projectId"] = _h.ProjectId });
        Assert.Equal("spock.trace.v1", ok["result"]!["schema"]!.GetValue<string>());
        Assert.Equal(Cx, ok["result"]!["traces"]![0]!["connectionId"]!.GetValue<string>());
        Assert.Equal("TRACE_CONNECTION_INVALID", Call(new JsonObject { ["projectId"] = _h.ProjectId, ["connectionId"] = "x" })["error"]!["code"]!.GetValue<string>());
        Assert.Equal(ProtocolErrorCodes.InvalidParams, Call(new JsonObject())["error"]!["code"]!.GetValue<string>());
        Assert.Equal("PROJECT_NOT_AUTHORIZED", Call(new JsonObject { ["projectId"] = "p-000000000999" })["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public void Fixture_de_contrato_do_trace()
    {
        Other(0, AuditActions.IdeBootstrap, new JsonObject { ["contextVersion"] = "ctx-abc", ["items"] = 13, ["usedTokens"] = 1490 });
        Boot(1);
        Deliver(1.5, ContextChannels.McpTool, "claude-code");
        Tool(2, ContextBootstrapTool.Name, 120);
        Tool(3, GitChangesTool.Name, 30);
        Review(10, ReviewVerdicts.Rejected);
        Other(11, AuditActions.QualityFindingDecided, new JsonObject { ["reviewId"] = ReviewId, ["ruleId"] = "QR-SEC-001", ["decision"] = "fix_requested" });
        Review(15, ReviewVerdicts.Approved, "rev-000000000002");
        Tool(16, DeliveryCheckTool.Name, 30);
        Delivery(17, "approved", "rev-000000000002");
        Tool(5, ContextBootstrapTool.Name, 20, OtherCx);
        // INT-13: uma sugestão da sessão Cx, aprovada pela pessoa no minuto 18, que voltou como evidência numa entrega depois da sessão.
        Mcp(12, AuditActions.KnowledgeProposed, new JsonObject { ["entryId"] = "kn-000000000001", ["kind"] = "known-problem", ["source"] = "ide", ["conflicts"] = 0 });
        _knowledge.Save(new KnowledgeEntry("kn-000000000001", _h.ProjectId, KnowledgeKinds.KnownProblem, "Titulo", "Texto", KnowledgeStates.Valid, ContextClassifications.Approved,
            [], null, null, [], new KnowledgeOrigin(KnowledgeProposeTool.IdeSource, null, "claude-code"), Base.AddMinutes(12), Base.AddMinutes(18), Base.AddMinutes(18), null, false));
        var later = Base.AddMinutes(25);
        _deliveries.Append(new ContextDeliveryRecord(ContextDeliveryIds.New(later), later, _h.ProjectId, ContextIntents.Bootstrap, null, new ContextDestination(ContextChannels.McpTool, "claude-code"),
            ContextConsumer.Ide, "ctx-abc", null, 4000, 1490, "tiktoken", later, false, "0123456789abcdef",
            [new ContextDeliverySource("knowledge", "knowledge", "kn-000000000001", "0123456789abcdef", ContextClassifications.Approved, "fresh", null)], 0));

        var text = JsonSerializer.Serialize(Read(30), IntegrationJson.Options).Replace(_h.ProjectId, "p-000000000001");
        // O sufixo do id da entrega é aleatório; o resto do id é a hora.
        text = Regex.Replace(text, @"(ctxd-\d{8}T\d{9}Z)-[0-9a-f]{8}", "$1-00000000");
        var pretty = JsonNode.Parse(text)!.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).ReplaceLineEndings("\n");

        var path = ContractFiles.Path_("fixtures", "timeline", "traces.json");
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, pretty + "\n");
            return;
        }

        Assert.True(pretty == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            "traces: a resposta mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1 e ajuste o Zod da interface.");
    }

    private sealed class BrokenAudit : IAuditReader
    {
        public IReadOnlyList<AuditRecord> ReadAll() => throw new IOException("disco recusou");
    }
}
