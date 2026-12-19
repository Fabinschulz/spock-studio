using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Boot;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Permissions;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Permissions;

namespace Mariliz.Application.Tests;

public class PermissionRuleProtocolTests
{
    private static JsonObject Intent() => new()
    {
        ["id"] = "act-decisao-impacto", ["intent"] = ActionGovernance.RecordDecision, ["evidence"] = new JsonArray(ProposingRuntime.Chunk)
    };

    private sealed class Rig : IDisposable
    {
        public TempProject Project { get; } = TempProject.Dotnet();
        public TempProject Other { get; } = TempProject.Dotnet();
        public FileRunStore Store { get; }
        public WorkspaceAuthorizer Authorizer { get; } = new(new LocalWorkspaceFileSystem());
        public string ProjectId { get; }
        public string OtherId { get; }
        public MemoryAudit Audit { get; } = new();
        public FilePermissionRuleStore Rules { get; }

        public Rig()
        {
            Store = new FileRunStore(Project.DataDir);
            ProjectId = Authorizer.Authorize(Project.Root).Project!.ProjectId;
            OtherId = Authorizer.Authorize(Other.Root).Project!.ProjectId;
            Rules = new FilePermissionRuleStore(Project.DataDir, Audit);
        }

        public (WorkflowService Service, EngineSession Session) NewEngine(ProposingRuntime runtime, bool withReader = true, IAuditReader? reader = null)
        {
            var service = new WorkflowService(Authorizer, runtime, new RunTracker(), new SystemClock(), Store, WorkflowContextBuilder.WithoutProject,
                actions: new ProjectActionExecutor(Authorizer, new TestFilesFactory()), rules: Rules, audit: Audit);
            var permissions = new PermissionRuleService(Authorizer, Rules, new SystemClock(), service, Audit, withReader ? reader ?? Audit : null);
            return (service, new EngineSession("test", workspace: Authorizer, workflows: service, permissions: permissions));
        }

        public void Dispose()
        {
            Project.Dispose();
            Other.Dispose();
        }
    }

    private static JsonObject Call(EngineSession session, string method, JsonObject p) =>
        session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "r1", ["method"] = method, ["params"] = p }.ToJsonString()).Response;

    private static string ErrorCode(JsonObject response) => response["error"]?["code"]?.GetValue<string>() ?? "";

    private static JsonObject Add(EngineSession session, string projectId, string runId, string approvalId, string kind = "file.write") =>
        Call(session, ProtocolMethods.PermissionRuleAdd, new JsonObject { ["projectId"] = projectId, ["runId"] = runId, ["approvalId"] = approvalId, ["kind"] = kind });

    private static async Task<(RunHandle Run, string ApprovalId)> PauseAsync(WorkflowService service, string projectId)
    {
        var run = await service.StartAsync(projectId, new JsonObject { ["goal"] = "avaliar o módulo", ["impact"] = true, ["requiresApproval"] = true }, CancellationToken.None);
        for (var i = 0; i < 200 && !run.Snapshot()["events"]!.AsArray().Any(evt => evt!["type"]!.GetValue<string>() == "approval.required"); i++) await Task.Delay(25);
        var data = run.Snapshot()["events"]!.AsArray().Single(evt => evt!["type"]!.GetValue<string>() == "approval.required")!["data"]!;
        return (run, data["approvalId"]!.GetValue<string>());
    }

    [Fact]
    public async Task Da_aprovacao_aberta_nasce_a_regra_e_a_proxima_pausa_do_projeto_aprova_sozinha()
    {
        using var rig = new Rig();
        var (service, session) = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));
        var (first, approvalId) = await PauseAsync(service, rig.ProjectId);

        var added = Add(session, rig.ProjectId, first.RunId, approvalId);

        var rule = added["result"]!["rule"]!.AsObject();
        Assert.Equal(["createdAt", "id", "kind", "scope"], rule.Select(pair => pair.Key).Order(StringComparer.Ordinal));
        Assert.Equal(("file.write", "decision-record"), (rule["kind"]!.GetValue<string>(), rule["scope"]!.GetValue<string>()));
        Assert.StartsWith("rul-", rule["id"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains(rig.Audit.Entries, entry => entry.Action == AuditActions.PermissionRuleCreated && entry.Detail.Contains(first.RunId, StringComparison.Ordinal));

        // A aprovação que originou a regra segue manual; a pessoa a decide como sempre.
        await (await service.ResumeAsync(rig.ProjectId, first.RunId, new ResumeDecision(approvalId, ["act-decisao-impacto"]))).Completion!;
        var second = await service.StartAsync(rig.ProjectId, new JsonObject { ["goal"] = "outra avaliação", ["impact"] = true, ["requiresApproval"] = true }, CancellationToken.None);
        await second.Completion!;

        Assert.DoesNotContain("approval.required", second.Snapshot()["events"]!.AsArray().Select(evt => evt!["type"]!.GetValue<string>()));
        Assert.Equal(ApprovalOrigins.Rule, rig.Store.LoadJournal(rig.ProjectId, second.RunId)!.Actions.Single().ApprovedBy);
    }

    [Fact]
    public async Task Adicionar_de_novo_o_mesmo_tipo_devolve_a_mesma_regra_sem_nova_auditoria()
    {
        using var rig = new Rig();
        var (service, session) = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));
        var (run, approvalId) = await PauseAsync(service, rig.ProjectId);

        var first = Add(session, rig.ProjectId, run.RunId, approvalId)["result"]!["rule"]!["id"]!.GetValue<string>();
        var again = Add(session, rig.ProjectId, run.RunId, approvalId)["result"]!["rule"]!["id"]!.GetValue<string>();

        Assert.Equal(first, again);
        Assert.Single(rig.Audit.Entries, entry => entry.Action == AuditActions.PermissionRuleCreated);
        var listed = Call(session, ProtocolMethods.PermissionRuleList, new JsonObject { ["projectId"] = rig.ProjectId })["result"]!["rules"]!.AsArray();
        Assert.Equal(first, Assert.Single(listed)!["id"]!.GetValue<string>());
    }

    [Fact]
    public async Task Sem_uma_pausa_real_daquela_execucao_e_daquele_projeto_nao_nasce_regra()
    {
        using var rig = new Rig();
        var (service, session) = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));
        var (run, approvalId) = await PauseAsync(service, rig.ProjectId);

        var wrongApproval = Add(session, rig.ProjectId, run.RunId, "apr-ffffffffffff");
        var wrongRun = Add(session, rig.ProjectId, "run-ffffffffffff", approvalId);
        var wrongProject = Add(session, rig.OtherId, run.RunId, approvalId);

        Assert.Equal(PermissionRuleService.ApprovalNotPending, ErrorCode(wrongApproval));
        Assert.Equal(PermissionRuleService.ApprovalNotPending, ErrorCode(wrongRun));
        Assert.Equal(PermissionRuleService.ApprovalNotPending, ErrorCode(wrongProject));
        Assert.Empty(rig.Rules.List(rig.ProjectId));
        Assert.Empty(rig.Rules.List(rig.OtherId));

        // Decidida a pausa, ela deixa de existir: a mesma aprovação já não serve.
        await (await service.ResumeAsync(rig.ProjectId, run.RunId)).Completion!;
        Assert.Equal(PermissionRuleService.ApprovalNotPending, ErrorCode(Add(session, rig.ProjectId, run.RunId, approvalId)));
        Assert.Empty(rig.Rules.List(rig.ProjectId));
    }

    [Fact]
    public async Task Pausa_sem_acao_do_tipo_nao_da_origem_a_regra()
    {
        using var rig = new Rig();
        var (service, session) = rig.NewEngine(new ProposingRuntime(_ => []));
        var (run, approvalId) = await PauseAsync(service, rig.ProjectId);

        Assert.Equal(PermissionRuleService.ApprovalNotPending, ErrorCode(Add(session, rig.ProjectId, run.RunId, approvalId)));
        Assert.Empty(rig.Rules.List(rig.ProjectId));
    }

    [Theory]
    [InlineData("command.run")]
    [InlineData("dependency.install")]
    [InlineData("config.change")]
    [InlineData("migration.run")]
    [InlineData("external.write")]
    [InlineData("file.delete")]
    [InlineData("*")]
    public async Task Tipo_fora_da_lista_do_codigo_e_recusado_mesmo_com_uma_pausa_aberta(string kind)
    {
        using var rig = new Rig();
        var (service, session) = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));
        var (run, approvalId) = await PauseAsync(service, rig.ProjectId);

        Assert.Equal(ProtocolErrorCodes.InvalidParams, ErrorCode(Add(session, rig.ProjectId, run.RunId, approvalId, kind)));
        Assert.Empty(rig.Rules.List(rig.ProjectId));
    }

    [Fact]
    public async Task Projeto_nao_autorizado_nao_lista_nao_cria_nem_revoga()
    {
        using var rig = new Rig();
        var (service, session) = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));
        var (run, approvalId) = await PauseAsync(service, rig.ProjectId);
        const string stranger = "p-ffffffffffff";

        Assert.Equal("PROJECT_NOT_AUTHORIZED", ErrorCode(Call(session, ProtocolMethods.PermissionRuleList, new JsonObject { ["projectId"] = stranger })));
        Assert.Equal("PROJECT_NOT_AUTHORIZED", ErrorCode(Add(session, stranger, run.RunId, approvalId)));
        Assert.Equal("PROJECT_NOT_AUTHORIZED", ErrorCode(Call(session, ProtocolMethods.PermissionRuleRevoke,
            new JsonObject { ["projectId"] = stranger, ["ruleId"] = "rul-000000000001" })));
        Assert.Empty(rig.Audit.Entries);
    }

    [Fact]
    public void Parametros_fora_do_formato_sao_recusados_antes_de_tocar_o_diario_ou_o_disco()
    {
        using var rig = new Rig();
        var (_, session) = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));

        Assert.Equal(ProtocolErrorCodes.InvalidParams, ErrorCode(Add(session, rig.ProjectId, "../outra", "apr-0123456789ab")));
        Assert.Equal(ProtocolErrorCodes.InvalidParams, ErrorCode(Add(session, rig.ProjectId, "run-0123456789ab", "qualquer")));
        Assert.Equal(ProtocolErrorCodes.InvalidParams, ErrorCode(Call(session, ProtocolMethods.PermissionRuleAdd, new JsonObject { ["projectId"] = rig.ProjectId })));
        Assert.Equal(ProtocolErrorCodes.InvalidParams, ErrorCode(Call(session, ProtocolMethods.PermissionRuleRevoke, new JsonObject { ["projectId"] = rig.ProjectId, ["ruleId"] = "rul-1" })));
        Assert.Equal(ProtocolErrorCodes.InvalidParams, ErrorCode(Call(session, ProtocolMethods.PermissionRuleList, new JsonObject())));
    }

    [Fact]
    public async Task Revogar_tira_a_regra_da_lista_audita_e_as_proximas_pausas_voltam_a_ser_manuais()
    {
        using var rig = new Rig();
        var (service, session) = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));
        var (first, approvalId) = await PauseAsync(service, rig.ProjectId);
        var ruleId = Add(session, rig.ProjectId, first.RunId, approvalId)["result"]!["rule"]!["id"]!.GetValue<string>();
        await (await service.ResumeAsync(rig.ProjectId, first.RunId)).Completion!;

        var revoked = Call(session, ProtocolMethods.PermissionRuleRevoke, new JsonObject { ["projectId"] = rig.ProjectId, ["ruleId"] = ruleId });

        Assert.True(revoked["result"]!["revoked"]!.GetValue<bool>());
        Assert.Empty(Call(session, ProtocolMethods.PermissionRuleList, new JsonObject { ["projectId"] = rig.ProjectId })["result"]!["rules"]!.AsArray());
        Assert.Contains(rig.Audit.Entries, entry => entry.Action == AuditActions.PermissionRuleRevoked && entry.Detail.Contains(ruleId, StringComparison.Ordinal));
        var (second, _) = await PauseAsync(service, rig.ProjectId);
        Assert.Equal(RunStates.AwaitingApproval, second.State);
    }

    [Fact]
    public async Task Revogar_regra_inexistente_ja_revogada_ou_de_outro_projeto_e_erro_de_parametro()
    {
        using var rig = new Rig();
        var (service, session) = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));
        var (run, approvalId) = await PauseAsync(service, rig.ProjectId);
        var ruleId = Add(session, rig.ProjectId, run.RunId, approvalId)["result"]!["rule"]!["id"]!.GetValue<string>();

        JsonObject Revoke(string project, string rule) => Call(session, ProtocolMethods.PermissionRuleRevoke, new JsonObject { ["projectId"] = project, ["ruleId"] = rule });

        Assert.Equal(ProtocolErrorCodes.InvalidParams, ErrorCode(Revoke(rig.ProjectId, "rul-ffffffffffff")));
        Assert.Equal(ProtocolErrorCodes.InvalidParams, ErrorCode(Revoke(rig.OtherId, ruleId)));
        Assert.True(Revoke(rig.ProjectId, ruleId)["result"]!["revoked"]!.GetValue<bool>());
        Assert.Equal(ProtocolErrorCodes.InvalidParams, ErrorCode(Revoke(rig.ProjectId, ruleId)));
    }

    [Fact]
    public async Task A_lista_so_traz_as_ativas_e_ignora_linha_editada_com_outro_tipo()
    {
        using var rig = new Rig();
        var (service, session) = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));
        var (run, approvalId) = await PauseAsync(service, rig.ProjectId);
        Add(session, rig.ProjectId, run.RunId, approvalId);
        rig.Rules.Activate(new PermissionRule("rul-0000000000aa", rig.ProjectId, "command.run", "decision-record", PermissionPolicy.CurrentVersion, DateTimeOffset.UtcNow, null));

        var rules = Call(session, ProtocolMethods.PermissionRuleList, new JsonObject { ["projectId"] = rig.ProjectId })["result"]!["rules"]!.AsArray();

        Assert.Equal("file.write", Assert.Single(rules)!["kind"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_pausa_que_o_diario_guardou_antes_de_uma_queda_tambem_pode_dar_origem_a_regra_ate_alguem_decidir()
    {
        using var rig = new Rig();
        var (first, _) = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));
        var (run, approvalId) = await PauseAsync(first, rig.ProjectId);

        var (restarted, session) = rig.NewEngine(new ProposingRuntime(_ => []));
        Assert.Equal("file.write", Add(session, rig.ProjectId, run.RunId, approvalId)["result"]!["rule"]!["kind"]!.GetValue<string>());

        await (await restarted.ResumeAsync(rig.ProjectId, run.RunId)).Completion!;
        Assert.Equal(PermissionRuleService.ApprovalNotPending, ErrorCode(Add(session, rig.ProjectId, run.RunId, approvalId)));
    }

    [Fact]
    public async Task Diario_adulterado_nao_serve_de_origem_para_a_regra()
    {
        using var rig = new Rig();
        var (first, _) = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));
        var (run, approvalId) = await PauseAsync(first, rig.ProjectId);
        var tampered = rig.Store.LoadJournal(rig.ProjectId, run.RunId)!;
        tampered.Actions[0].Target = ".spock/decisions/ex-ffffffffffff-impacto.md";
        rig.Store.SaveJournal(tampered);

        var (_, session) = rig.NewEngine(new ProposingRuntime(_ => []));

        Assert.Equal(PermissionRuleService.ApprovalNotPending, ErrorCode(Add(session, rig.ProjectId, run.RunId, approvalId)));
        Assert.Empty(rig.Rules.List(rig.ProjectId));
    }

    private static JsonObject List(EngineSession session, string projectId) =>
        Call(session, ProtocolMethods.PermissionRuleList, new JsonObject { ["projectId"] = projectId })["result"]!.AsObject();

    private sealed class BrokenReader : IAuditReader
    {
        public IReadOnlyList<AuditRecord> ReadAll() => throw new IOException("disco recusou");
    }

    [Fact]
    public async Task A_lista_traz_quantas_vezes_cada_regra_ativa_foi_usada_so_neste_projeto()
    {
        using var rig = new Rig();
        var (service, session) = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));
        var (first, approvalId) = await PauseAsync(service, rig.ProjectId);
        var ruleId = Add(session, rig.ProjectId, first.RunId, approvalId)["result"]!["rule"]!["id"]!.GetValue<string>();
        await (await service.ResumeAsync(rig.ProjectId, first.RunId, new ResumeDecision(approvalId, ["act-decisao-impacto"]))).Completion!;
        Assert.Equal(0, List(session, rig.ProjectId)["rules"]![0]!["uses"]!["approvals"]!.GetValue<int>());

        var second = await service.StartAsync(rig.ProjectId, new JsonObject { ["goal"] = "outra avaliação", ["impact"] = true, ["requiresApproval"] = true }, CancellationToken.None);
        await second.Completion!;
        // Um projeto vizinho com a mesma regra (o id é igual de propósito) e uma linha de outra ação não entram na conta.
        rig.Audit.Record(AuditActions.PermissionRuleUsed, new JsonObject
        {
            ["projectId"] = rig.OtherId, ["runId"] = "run-ffffffffffff", ["ruleId"] = ruleId, ["actionIds"] = new JsonArray("act-x", "act-y")
        });
        rig.Audit.Record(AuditActions.PermissionRuleCreated, new JsonObject { ["projectId"] = rig.ProjectId, ["ruleId"] = ruleId });

        var listed = List(session, rig.ProjectId);

        var uses = Assert.Single(listed["rules"]!.AsArray())!["uses"]!.AsObject();
        Assert.Equal((1, 1, 0), (uses["approvals"]!.GetValue<int>(), uses["actions"]!.GetValue<int>(), uses["skipped"]!.GetValue<int>()));
        Assert.True(DateTimeOffset.TryParse(uses["lastUsedAt"]!.GetValue<string>(), out _));
        Assert.True(listed["usesComplete"]!.GetValue<bool>());
        Assert.NotNull(listed["usesSince"]);
    }

    [Fact]
    public async Task Regra_ainda_nao_usada_traz_zero_e_sem_data_de_ultimo_uso()
    {
        using var rig = new Rig();
        var (service, session) = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));
        var (run, approvalId) = await PauseAsync(service, rig.ProjectId);
        Add(session, rig.ProjectId, run.RunId, approvalId);

        var uses = List(session, rig.ProjectId)["rules"]![0]!["uses"]!.AsObject();

        Assert.Equal((0, 0, 0), (uses["approvals"]!.GetValue<int>(), uses["actions"]!.GetValue<int>(), uses["skipped"]!.GetValue<int>()));
        Assert.Null(uses["lastUsedAt"]);
    }

    [Fact]
    public async Task Sem_leitor_de_auditoria_ou_com_a_leitura_falhando_a_lista_segue_e_o_uso_fica_sem_dado()
    {
        using var rig = new Rig();
        var (service, session) = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));
        var (run, approvalId) = await PauseAsync(service, rig.ProjectId);
        Add(session, rig.ProjectId, run.RunId, approvalId);

        var withoutReader = rig.NewEngine(new ProposingRuntime(_ => []), withReader: false).Session;
        var brokenReader = rig.NewEngine(new ProposingRuntime(_ => []), reader: new BrokenReader()).Session;

        foreach (var other in new[] { withoutReader, brokenReader })
        {
            var listed = List(other, rig.ProjectId);

            var rule = Assert.Single(listed["rules"]!.AsArray())!.AsObject();
            Assert.Equal("file.write", rule["kind"]!.GetValue<string>());
            Assert.True(rule.ContainsKey("uses"));
            Assert.Null(rule["uses"]);
            Assert.Null(listed["usesSince"]);
            Assert.True(listed["usesComplete"]!.GetValue<bool>());
        }
    }

    [Fact]
    public async Task Regra_revogada_sai_da_lista_mesmo_com_usos_na_auditoria()
    {
        using var rig = new Rig();
        var (service, session) = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));
        var (run, approvalId) = await PauseAsync(service, rig.ProjectId);
        var ruleId = Add(session, rig.ProjectId, run.RunId, approvalId)["result"]!["rule"]!["id"]!.GetValue<string>();
        rig.Audit.Record(AuditActions.PermissionRuleUsed, new JsonObject
        {
            ["projectId"] = rig.ProjectId, ["runId"] = "run-ffffffffffff", ["ruleId"] = ruleId, ["actionIds"] = new JsonArray("act-x")
        });

        Call(session, ProtocolMethods.PermissionRuleRevoke, new JsonObject { ["projectId"] = rig.ProjectId, ["ruleId"] = ruleId });

        Assert.Empty(List(session, rig.ProjectId)["rules"]!.AsArray());
    }

    // O Zod da interface é conferido contra estas fixtures. Para regenerar depois de uma mudança deliberada: MARILIZ_UPDATE_GOLDEN=1 dotnet test.
    [Fact]
    public async Task Fixtures_de_contrato_de_listar_criar_e_revogar()
    {
        using var rig = new Rig();
        var (service, session) = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));
        var (run, approvalId) = await PauseAsync(service, rig.ProjectId);

        var added = Add(session, rig.ProjectId, run.RunId, approvalId)["result"]!;
        var ruleId = added["rule"]!["id"]!.GetValue<string>();
        // Um uso e uma ação pulada na auditoria, para a fixture mostrar a contagem preenchida.
        rig.Audit.Record(AuditActions.PermissionRuleUsed, new JsonObject
        {
            ["projectId"] = rig.ProjectId, ["runId"] = run.RunId, ["ruleId"] = ruleId, ["actionIds"] = new JsonArray("act-decisao-impacto")
        });
        rig.Audit.Record(AuditActions.PermissionRuleSkipped, new JsonObject
        {
            ["projectId"] = rig.ProjectId, ["runId"] = run.RunId, ["ruleId"] = ruleId, ["actionId"] = "act-decisao-impacto"
        });
        var listed = Call(session, ProtocolMethods.PermissionRuleList, new JsonObject { ["projectId"] = rig.ProjectId })["result"]!;
        var revoked = Call(session, ProtocolMethods.PermissionRuleRevoke, new JsonObject { ["projectId"] = rig.ProjectId, ["ruleId"] = ruleId })["result"]!;

        Golden("rule-add.json", added, ruleId);
        Golden("rule-list.json", listed, ruleId);
        Golden("rule-revoke.json", revoked, ruleId);
    }

    private static void Golden(string file, JsonNode result, string ruleId)
    {
        var text = result.ToJsonString(new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).Replace(ruleId, "rul-000000000001").ReplaceLineEndings("\n");
        text = System.Text.RegularExpressions.Regex.Replace(text, "\"createdAt\": \"[^\"]*\"", "\"createdAt\": \"2026-12-01T09:00:00.0000000+00:00\"");
        text = System.Text.RegularExpressions.Regex.Replace(text, "\"usesSince\": \"[^\"]*\"", "\"usesSince\": \"2026-12-01T09:00:00.0000000+00:00\"");
        text = System.Text.RegularExpressions.Regex.Replace(text, "\"lastUsedAt\": \"[^\"]*\"", "\"lastUsedAt\": \"2026-12-01T09:30:00.0000000+00:00\"");

        var path = ContractFiles.Path_("fixtures", "permissions", file);
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text + "\n");
            return;
        }

        Assert.True(text == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            $"{file}: a resposta mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1 e ajuste o Zod da interface.");
    }

    [Fact]
    public void Os_metodos_so_existem_para_a_interface_nao_entram_no_catalogo_do_boot()
    {
        var inBoot = CapabilityCatalog.All.SelectMany(capability => capability.Methods).ToHashSet(StringComparer.Ordinal);

        Assert.Empty(ProtocolMethods.Permission.Where(inBoot.Contains));
        Assert.Equal(["permission.rule.list", "permission.rule.add", "permission.rule.revoke"], ProtocolMethods.Permission);
    }

    [Fact]
    public void Os_tres_metodos_sao_anunciados_em_engine_hello_so_com_o_servico_ligado()
    {
        using var rig = new Rig();
        var (_, session) = rig.NewEngine(new ProposingRuntime(_ => []));
        var bare = new EngineSession("test", workspace: rig.Authorizer);

        var hello = new JsonObject { ["protocol"] = new JsonArray(1), ["hostVersion"] = "t" };
        var capabilities = Call(session, ProtocolMethods.Hello, hello)["result"]!["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();

        Assert.All(ProtocolMethods.Permission, method => Assert.Contains(method, capabilities));
        Assert.Equal("METHOD_NOT_FOUND", ErrorCode(Call(bare, ProtocolMethods.PermissionRuleList, new JsonObject { ["projectId"] = rig.ProjectId })));
    }
}
