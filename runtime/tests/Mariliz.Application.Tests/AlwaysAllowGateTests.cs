using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Permissions;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Permissions;

namespace Mariliz.Application.Tests;

// A regra "sempre permitir" aprova pelo mesmo caminho do clique da pessoa; tudo o mais da aprovação continua como era.
public class AlwaysAllowGateTests
{
    private const string Chunk = ProposingRuntime.Chunk;

    private static JsonObject Intent(string id = "act-decisao-impacto") => new()
    {
        ["id"] = id, ["intent"] = ActionGovernance.RecordDecision, ["evidence"] = new JsonArray(Chunk)
    };

    private static JsonObject Pausing() => new() { ["goal"] = "avaliar o módulo", ["impact"] = true, ["requiresApproval"] = true };

    private sealed class ThrowingRules : IPermissionRuleStore
    {
        public IReadOnlyList<PermissionRule> List(string projectId) => throw new IOException("disco recusou");
        public (PermissionRule Rule, bool Created) Activate(PermissionRule candidate) => throw new IOException("disco recusou");
        public PermissionRule? Revoke(string projectId, string ruleId, DateTimeOffset at) => throw new IOException("disco recusou");
    }

    private sealed class Rig : IDisposable
    {
        public TempProject Project { get; } = TempProject.Dotnet();
        public FileRunStore Store { get; }
        public WorkspaceAuthorizer Authorizer { get; } = new(new LocalWorkspaceFileSystem());
        public string ProjectId { get; }
        public MemoryAudit Audit { get; } = new();
        public FilePermissionRuleStore Rules { get; }
        public IPermissionRuleStore? RulesInUse { get; set; }

        public Rig()
        {
            Store = new FileRunStore(Project.DataDir);
            ProjectId = Authorizer.Authorize(Project.Root).Project!.ProjectId;
            Rules = new FilePermissionRuleStore(Project.DataDir, Audit);
            RulesInUse = Rules;
        }

        public WorkflowService NewEngine(ProposingRuntime runtime) =>
            new(Authorizer, runtime, new RunTracker(), new SystemClock(), Store, WorkflowContextBuilder.WithoutProject,
                actions: new ProjectActionExecutor(Authorizer, new TestFilesFactory()), rules: RulesInUse, audit: Audit);

        public PermissionRule Allow(string? projectId = null) => Rules.Activate(new PermissionRule("rul-" + Guid.NewGuid().ToString("N")[..12], projectId ?? ProjectId,
            ActionGovernance.FileWrite, PermissionPolicy.DecisionRecordScope, PermissionPolicy.CurrentVersion, DateTimeOffset.UtcNow, null)).Rule;

        public string DecisionPath(string executionId) => Path.Combine(Project.Root, ".spock", "decisions", executionId + "-impacto.md");

        public void Dispose() => Project.Dispose();
    }

    private static string[] Types(RunHandle run) => [.. run.Snapshot()["events"]!.AsArray().Select(evt => evt!["type"]!.GetValue<string>())];

    private static bool PublishedAwaitingApproval(RunHandle run) =>
        run.Snapshot()["events"]!.AsArray().Any(evt => evt!["type"]!.GetValue<string>() == "run.state" && evt["data"]!["state"]!.GetValue<string>() == RunStates.AwaitingApproval);

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 200; i++)
        {
            if (condition()) return;
            await Task.Delay(25);
        }
        throw new TimeoutException("A condição não aconteceu a tempo.");
    }

    private static async Task<(RunHandle Run, string ApprovalId, string ExecutionId)> PauseAsync(WorkflowService service, string projectId)
    {
        var run = await service.StartAsync(projectId, Pausing(), CancellationToken.None);
        await WaitUntil(() => Types(run).Contains("approval.required"));
        var approval = run.Snapshot()["events"]!.AsArray().Single(evt => evt!["type"]!.GetValue<string>() == "approval.required")!["data"]!;
        return (run, approval["approvalId"]!.GetValue<string>(), approval["executionId"]!.GetValue<string>());
    }

    [Fact]
    public async Task Com_regra_ativa_a_pausa_aprova_sozinha_grava_a_origem_e_nao_avisa_a_pessoa()
    {
        using var rig = new Rig();
        var rule = rig.Allow();
        var runtime = new ProposingRuntime(_ => [Intent()]);
        var service = rig.NewEngine(runtime);

        var run = await service.StartAsync(rig.ProjectId, Pausing(), CancellationToken.None);
        await run.Completion!;

        var events = Types(run);
        // O host avisa a pessoa por estes eventos: nenhum deles sai quando uma regra dispensa a aprovação.
        Assert.DoesNotContain("approval.required", events);
        Assert.DoesNotContain("workflow.interrupted", events);
        Assert.False(PublishedAwaitingApproval(run));
        var granted = run.Snapshot()["events"]!.AsArray().Single(evt => evt!["type"]!.GetValue<string>() == "approval.auto_granted")!["data"]!;
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("ai", "approval.auto_granted.data.schema.json"), granted));
        Assert.Equal([rule.Id], granted["ruleIds"]!.AsArray().Select(id => id!.GetValue<string>()));
        Assert.Equal(["act-decisao-impacto"], granted["actionIds"]!.AsArray().Select(id => id!.GetValue<string>()));

        var journal = rig.Store.LoadJournal(rig.ProjectId, run.RunId)!;
        var action = Assert.Single(journal.Actions);
        Assert.Equal((JournalAction.Executed, ApprovalOrigins.Rule, rule.Id), (action.Status, action.ApprovedBy, action.RuleId));
        Assert.Equal(1, journal.ApprovedActions);
        Assert.NotNull(journal.ApprovedAt);
        Assert.Equal(granted["approvalId"]!.GetValue<string>(), journal.ApprovalId);
        Assert.Equal(["act-decisao-impacto"], runtime.Resumed!["decision"]!["actionIds"]!.AsArray().Select(id => id!.GetValue<string>()));

        var written = File.ReadAllText(rig.DecisionPath(granted["executionId"]!.GetValue<string>()));
        Assert.Contains("# Decisão de arquitetura", written);
        Assert.Contains("regra \"sempre permitir\"", written);
        var used = Assert.Single(rig.Audit.Entries, entry => entry.Action == AuditActions.PermissionRuleUsed);
        Assert.Contains(rule.Id, used.Detail, StringComparison.Ordinal);
        Assert.Contains(run.RunId, used.Detail, StringComparison.Ordinal);
        Assert.Contains("act-decisao-impacto", used.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_aprovacao_automatica_mantem_o_hash_o_identificador_e_a_pausa_no_diario_como_na_aprovacao_manual()
    {
        using var rig = new Rig();
        rig.Allow();
        var runtime = new ProposingRuntime(_ => [Intent()]);
        string? stateWhenResumed = null;
        runtime.BeforeResume = () => stateWhenResumed = rig.Store.ListJournals(rig.ProjectId).Single().State;
        var service = rig.NewEngine(runtime);

        var run = await service.StartAsync(rig.ProjectId, Pausing(), CancellationToken.None);
        await run.Completion!;

        var journal = rig.Store.LoadJournal(rig.ProjectId, run.RunId)!;
        // O diário fica marcado como pausado até a retomada: é o que a recuperação depois de uma queda procura.
        Assert.Equal(RunStates.AwaitingApproval, stateWhenResumed);
        Assert.Equal(ApprovalBinding.HashOf(journal.Actions), journal.ActionsHash);
        Assert.Equal(ApprovalBinding.ApprovalIdFor(run.RunId, journal.ExecutionId!, ProposingRuntime.Interrupt, journal.ActionsHash!), journal.ApprovalId);
        Assert.Equal(ProposingRuntime.Interrupt, journal.InterruptId);
        Assert.Equal(RunStates.CompletedWithLimitations, run.State);
    }

    [Fact]
    public async Task Sem_regra_tudo_continua_como_hoje_a_pausa_avisa_e_so_o_clique_da_pessoa_aprova()
    {
        using var rig = new Rig();
        var service = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));

        var (run, approvalId, executionId) = await PauseAsync(service, rig.ProjectId);

        Assert.True(PublishedAwaitingApproval(run));
        Assert.Contains("workflow.interrupted", Types(run));
        Assert.DoesNotContain("approval.auto_granted", Types(run));
        Assert.False(File.Exists(rig.DecisionPath(executionId)));
        Assert.Null(rig.Store.LoadJournal(rig.ProjectId, run.RunId)!.Actions.Single().ApprovedBy);

        await (await service.ResumeAsync(rig.ProjectId, run.RunId, new ResumeDecision(approvalId, ["act-decisao-impacto"]))).Completion!;

        var action = Assert.Single(rig.Store.LoadJournal(rig.ProjectId, run.RunId)!.Actions);
        Assert.Equal((JournalAction.Executed, ApprovalOrigins.Person), (action.Status, action.ApprovedBy));
        Assert.Null(action.RuleId);
        Assert.DoesNotContain(rig.Audit.Entries, entry => entry.Action == AuditActions.PermissionRuleUsed);
    }

    [Fact]
    public async Task Regra_revogada_ou_de_outro_projeto_deixa_a_pausa_manual()
    {
        using var rig = new Rig();
        var revoked = rig.Allow();
        rig.Rules.Revoke(rig.ProjectId, revoked.Id, DateTimeOffset.UtcNow);
        rig.Allow("p-ffffffffffff");
        var service = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));

        var (run, _, executionId) = await PauseAsync(service, rig.ProjectId);

        Assert.True(PublishedAwaitingApproval(run));
        Assert.False(File.Exists(rig.DecisionPath(executionId)));
    }

    [Fact]
    public async Task Pausa_sem_acoes_propostas_continua_manual_mesmo_com_regra()
    {
        using var rig = new Rig();
        rig.Allow();
        var service = rig.NewEngine(new ProposingRuntime(_ => []));

        var (run, _, _) = await PauseAsync(service, rig.ProjectId);

        Assert.True(PublishedAwaitingApproval(run));
        Assert.DoesNotContain("approval.auto_granted", Types(run));
    }

    [Fact]
    public async Task Falha_ao_ler_as_regras_cai_em_aprovacao_manual()
    {
        using var rig = new Rig { RulesInUse = new ThrowingRules() };
        var service = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));

        var (run, _, executionId) = await PauseAsync(service, rig.ProjectId);

        Assert.True(PublishedAwaitingApproval(run));
        Assert.False(File.Exists(rig.DecisionPath(executionId)));
    }

    [Fact]
    public async Task Arquivo_de_regras_corrompido_cai_em_aprovacao_manual()
    {
        using var rig = new Rig();
        rig.Allow();
        File.WriteAllText(Path.Combine(rig.Project.DataDir, "projects", rig.ProjectId, "permission-rules.json"), "{ nao e json");
        var service = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));

        var (run, _, _) = await PauseAsync(service, rig.ProjectId);

        Assert.True(PublishedAwaitingApproval(run));
        Assert.Contains(rig.Audit.Entries, entry => entry.Action == AuditActions.PermissionRuleFileQuarantined);
    }

    [Fact]
    public async Task Regra_criada_depois_de_a_pausa_abrir_nao_aprova_a_pausa_que_ja_esta_aberta()
    {
        using var rig = new Rig();
        var service = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));
        var (run, _, executionId) = await PauseAsync(service, rig.ProjectId);

        rig.Allow();
        await Task.Delay(150);

        Assert.Equal(RunStates.AwaitingApproval, run.State);
        Assert.False(File.Exists(rig.DecisionPath(executionId)));
    }

    [Fact]
    public async Task A_regra_revogada_entre_a_aprovacao_e_a_execucao_deixa_a_acao_sem_executar_e_auditada()
    {
        using var rig = new Rig();
        var rule = rig.Allow();
        var runtime = new ProposingRuntime(_ => [Intent()]);
        runtime.BeforeResume = () => rig.Rules.Revoke(rig.ProjectId, rule.Id, DateTimeOffset.UtcNow);
        var service = rig.NewEngine(runtime);

        var run = await service.StartAsync(rig.ProjectId, Pausing(), CancellationToken.None);
        await run.Completion!;

        var journal = rig.Store.LoadJournal(rig.ProjectId, run.RunId)!;
        var action = Assert.Single(journal.Actions);
        Assert.Equal(JournalAction.Skipped, action.Status);
        Assert.Equal((ApprovalOrigins.Rule, rule.Id), (action.ApprovedBy, action.RuleId));
        Assert.False(File.Exists(rig.DecisionPath(journal.ExecutionId!)));
        Assert.Empty(journal.Ops);
        Assert.Equal(JournalAction.Skipped, run.Result!["actions"]!.AsArray().Single()!["status"]!.GetValue<string>());
        var skipped = Assert.Single(rig.Audit.Entries, entry => entry.Action == AuditActions.PermissionRuleSkipped);
        Assert.Contains(rule.Id, skipped.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_retomada_depois_de_uma_queda_nunca_aprova_por_regra()
    {
        using var rig = new Rig();
        var first = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));
        var (run, approvalId, executionId) = await PauseAsync(first, rig.ProjectId);
        rig.Allow();

        var runtime = new ProposingRuntime(_ => []);
        var restarted = rig.NewEngine(runtime);
        await (await restarted.ResumeAsync(rig.ProjectId, run.RunId)).Completion!;

        // Sem decisão da pessoa, nada é aprovado, mesmo com uma regra que cobriria a ação.
        Assert.Empty(runtime.Resumed!["decision"]!["actionIds"]!.AsArray());
        Assert.False(File.Exists(rig.DecisionPath(executionId)));
        var action = Assert.Single(rig.Store.LoadJournal(rig.ProjectId, run.RunId)!.Actions);
        Assert.Equal(JournalAction.Skipped, action.Status);
        Assert.Null(action.ApprovedBy);
        Assert.DoesNotContain(rig.Audit.Entries, entry => entry.Action == AuditActions.PermissionRuleUsed);
        Assert.NotNull(approvalId);
    }

    [Fact]
    public async Task Decisao_da_pessoa_depois_de_uma_queda_grava_a_origem_pessoa()
    {
        using var rig = new Rig();
        var first = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));
        var (run, approvalId, executionId) = await PauseAsync(first, rig.ProjectId);
        rig.Allow();

        var restarted = rig.NewEngine(new ProposingRuntime(_ => []));
        await (await restarted.ResumeAsync(rig.ProjectId, run.RunId, new ResumeDecision(approvalId, ["act-decisao-impacto"]))).Completion!;

        var action = Assert.Single(rig.Store.LoadJournal(rig.ProjectId, run.RunId)!.Actions);
        Assert.Equal((JournalAction.Executed, ApprovalOrigins.Person), (action.Status, action.ApprovedBy));
        Assert.Null(action.RuleId);
        Assert.True(File.Exists(rig.DecisionPath(executionId)));
    }

    // Com regra ativa, o que a aprovação recusava hoje continua recusado: a regra não afrouxa nenhuma conferência.
    [Fact]
    public async Task Com_regra_ativa_o_identificador_de_outra_execucao_e_o_diario_adulterado_seguem_recusados()
    {
        using var rig = new Rig();
        var service = rig.NewEngine(new ProposingRuntime(_ => [Intent()]));
        var (runA, approvalA, _) = await PauseAsync(service, rig.ProjectId);
        runA.Cancellation.Cancel();
        await runA.Completion!;
        var (runB, approvalB, executionB) = await PauseAsync(service, rig.ProjectId);
        rig.Allow();

        var other = await Assert.ThrowsAsync<EngineException>(() => service.ResumeAsync(rig.ProjectId, runB.RunId, new ResumeDecision(approvalA, ["act-decisao-impacto"])));
        Assert.Equal("APPROVAL_MISMATCH", other.Code);

        var tampered = rig.Store.LoadJournal(rig.ProjectId, runB.RunId)!;
        tampered.Actions[0].Target = ".spock/decisions/ex-ffffffffffff-impacto.md";
        rig.Store.SaveJournal(tampered);
        var restarted = rig.NewEngine(new ProposingRuntime(_ => []));
        var refused = await Assert.ThrowsAsync<EngineException>(() => restarted.ResumeAsync(rig.ProjectId, runB.RunId, new ResumeDecision(approvalB, ["act-decisao-impacto"])));
        Assert.Equal("APPROVAL_HASH_MISMATCH", refused.Code);
        Assert.False(File.Exists(rig.DecisionPath(executionB)));
        Assert.False(File.Exists(Path.Combine(rig.Project.Root, ".spock", "decisions", "ex-ffffffffffff-impacto.md")));
    }

    [Fact]
    public void A_origem_nao_entra_no_hash_da_aprovacao_e_nulos_nao_aparecem_no_diario()
    {
        JournalAction Action(string? by, string? rule) => new()
        {
            Id = "act-um", Kind = "file.write", Target = ".spock/decisions/ex-0123456789ab-impacto.md", ContentSha256 = new string('a', 64), ApprovedBy = by, RuleId = rule
        };

        Assert.Equal(ApprovalBinding.HashOf([Action(null, null)]), ApprovalBinding.HashOf([Action(ApprovalOrigins.Rule, "rul-000000000001")]));
        Assert.Equal(ApprovalBinding.HashOf([Action(null, null)]), ApprovalBinding.HashOf([Action(ApprovalOrigins.Person, null)]));

        var plain = JsonSerializer.Serialize(Action(null, null), JournalJson.Options);
        Assert.DoesNotContain("approvedBy", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("ruleId", plain, StringComparison.Ordinal);
        var byRule = JsonSerializer.Serialize(Action(ApprovalOrigins.Rule, "rul-000000000001"), JournalJson.Options);
        Assert.Contains("\"approvedBy\": \"rule\"", byRule, StringComparison.Ordinal);
        Assert.Contains("\"ruleId\": \"rul-000000000001\"", byRule, StringComparison.Ordinal);
    }
}
