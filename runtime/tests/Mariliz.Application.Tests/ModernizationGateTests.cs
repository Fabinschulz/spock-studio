using System.Text.Json.Nodes;
using Mariliz.Application.Analysis;
using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Boot;
using Mariliz.Application.Execution;
using Mariliz.Application.Management;
using Mariliz.Application.Management.Assistant;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Checks;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// Entrega 5.12: o passo do plano de modernização aponta a funcionalidade que entrega e só é concluído, pela pessoa, com os quatro portões
// passando. O estado de paridade vem das fixtures do contrato do runtime de IA; os cenários observados, de duas execuções gravadas como a
// avaliação do sistema grava. Os projetos são pastas temporárias: não há par real nesta suíte.
public sealed class ModernizationGateTests : IDisposable
{
    private const string PlanPath = ".spock/modernization-plan.json";
    private const string Credential = "SENTINELA-credencial-da-sessao-aaaaaaaaaaaaaaaa";
    private const string LegacyPrefix = "capability:entry_point:lib/app_router.dart#ep:page ";
    private const string Entrar = LegacyPrefix + "/entrar";
    private const string Pedidos = LegacyPrefix + "/pedidos";
    private const string Clientes = LegacyPrefix + "/clientes";
    private const string Relatorios = LegacyPrefix + "/relatorios";
    private const string ModernEntrar = "capability:entry_point:src/app/entrar/page.tsx#ep:page /entrar";
    private const string ModernEncomendas = "capability:entry_point:src/app/encomendas/page.tsx#ep:page /encomendas";
    private const string ModernClientes = "capability:entry_point:src/app/clientes/novo/page.tsx#ep:page /clientes/novo";
    private const string Observed = "com-cenario-observado";
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 10, 0, 0, TimeSpan.Zero);
    private static readonly ModernizationPair FixturePair = new("pair-dddddddddddd", "p-aaaaaaaaaaaa", "p-bbbbbbbbbbbb", Now);

    private static readonly CheckEvidenceReading Green = new([Check(GateStates.Passed)], []);

    private readonly TempProject _legacy = new();
    private readonly TempProject _modern = new();
    private readonly TempProject _outside = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly FakeClock _clock = new() { UtcNow = Now };
    private readonly ParitySpaceClientTests.FakeRuntime _runtime = new();
    private readonly FileAssessmentStore _assessments;
    private readonly FileParityObservationStore _observations;
    private readonly FileParityDeclarationStore _declarations;
    private readonly FileDecisionStore _decisions;
    private readonly FileModernizationApprovalStore _approvals;
    private readonly ModernizationPairService _pairs;
    private readonly ModernizationService _modernization;
    private readonly ModernizationGateService _gates;
    private readonly ModernizationPair _pair;
    private readonly string _projectId;
    private readonly List<string> _checkedProjects = [];
    private string _states = "sem-declaracao";
    private CheckEvidenceReading _checks = Green;

    public ModernizationGateTests()
    {
        ModernizationPlanTests.Seed(_modern);
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(DataDir));
        var legacyId = _workspace.Authorize(_legacy.Root).Project!.ProjectId;
        _projectId = _workspace.Authorize(_modern.Root).Project!.ProjectId;
        _assessments = new FileAssessmentStore(DataDir);
        _observations = new FileParityObservationStore(DataDir);
        _decisions = new FileDecisionStore(DataDir);
        _approvals = new FileModernizationApprovalStore(DataDir);
        _declarations = new FileParityDeclarationStore(DataDir);
        _runtime.Reply = request => request.Text("schema") switch
        {
            ParityStateWire.StartSchema => States(request),
            "ai.parity.match.start.v1" => ParityObservationTests.With(request, ParityMatchClientTests.Ack("lido")),
            _ => ParityObservationTests.With(request, ParitySpaceClientTests.Ack(request.Text("action") == ParityActions.Drop ? "apagado" : "pronto"))
        };
        _pairs = new ModernizationPairService(_workspace, new FileModernizationPairStore(DataDir), _clock, new ParitySpaceClient(_runtime, DataDir),
            new ParityMatchClient(_runtime, DataDir), _declarations, _observations);
        var reader = new ParityObservationReader(_observations, _assessments);
        var parity = new ModernizationParityService(_pairs, _declarations, new ParityStateClient(_runtime, DataDir), _clock, reader);
        var decisions = new DecisionService(_workspace, _decisions, new FileRunStore(DataDir),
            projectId => new EvidencePack(projectId, "Svc", Now, [], []), new MemoryAudit(), _clock);
        _modernization = new ModernizationService(_workspace, new TestFilesFactory(), _clock, decisions, _approvals);
        _gates = new ModernizationGateService(_modernization, _pairs, parity, reader, (projectId, _) =>
        {
            _checkedProjects.Add(projectId);
            return Task.FromResult(_checks);
        });
        _pair = _pairs.Require(_pairs.Create(legacyId, _projectId).Id);
    }

    private string DataDir => _legacy.DataDir;

    public void Dispose()
    {
        _legacy.Dispose();
        _modern.Dispose();
        _outside.Dispose();
    }

    // ---- o runtime de IA de mentira: as fixtures do contrato, com os ids do pedido ----

    private JsonObject States(JsonObject request)
    {
        var ack = ParityStateClientTests.Ack(_states);
        // A resposta de falha não traz os lados nem o corte.
        if (ack["sides"] is null)
        {
            ack["parityId"] = request.Text("parityId");
            ack["pairId"] = request.Text("pairId");
            return ack;
        }
        ParityObservationTests.With(request, ack);
        ack["cut"]!["limit"] = request["limit"]!.GetValue<int>();
        return ack;
    }

    // As declarações que o pedido da fixture levou: os ids voltam na resposta, e o leitor confere um a um.
    private void Use(string fixture)
    {
        foreach (var declaration in Declarations(ParityStateClientTests.Ack(fixture), _pair.Id)) _declarations.Add(declaration);
        _states = fixture;
    }

    private static List<ParityDeclaration> Declarations(JsonObject ack, string pairId) =>
        [.. (ack["declarations"] as JsonArray ?? []).Select((item, index) => new ParityDeclaration(
            item!["id"]!.GetValue<string>(), pairId, index + 1, ParityVerdicts.Refuse, "capability:legado", "capability:moderno", null, ApprovalOrigins.Person, Now, null))];

    private int StateRequests() => _runtime.Seen.Count(request => request.Text("schema") == ParityStateWire.StartSchema);

    // ---- o plano gravado no projeto moderno ----

    // O plano de sempre com o vínculo: o segundo passo entrega uma funcionalidade do legado, e o primeiro segue sem vínculo.
    private JsonObject Linked(string capability = Entrar, string? pairId = null)
    {
        var plan = ModernizationPlanTests.Valid();
        plan["pairId"] = pairId ?? _pair.Id;
        plan["steps"]![1]!["capability"] = capability;
        return plan;
    }

    private void Write(JsonObject plan) => _modern.Write(PlanPath, plan.ToJsonString());

    private void Approve()
    {
        _modernization.Decide(_projectId, "S1", approve: true, null);
        _modernization.Decide(_projectId, "S2", approve: true, null);
    }

    private ModernizationPlan Plan() => _modernization.Read(_projectId).Plan!;

    private static string[] Failing(ModernizationPlan plan) => [.. plan.Checks.Where(check => !check.Passed).Select(check => check.Id)];

    private async Task<ModernizationStepGates> Step(string stepId = "S2") => (await _gates.ReadAsync(_projectId, CancellationToken.None)).Steps.Single(step => step.StepId == stepId);

    private static string[] Statuses(ModernizationStepGates step) => [.. step.Gates.Select(gate => $"{gate.Id}:{gate.Status}")];

    private async Task<EngineException> Refused(string stepId = "S2") =>
        await Assert.ThrowsAsync<EngineException>(() => _gates.CompleteAsync(_projectId, stepId, CancellationToken.None));

    // ---- os cenários observados: o vínculo e as duas execuções, como a 5.11 grava ----

    private sealed record Scenario(string Id, string Legacy, string Modern, string ModernState);

    // Reproduz os fatos do pedido da fixture: dois verdes nos dois lados em /entrar, um verde e um divergente em /pedidos. O cenário de /clientes
    // não rodou no moderno: fica sem dado e não entra em fato.
    private void Observe()
    {
        Scenario[] scenarios =
        [
            new("entrar-1", Entrar, ModernEntrar, ScenarioStates.Passed), new("entrar-2", Entrar, ModernEntrar, ScenarioStates.Passed),
            new("pedidos-1", Pedidos, ModernEncomendas, ScenarioStates.Passed), new("pedidos-2", Pedidos, ModernEncomendas, ScenarioStates.Failed),
            new("clientes-1", Clientes, ModernClientes, ScenarioStates.NotRun)
        ];
        var legacy = Executed(_pair.LegacyProjectId, "asm-000000000001", "run-legado", scenarios.Select(item => (item.Id, ScenarioStates.Passed)));
        var modern = Executed(_pair.ModernProjectId, "asm-000000000002", "run-moderno", scenarios.Select(item => (item.Id, item.ModernState)));
        _observations.Add(new ParityObservation(
            ParityObservation.Version, "pob-000000000001", _pair.Id, 1, new string('a', 64),
            [.. scenarios.Select(item => new ParityObservedScenario(item.Id, item.Id, item.Legacy, item.Modern))], legacy, modern, ApprovalOrigins.Person, Now));
        _states = Observed;
    }

    private ParityObservedSide Executed(string projectId, string assessmentId, string runId, IEnumerable<(string Id, string State)> results)
    {
        const string url = "http://localhost:3000";
        _assessments.Save(new AssessmentRecord(AssessmentContract.Version, assessmentId, projectId, Now, Now, AssessmentStates.Open,
            new AssessmentEnvironment(EnvironmentKinds.Local, url, [], [], false, []), new AssessmentSource("repository", "main", "abc123", false),
            new EnvironmentCheck(Now, true, 200, url, [], "none", null, null), [], []));
        ScenarioResult[] scenarios = [.. results.Select(item => new ScenarioResult(item.Id, item.Id, item.State, null, null, [], [], []))];
        _assessments.SaveExecution(projectId, assessmentId,
            new ExecutionRecord(ExecutionContract.Version, assessmentId, runId, "plano", ExecutionStates.Finished, Now, Now, null, scenarios, ExecutionTotals.Of(scenarios), []));
        return new ParityObservedSide(projectId, assessmentId, "plano", runId);
    }

    // ---- o gabarito dos portões: cada estado de paridade das fixtures, com o que cada portão tem de dizer ----

    private static ParityStateReport Report(string fixture)
    {
        var ack = ParityStateClientTests.Ack(fixture);
        var observed = fixture != Observed ? null : ContractFiles.ReadFixture(Path.Combine("intelligence", "valid"), $"ai.parity.state.start.v1--{fixture}.json")!["observations"]!.AsArray()
            .Select(item => new ParityObservedFact(item![ParityRoles.Legacy]!.GetValue<string>(), item[ParityRoles.Modern]!.GetValue<string>(), item["passed"]!.GetValue<int>(), item["failed"]!.GetValue<int>()))
            .ToList();
        return ParityStateWire.Read(ack, ack.Text("parityId"), FixturePair, ack["cut"]!["limit"]!.GetValue<int>(), Declarations(ack, FixturePair.Id), observed);
    }

    private static GateResult Check(string state, string kind = GateKinds.Test) =>
        new($"{kind}:.:dotnet", kind, "dotnet", $"dotnet {kind}", ".", "solução", state, state == GateStates.Passed ? 0 : 1, 10, "resumo", null);

    public static TheoryData<string, string, string, string, string> Matrix => new()
    {
        // fixture, funcionalidade do legado, contrato, comportamento observado, revisão humana
        { "sem-declaracao", Entrar, ModernizationGateStatuses.Passed, ModernizationGateStatuses.NoData, ModernizationGateStatuses.Passed },
        { "sem-declaracao", Clientes, ModernizationGateStatuses.NoData, ModernizationGateStatuses.NoData, ModernizationGateStatuses.Failed },
        { "sem-declaracao", Relatorios, ModernizationGateStatuses.Failed, ModernizationGateStatuses.NoData, ModernizationGateStatuses.Failed },
        { Observed, Entrar, ModernizationGateStatuses.Passed, ModernizationGateStatuses.Passed, ModernizationGateStatuses.Passed },
        { Observed, Pedidos, ModernizationGateStatuses.Passed, ModernizationGateStatuses.Failed, ModernizationGateStatuses.Failed },
        { "parcial", Pedidos, ModernizationGateStatuses.Failed, ModernizationGateStatuses.NoData, ModernizationGateStatuses.Passed },
        // A pessoa confirmou um candidato, recusou o único correspondente e declarou a terceira substituída.
        { "com-declaracoes", Clientes, ModernizationGateStatuses.Passed, ModernizationGateStatuses.NoData, ModernizationGateStatuses.Passed },
        { "com-declaracoes", Pedidos, ModernizationGateStatuses.Failed, ModernizationGateStatuses.NoData, ModernizationGateStatuses.Passed },
        { "com-declaracoes", Relatorios, ModernizationGateStatuses.NoData, ModernizationGateStatuses.NoData, ModernizationGateStatuses.Passed }
    };

    [Theory]
    [MemberData(nameof(Matrix))]
    public void Cada_estado_de_paridade_da_o_estado_de_cada_portao_com_o_motivo(string fixture, string capability, string contract, string behavior, string review)
    {
        var item = Report(fixture).Items.Single(found => found.Capability.Id == capability);

        var gates = ModernizationGates.Of(item, 0, Green);

        Assert.Equal(ModernizationGateIds.All, gates.Select(gate => gate.Id));
        Assert.Equal([contract, behavior, ModernizationGateStatuses.Passed, review], gates.Select(gate => gate.Status));
        Assert.All(gates, gate => Assert.False(string.IsNullOrWhiteSpace(gate.Reason)));
        // Só a funcionalidade validada por cenário verde nos dois lados passa nos quatro.
        Assert.Equal(fixture == Observed && capability == Entrar, gates.All(gate => gate.Status == ModernizationGateStatuses.Passed));
    }

    [Fact]
    public void O_motivo_diz_o_que_falta_em_palavras_que_a_pessoa_le()
    {
        var plain = Report("sem-declaracao").Items.Single(item => item.Capability.Id == Entrar);
        var partial = Report("parcial").Items.Single(item => item.Capability.Id == Pedidos);
        var different = Report(Observed).Items.Single(item => item.Capability.Id == Pedidos);
        var confirmed = Report("com-declaracoes").Items.Single(item => item.Capability.Id == Clientes);

        Assert.Contains("Nenhum cenário verde no legado e no moderno", ModernizationGates.Behavior(plain, 0).Reason);
        Assert.Contains("2 cenário(s) desta funcionalidade ficaram sem dado", ModernizationGates.Behavior(plain, 2).Reason);
        Assert.Contains("1 chamada(s) do legado sem cobertura", ModernizationGates.Contract(partial).Reason);
        Assert.Contains("1 cenário(s) divergem", ModernizationGates.Behavior(different, 0).Reason);
        Assert.Contains("comportamento diferente", ModernizationGates.Review(different).Reason);
        // O par confirmado pela pessoa não teve o contrato comparado: o portão passa e diz isso.
        Assert.Contains("pela confirmação da pessoa", ModernizationGates.Contract(confirmed).Reason);
        Assert.Contains("declaração da pessoa", ModernizationGates.Review(confirmed).Reason);
    }

    public static TheoryData<string, string[], string[], string> CheckCases => new()
    {
        { "nenhuma executada", [], [], ModernizationGateStatuses.NoData },
        { "só de outra versão do código", [], ["A execução é de outro commit."], ModernizationGateStatuses.NoData },
        { "uma passou", [GateStates.Passed], [], ModernizationGateStatuses.Passed },
        { "uma falhou entre as que passaram", [GateStates.Passed, GateStates.Failed], [], ModernizationGateStatuses.Failed },
        { "nenhuma chegou ao fim", [GateStates.Blocked, GateStates.NotRun, GateStates.Cancelled, GateStates.TimedOut], [], ModernizationGateStatuses.NoData },
        { "bloqueada ao lado da que passou", [GateStates.Passed, GateStates.Blocked], [], ModernizationGateStatuses.Passed }
    };

    [Theory]
    [MemberData(nameof(CheckCases))]
    public void O_portao_das_verificacoes_so_conta_a_execucao_que_chegou_ao_fim(string what, string[] states, string[] notes, string expected)
    {
        var gate = ModernizationGates.Checks(new CheckEvidenceReading([.. states.Select(state => Check(state))], notes));

        Assert.True(expected == gate.Status, what);
        Assert.False(string.IsNullOrWhiteSpace(gate.Reason));
    }

    // ---- o vínculo do passo com a funcionalidade ----

    [Fact]
    public async Task Plano_gravado_antes_do_vinculo_segue_como_era_e_nao_tem_portao_a_avaliar()
    {
        Write(ModernizationPlanTests.Valid());
        Approve();

        var report = await _gates.ReadAsync(_projectId, CancellationToken.None);
        var refused = await Refused();

        Assert.Equal(17, Plan().Checks.Count);
        Assert.Null(report.PairId);
        Assert.All(report.Steps, step =>
        {
            Assert.Equal((ModernizationStepLinks.Unlinked, false), (step.Link, step.Completable));
            Assert.Empty(step.Gates);
            Assert.Null(step.CapabilityId);
            Assert.Contains("não diz qual funcionalidade entrega", step.Blocked);
        });
        Assert.Equal(ModernizationGateService.StepUnlinked, refused.Code);
        // Nada foi lido do par nem das verificações, e a aprovação de antes continua valendo.
        Assert.Equal((0, 0), (StateRequests(), _checkedProjects.Count));
        Assert.All(_modernization.Read(_projectId).Steps, state => Assert.Equal((ModernizationStepStatuses.Approved, null), (state.Status, state.Completion)));
    }

    [Fact]
    public void O_vinculo_entra_na_aprovacao_so_do_passo_que_o_tem()
    {
        Write(ModernizationPlanTests.Valid());
        Approve();

        Write(Linked());
        var plan = Plan();
        var states = _modernization.Read(_projectId).Steps;

        Assert.True(plan.Valid, string.Join("; ", plan.Checks.Where(check => !check.Passed).Select(check => $"{check.Id}: {check.Detail}")));
        Assert.Equal(19, plan.Checks.Count);
        Assert.Equal((_pair.Id, null, Entrar), (plan.PairId, plan.Steps[0].Capability, plan.Steps[1].Capability));
        // O passo sem vínculo segue aprovado; o que ganhou a funcionalidade mudou, e a pessoa aprova de novo sabendo o que ele entrega.
        Assert.Equal([ModernizationStepStatuses.Approved, ModernizationStepStatuses.Changed], states.Select(state => state.Status));
    }

    public static TheoryData<string, string, Action<JsonObject>> Wrong => new()
    {
        { "funcionalidade sem o par", "capability-pair", plan => plan.Remove("pairId") },
        { "par fora do formato", "capability-pair", plan => plan["pairId"] = "par-do-projeto" },
        { "funcionalidade maior que o limite", "capability-id", plan => plan["steps"]![1]!["capability"] = LegacyPrefix + new string('a', ModernizationPlans.MaxCapability) }
    };

    [Theory]
    [MemberData(nameof(Wrong))]
    public void Plano_com_vinculo_errado_cai_na_checagem_do_vinculo(string what, string check, Action<JsonObject> change)
    {
        var plan = Linked();
        change(plan);
        Write(plan);

        Assert.True(Failing(Plan()).SequenceEqual([check]), what);
    }

    [Fact]
    public async Task Funcionalidade_que_deixou_de_existir_fica_sem_dado_e_o_passo_nao_conclui()
    {
        Write(Linked(LegacyPrefix + "/tela-removida"));
        Approve();

        var step = await Step();
        var refused = await Refused();

        Assert.Equal((ModernizationStepLinks.CapabilityMissing, false, null), (step.Link, step.Completable, step.Capability));
        Assert.Contains("não existe na revisão atual do índice do legado", step.LinkReason);
        // Os três portões da paridade ficam sem dado pelo mesmo motivo; o das verificações é avaliado como sempre.
        Assert.Equal(["contract:no_data", "behavior:no_data", "checks:passed", "review:no_data"], Statuses(step));
        Assert.Equal((ModernizationGateService.GatesNotPassed, step.LinkReason), (refused.Code, refused.Message));
    }

    public static TheoryData<string, string> Unavailable => new()
    {
        { "sem-casamento", "ainda não foi calculada" },
        { "desatualizado", "está desatualizada" },
        { "falhou", "não foi lida" }
    };

    [Theory]
    [MemberData(nameof(Unavailable))]
    public async Task Sem_a_paridade_do_par_os_portoes_ficam_sem_dado_com_o_motivo(string fixture, string reason)
    {
        Write(Linked());
        Approve();
        Use(fixture);

        var report = await _gates.ReadAsync(_projectId, CancellationToken.None);
        var step = report.Steps.Single(item => item.StepId == "S2");

        Assert.Equal((ModernizationStepLinks.ParityUnavailable, false), (step.Link, step.Completable));
        Assert.Contains(reason, step.LinkReason);
        Assert.Equal(["contract:no_data", "behavior:no_data", "checks:passed", "review:no_data"], Statuses(step));
        Assert.Contains(step.LinkReason, report.Limitations);
        Assert.Equal(ModernizationGateService.GatesNotPassed, (await Refused()).Code);
    }

    [Fact]
    public async Task Leitura_cortada_antes_da_funcionalidade_nao_diz_que_ela_sumiu()
    {
        Write(Linked());
        Approve();
        Use("cortado-pelo-limite");

        var report = await _gates.ReadAsync(_projectId, CancellationToken.None);
        var step = report.Steps.Single(item => item.StepId == "S2");

        Assert.Equal(ModernizationStepLinks.ParityUnavailable, step.Link);
        Assert.Contains("foi cortada antes desta funcionalidade", step.LinkReason);
        Assert.Contains(report.Limitations, limitation => limitation.Contains("3 funcionalidade(s) do legado ficaram de fora", StringComparison.Ordinal));
        // O pedido vai com o maior limite que o contrato aceita, para o corte ser a exceção.
        Assert.Equal(ParityMatchWire.MaxLimit, _runtime.Seen.Last(request => request.Text("schema") == ParityStateWire.StartSchema)["limit"]!.GetValue<int>());
    }

    [Fact]
    public async Task Par_que_nao_existe_ou_que_nao_inclui_o_projeto_deixa_os_quatro_portoes_sem_dado()
    {
        Write(Linked(pairId: "pair-ffffffffffff"));
        var missing = await Step();
        var outsideId = _workspace.Authorize(_outside.Root).Project!.ProjectId;
        var other = _pairs.Create(_pair.LegacyProjectId, outsideId).Id;
        Write(Linked(pairId: other));
        var foreign = await Step();

        Assert.Equal((ModernizationStepLinks.PairMissing, ModernizationStepLinks.PairMissing), (missing.Link, foreign.Link));
        Assert.Contains("não inclui este projeto", foreign.LinkReason);
        Assert.All(new[] { missing, foreign }, step => Assert.All(step.Gates, gate => Assert.Equal(ModernizationGateStatuses.NoData, gate.Status)));
        Assert.Equal((0, 0), (StateRequests(), _checkedProjects.Count));
    }

    // ---- os portões lidos do que já existe ----

    [Fact]
    public async Task Sem_cenario_verde_nos_dois_lados_o_portao_do_comportamento_nao_passa_e_diz_por_que()
    {
        Write(Linked());
        Approve();

        var step = await Step();
        var refused = await Refused();

        Assert.Equal(ModernizationStepLinks.Linked, step.Link);
        Assert.Equal((Entrar, "page", "/entrar", ParityStates.Implemented, ParityValidations.NotValidated),
            (step.Capability!.Id, step.Capability.Kind, step.Capability.Route, step.Capability.State, step.Capability.Validation));
        Assert.Equal(["contract:passed", "behavior:no_data", "checks:passed", "review:passed"], Statuses(step));
        Assert.False(step.Completable);
        Assert.StartsWith("1 de 4 portões não passam: Nenhum cenário verde no legado e no moderno", step.Blocked);
        Assert.Equal((ModernizationGateService.GatesNotPassed, step.Blocked), (refused.Code, refused.Message));
        // As verificações lidas são as do projeto moderno do par.
        Assert.All(_checkedProjects, projectId => Assert.Equal(_pair.ModernProjectId, projectId));
        Assert.Single(_decisions.List(_projectId), decision => decision.Title.StartsWith("Modernização S2", StringComparison.Ordinal));
        Assert.All(_approvals.List(_projectId), approval => Assert.Null(approval.Completion));
    }

    [Fact]
    public async Task O_cenario_que_nao_rodou_num_lado_e_dito_no_portao_e_nunca_vale_como_aprovacao()
    {
        Write(Linked(Clientes));
        Approve();
        Observe();

        var step = await Step();

        Assert.Equal(["contract:no_data", "behavior:no_data", "checks:passed", "review:failed"], Statuses(step));
        Assert.Contains("1 cenário(s) desta funcionalidade ficaram sem dado", step.Gates[1].Reason);
        Assert.StartsWith("3 de 4 portões não passam", step.Blocked);
    }

    [Fact]
    public async Task Verificacao_falhando_ou_sem_execucao_segura_a_conclusao_mesmo_com_a_paridade_validada()
    {
        Write(Linked());
        Approve();
        Observe();
        _checks = new CheckEvidenceReading([Check(GateStates.Passed, GateKinds.Lint), Check(GateStates.Failed)], []);
        var failed = await Step();
        _checks = new CheckEvidenceReading([], ["A execução gravada é de outro commit."]);
        var report = await _gates.ReadAsync(_projectId, CancellationToken.None);
        var stale = report.Steps.Single(step => step.StepId == "S2");

        Assert.Equal(["contract:passed", "behavior:passed", "checks:failed", "review:passed"], Statuses(failed));
        Assert.Contains("dotnet test", failed.Gates[2].Reason);
        Assert.Equal(["contract:passed", "behavior:passed", "checks:no_data", "review:passed"], Statuses(stale));
        Assert.Contains("outra versão do código", stale.Gates[2].Reason);
        Assert.Contains("A execução gravada é de outro commit.", report.Limitations);
        Assert.Equal(ModernizationGateService.GatesNotPassed, (await Refused()).Code);
    }

    // ---- concluir: só com os quatro portões, e só o passo aprovado ----

    [Fact]
    public async Task Com_os_quatro_portoes_passando_a_pessoa_conclui_e_a_conclusao_fica_na_aprovacao_e_na_memoria_de_decisoes()
    {
        Write(Linked());
        Approve();
        Observe();
        var before = await Step();
        _clock.UtcNow = Now.AddHours(2);

        var completed = await _gates.CompleteAsync(_projectId, "S2", CancellationToken.None);

        Assert.True(before.Completable);
        Assert.Null(before.Blocked);
        Assert.Equal(["contract:passed", "behavior:passed", "checks:passed", "review:passed"], Statuses(before));
        var state = completed.Modernization.Steps.Single(step => step.StepId == "S2");
        // A aprovação continua sendo a aprovação: a conclusão é um fato a mais no mesmo registro, sem guarda nova.
        Assert.Equal(ModernizationStepStatuses.Approved, state.Status);
        Assert.Equal((Entrar, _pair.Id, Now.AddHours(2)), (state.Completion!.CapabilityId, state.Completion.PairId, state.Completion.CompletedAt));
        var approval = _approvals.List(_projectId).Single(item => item.StepId == "S2");
        Assert.Equal((ModernizationDecisions.Approved, state.Completion), (approval.Decision, approval.Completion));
        var decision = _decisions.List(_projectId).Single(item => item.Id == state.Completion.DecisionId);
        Assert.Equal(("Modernização S2: concluído", DecisionOrigins.Modernization), (decision.Title, decision.Origin));
        Assert.Contains(Entrar, decision.Decision);
        Assert.All(ModernizationGateIds.All, gate => Assert.Contains($"[{gate}: passed]", decision.Rationale));
        var after = completed.Gates.Steps.Single(step => step.StepId == "S2");
        Assert.False(after.Completable);
        Assert.Equal("O passo já foi concluído em 2026-12-24 12:00 UTC.", after.Blocked);
    }

    [Fact]
    public async Task Passo_concluido_nao_conclui_de_novo_nem_e_decidido_de_novo_e_mudar_o_texto_reabre()
    {
        Write(Linked());
        Approve();
        Observe();
        await _gates.CompleteAsync(_projectId, "S2", CancellationToken.None);
        var decisions = _decisions.List(_projectId).Count;

        var again = await Refused();
        var decided = Assert.Throws<EngineException>(() => _modernization.Decide(_projectId, "S2", approve: false, "Mudei de ideia."));
        var changed = Linked();
        changed["steps"]![1]!["change"] = "Declarar IPedidoRepositorio em outro arquivo.";
        Write(changed);
        var reopened = _modernization.Read(_projectId).Steps.Single(step => step.StepId == "S2");
        var gates = await Step();

        Assert.Equal((ModernizationService.StepCompleted, ModernizationService.StepCompleted), (again.Code, decided.Code));
        Assert.Equal(decisions, _decisions.List(_projectId).Count);
        // O passo mudou: a aprovação e a conclusão deixam de valer juntas, e ele volta a pedir a decisão da pessoa.
        Assert.Equal((ModernizationStepStatuses.Changed, null), (reopened.Status, reopened.Completion));
        Assert.False(gates.Completable);
        Assert.Contains("precisa estar aprovado", gates.Blocked);
        Assert.Equal(ModernizationService.StepNotApproved, (await Refused()).Code);
    }

    [Fact]
    public async Task Passo_sem_aprovacao_passo_inexistente_e_plano_invalido_sao_recusados_sem_gravar()
    {
        Write(Linked());
        Observe();
        var pending = await Refused();
        var unknown = await Refused("S9");
        var broken = Linked();
        broken.Remove("goal");
        Write(broken);
        var invalid = await Refused();
        var report = await _gates.ReadAsync(_projectId, CancellationToken.None);

        Assert.Equal(
            (ModernizationService.StepNotApproved, ModernizationService.StepNotFound, ModernizationService.PlanInvalid), (pending.Code, unknown.Code, invalid.Code));
        Assert.Empty(report.Steps);
        Assert.Contains("nenhum portão foi avaliado", Assert.Single(report.Limitations));
        Assert.Empty(_decisions.List(_projectId));
        Assert.Empty(_approvals.List(_projectId));
    }

    // ---- a regra do plano e a migração direta ----

    [Fact]
    public void Passo_rewrite_que_entrega_uma_funcionalidade_cobre_a_migracao_direta_quando_trata_uma_divergencia()
    {
        var direct = Linked();
        var step = direct["steps"]![1]!.AsObject();
        step["kind"] = ModernizationStepKinds.Rewrite;
        step["change"] = "Reescrever a tela de entrada no projeto moderno, com o mesmo contrato do legado.";
        step["coexistence"] = "O legado segue no ar e a rota só troca depois de os cenários ficarem verdes nos dois lados.";
        Write(direct);
        var grounded = Plan();
        step["divergences"] = new JsonArray();
        Write(direct);
        var ungrounded = Plan();

        Assert.True(grounded.Valid, string.Join("; ", grounded.Checks.Where(check => !check.Passed).Select(check => $"{check.Id}: {check.Detail}")));
        Assert.Equal((ModernizationStepKinds.Rewrite, Entrar), (grounded.Steps[1].Kind, grounded.Steps[1].Capability));
        // A funcionalidade sozinha não ancora o passo: sem divergência da avaliação ele cai na regra de sempre. Mudar a regra é decisão do dono.
        Assert.Equal(["grounded"], Failing(ungrounded));
    }

    // ---- o agente lê e não conclui ----

    [Fact]
    public async Task A_conferencia_do_agente_nao_devolve_o_passo_concluido_como_passo_a_executar()
    {
        Write(Linked());
        Approve();
        Observe();
        await _gates.CompleteAsync(_projectId, "S2", CancellationToken.None);
        var tool = new ModernizationPlanTools(() => _workspace, new TestFilesFactory(), _modern.Root, McpScope.Of(_projectId), _approvals)
            .Tools().Single(item => item.Info.Name == ModernizationPlanTools.CheckTool);

        var reply = await McpContracts.ReplyAsync(tool, new McpCall([], "teste", CancellationToken.None));

        Assert.Equal(["S1"], reply.Structured!["approvedSteps"]!.AsArray().Select(step => step!.GetValue<string>()));
        Assert.Equal(["approved", "approved"], reply.Structured["decisions"]!.AsArray().Select(item => item!["status"]!.GetValue<string>()));
        Assert.Contains("- S2: aprovado e concluído pela pessoa", reply.Text);
        Assert.Contains("só: S1.", reply.Text);
        Assert.DoesNotContain(tool.Info.Name, new[] { ProtocolMethods.ModernizationComplete });
    }

    // ---- o protocolo ----

    private static string Line(string method, JsonObject parameters, string? auth = null)
    {
        var envelope = new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters };
        if (auth is not null) envelope["auth"] = auth;
        return envelope.ToJsonString();
    }

    private EngineSession Session(ChannelAuthenticator? channels = null) =>
        new("test", workspace: _workspace, modernization: _modernization, modernizationPairs: _pairs, modernizationGates: _gates, channels: channels);

    private static string? Code(JsonObject response) => response["error"]?["code"]?.GetValue<string>();

    private JsonObject Target(string stepId = "S2") => new() { ["projectId"] = _projectId, ["stepId"] = stepId };

    [Fact]
    public void Concluir_e_so_da_pessoa_ler_os_portoes_e_aberto_e_nenhuma_ficha_do_Boot_oferece_os_dois()
    {
        Assert.Equal(MethodRoles.Person, MethodRoles.Required(ProtocolMethods.ModernizationComplete));
        Assert.Equal(MethodRoles.Open, MethodRoles.Required(ProtocolMethods.ModernizationGates));
        Assert.DoesNotContain(CapabilityCatalog.All, capability => capability.Methods.Intersect(ProtocolMethods.ModernizationGate).Any());
        Assert.Contains(ProtocolMethods.ModernizationGates, ProtocolMethods.Slow);
        Assert.Contains(ProtocolMethods.ModernizationComplete, ProtocolMethods.Slow);
    }

    [Fact]
    public async Task Nenhum_canal_de_agente_conclui_o_passo_mesmo_com_os_quatro_portoes_passando()
    {
        Write(Linked());
        Approve();
        Observe();
        var recorded = _decisions.List(_projectId).Count;
        var session = Session(ChannelAuthenticator.RequireCredential());
        session.Handle(Line("engine.hello", new JsonObject { ["protocol"] = new JsonArray(1), ["hostVersion"] = "teste" }, Credential));

        foreach (var (auth, actor) in new (string?, string?)[] { (null, null), (null, "person"), ("SENTINELA-credencial-errada-ccccccccccccccccccccccc", "person") })
        {
            var parameters = Target();
            if (actor is not null) parameters["actor"] = actor;
            Assert.Equal(ProtocolErrorCodes.ActorNotPermitted, Code((await session.HandleAsync(Line(ProtocolMethods.ModernizationComplete, parameters, auth), CancellationToken.None)).Response));
        }
        foreach (var who in new[] { ChannelIdentity.Boot, ChannelIdentity.Routine })
        {
            var refused = await Assert.ThrowsAsync<EngineException>(() =>
                session.DispatchInternalAsync(who, ProtocolMethods.ModernizationComplete, Target(), CancellationToken.None));
            Assert.Equal(ProtocolErrorCodes.ActorNotPermitted, refused.Code);
        }

        // A recusa vem antes de qualquer tratador: nada foi gravado, e o passo segue podendo ser concluído pela pessoa. Ler continua aberto.
        Assert.Equal(recorded, _decisions.List(_projectId).Count);
        Assert.All(_approvals.List(_projectId), approval => Assert.Null(approval.Completion));
        var read = (await session.HandleAsync(Line(ProtocolMethods.ModernizationGates, new JsonObject { ["projectId"] = _projectId }), CancellationToken.None)).Response;
        Assert.Null(Code(read));
        Assert.True(read["result"]!["gates"]!["steps"]![1]!["completable"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Pelo_protocolo_os_portoes_sao_lidos_e_a_pessoa_conclui()
    {
        Write(Linked());
        Approve();
        Observe();
        var session = Session();
        async Task<JsonObject> Call(string method, JsonObject parameters) => (await session.HandleAsync(Line(method, parameters), CancellationToken.None)).Response;

        var read = await Call(ProtocolMethods.ModernizationGates, new JsonObject { ["projectId"] = _projectId });
        var completed = await Call(ProtocolMethods.ModernizationComplete, Target());
        var again = await Call(ProtocolMethods.ModernizationComplete, Target());
        var unlinked = await Call(ProtocolMethods.ModernizationComplete, Target("S1"));

        Assert.Null(Code(read));
        var gates = read["result"]!["gates"]!;
        Assert.Equal(_pair.Id, gates["pairId"]!.GetValue<string>());
        Assert.Equal([ModernizationStepLinks.Unlinked, ModernizationStepLinks.Linked], gates["steps"]!.AsArray().Select(step => step!["link"]!.GetValue<string>()));
        Assert.Null(Code(completed));
        Assert.Equal(Entrar, completed["result"]!["modernization"]!["steps"]![1]!["completion"]!["capabilityId"]!.GetValue<string>());
        Assert.False(completed["result"]!["gates"]!["steps"]![1]!["completable"]!.GetValue<bool>());
        Assert.Equal((ModernizationService.StepCompleted, ModernizationGateService.StepUnlinked), (Code(again), Code(unlinked)));

        var decision = completed["result"]!["modernization"]!["steps"]![1]!["completion"]!["decisionId"]!.GetValue<string>();
        string Normalize(string text) => _decisions.List(_projectId).Aggregate(text, (current, item) => current.Replace(item.Id, item.Id == decision ? "dec-000000000003" : "dec-00000000000" + (item.Title.Contains("S1", StringComparison.Ordinal) ? "1" : "2")))
            // A impressão digital do passo com vínculo leva o id do par, que é novo a cada execução.
            .Replace(Plan().Steps[1].Fingerprint, "0000000000000002").Replace(_pair.Id, "pair-000000000001").Replace(_pair.LegacyProjectId, "p-000000000001").Replace(_projectId, "p-000000000002")
            .Replace(_modern.Root.Replace("\\", "\\\\"), "C:/projetos/moderno").Replace(_modern.Root.Replace('\\', '/'), "C:/projetos/moderno");
        ModernizationDestinationTests.Golden("modernization-gates.json", read["result"]!, Normalize);
        ModernizationDestinationTests.Golden("modernization-complete.json", completed["result"]!, Normalize);
    }
}
