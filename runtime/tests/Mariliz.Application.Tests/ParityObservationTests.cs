using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;
using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Boot;
using Mariliz.Application.Databases;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Network;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Assessment.Data;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Databases;
using Microsoft.Data.Sqlite;

namespace Mariliz.Application.Tests;

// Entrega 5.11: o comportamento observado de um par. Os cenários rodam de verdade nos dois lados pelo executor da avaliação do sistema, contra
// duas aplicações de mentira (uma por porta), e o desfecho é lido das duas execuções gravadas. Os projetos são pastas temporárias: não há par
// real nesta suíte.
public sealed class ParityObservationTests : IDisposable
{
    private const int LegacyPort = 3000;
    private const int ModernPort = 4000;
    private const string Credential = "SENTINELA-credencial-da-sessao-aaaaaaaaaaaaaaaa";
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 10, 0, 0, TimeSpan.Zero);

    private readonly TempProject _legacy = new();
    private readonly TempProject _modern = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly FakeClock _clock = new() { UtcNow = Now };
    private readonly TwoApps _apps = new();
    private readonly FakeBrowserDriver _browser = new();
    private readonly RunsThatMayRefuse _runs;
    private readonly DatabaseConnectionService _databases;
    private readonly TestDataService _data;
    private readonly ParitySpaceClientTests.FakeRuntime _runtime = new();
    private readonly FileAssessmentStore _assessments;
    private readonly QualityAssessmentService _quality;
    private readonly AssessmentExecutionService _executions;
    private readonly FileParityObservationStore _store;
    private readonly ModernizationPairService _pairs;
    private readonly ParityObservationReader _reader;
    private readonly ModernizationParityService _parity;
    private readonly ParityObservationService _service;
    private readonly ModernizationPair _pair;
    private string _states = "sem-declaracao";

    public ParityObservationTests()
    {
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(DataDir));
        var legacyId = _workspace.Authorize(_legacy.Root).Project!.ProjectId;
        var modernId = _workspace.Authorize(_modern.Root).Project!.ProjectId;
        var audit = new QuietAudit();
        var resolver = new Loopback();
        var secrets = new AssessmentSecrets(_clock);
        var guard = new NetworkScopeGuard(resolver);
        _assessments = new FileAssessmentStore(DataDir);
        _quality = new QualityAssessmentService(_workspace, new GitRepositoryReader(new InterceptingRunner()), _assessments, new EnvironmentPolicy(resolver),
            new EnvironmentChecker(guard, new Up(), _clock), secrets, _clock, audit);
        _runs = new RunsThatMayRefuse(new FileRunStore(DataDir));
        _databases = new DatabaseConnectionService(_workspace, new TestFilesFactory(), new FileDatabaseConnectionStore(DataDir), new MemoryVault(), _clock);
        _data = new TestDataService(_quality, _databases, new TestDataDatabase(), new FileAssessmentDataStore(DataDir), secrets, new AssessmentSecrets(_clock), _clock, audit).Protect();
        _executions = new AssessmentExecutionService(_quality, _assessments,
            new ScenarioExecutor(_browser, guard, _assessments, secrets, _clock, api: new ApiStepRunner(guard, _apps)),
            new RunTracker(), _runs, secrets, _clock, audit, _data);
        _store = new FileParityObservationStore(DataDir);
        var declarations = new FileParityDeclarationStore(DataDir);
        _runtime.Reply = request => request.Text("schema") switch
        {
            ParityStateWire.StartSchema => States(request),
            "ai.parity.match.start.v1" => With(request, ParityMatchClientTests.Ack("lido")),
            _ => With(request, ParitySpaceClientTests.Ack(request.Text("action") == ParityActions.Drop ? "apagado" : "pronto"))
        };
        _pairs = new ModernizationPairService(_workspace, new FileModernizationPairStore(DataDir), _clock, new ParitySpaceClient(_runtime, DataDir),
            new ParityMatchClient(_runtime, DataDir), declarations, _store);
        _reader = new ParityObservationReader(_store, _assessments, _executions.ActiveRun);
        _parity = new ModernizationParityService(_pairs, declarations, new ParityStateClient(_runtime, DataDir), _clock, _reader);
        _service = new ParityObservationService(_pairs, new ParityScenarioReader(_workspace, new LocalProjectFilesFactory()), _executions, _store, _reader, _clock, _parity);
        _pair = _pairs.Require(_pairs.Create(legacyId, modernId).Id);
    }

    private string DataDir => _legacy.DataDir;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _legacy.Dispose();
        _modern.Dispose();
    }

    // ---- as duas aplicações de mentira e os dublês que duas execuções em paralelo usam ao mesmo tempo ----

    // Uma aplicação por porta: o cenário vem na consulta do endereço, e o estado combinado decide a resposta. Verde responde 200, vermelho 500, e
    // o resto recusa a conexão (o cenário não roda naquele lado).
    private sealed class TwoApps : IApiTransport
    {
        public ConcurrentDictionary<(int Port, string Scenario), string> States { get; } = new();

        public ConcurrentQueue<Uri> Calls { get; } = new();

        // A aplicação de uma porta só responde depois de liberada: a execução daquele lado fica em curso enquanto o teste olha.
        public ConcurrentDictionary<int, TaskCompletionSource> Holds { get; } = new();

        public async Task<ApiTransportReply> SendAsync(ApiTransportRequest request, CancellationToken ct)
        {
            Calls.Enqueue(request.Url);
            if (Holds.TryGetValue(request.Url.Port, out var hold)) await hold.Task.WaitAsync(ct);
            return await Reply(request);
        }

        private Task<ApiTransportReply> Reply(ApiTransportRequest request)
        {
            var scenario = request.Url.Query.Replace("?cenario=", "", StringComparison.Ordinal);
            return States.GetValueOrDefault((request.Url.Port, scenario)) switch
            {
                ScenarioStates.Passed => Task.FromResult(FakeApiTransport.Json(200, "{}")),
                ScenarioStates.Failed => Task.FromResult(FakeApiTransport.Json(500, "{}")),
                _ => Task.FromException<ApiTransportReply>(new ApiTransportException(ApiTransportFailures.Refused))
            };
        }
    }

    private sealed class Loopback : IHostResolver
    {
        public Task<IReadOnlyList<IPAddress>> ResolveAsync(string host, CancellationToken ct) => Task.FromResult<IReadOnlyList<IPAddress>>([IPAddress.Loopback]);
    }

    private sealed class Up : IEnvironmentProbe
    {
        public Task<ProbeReply> GetAsync(Uri url, IPAddress address, CancellationToken ct) => Task.FromResult(new ProbeReply(200, null, false));
    }

    private sealed class QuietAudit : IAuditLog
    {
        public ConcurrentQueue<string> Actions { get; } = new();

        public void Record(string action, JsonObject detail) => Actions.Enqueue(action);
    }

    // O diário de execução de um projeto deixa de gravar: é assim que um lado falha ao começar depois de ter passado em toda a conferência.
    private sealed class RunsThatMayRefuse(IRunStore inner) : IRunStore
    {
        public string? RefuseFor { get; set; }

        public void SaveJournal(RunJournal journal)
        {
            if (journal.ProjectId == RefuseFor) throw new UnauthorizedAccessException("Arquivo somente leitura em C:\\dados-do-motor.");
            inner.SaveJournal(journal);
        }

        public RunJournal? LoadJournal(string projectId, string id) => inner.LoadJournal(projectId, id);
        public IReadOnlyList<RunJournal> ListJournals(string projectId) => inner.ListJournals(projectId);
        public IReadOnlyList<string> ListProjectIds() => inner.ListProjectIds();
        public IReadOnlyList<string> ListRunIds(string projectId) => inner.ListRunIds(projectId);
        public void SaveBackup(string projectId, string id, string relativePath, byte[] content) => inner.SaveBackup(projectId, id, relativePath, content);
        public byte[]? LoadBackup(string projectId, string id, string relativePath) => inner.LoadBackup(projectId, id, relativePath);
        public void AppendEvent(string projectId, string id, JsonObject evt) => inner.AppendEvent(projectId, id, evt);
        public IReadOnlyList<JsonObject> LoadEvents(string projectId, string id) => inner.LoadEvents(projectId, id);
    }

    // ---- o runtime de IA de mentira: as fixtures do contrato, com os ids do pedido ----

    private static JsonObject With(JsonObject request, JsonObject ack)
    {
        ack["parityId"] = request.Text("parityId");
        ack["pairId"] = request.Text("pairId");
        foreach (var role in new[] { ParityRoles.Legacy, ParityRoles.Modern })
            ack["sides"]![role]!["projectId"] = request["sides"]![role]!["projectId"]!.GetValue<string>();
        return ack;
    }

    private JsonObject States(JsonObject request)
    {
        var ack = With(request, ParityStateClientTests.Ack(_states));
        ack["cut"]!["limit"] = request["limit"]!.GetValue<int>();
        return ack;
    }

    private List<JsonObject> StateRequests() => [.. _runtime.Seen.Where(request => request.Text("schema") == ParityStateWire.StartSchema)];

    // ---- os cenários gravados no projeto moderno ----

    private sealed record Written(string Id, string Legacy, string Modern, string LegacyState, string ModernState);

    // O endereço é o fim do id da capacidade, depois do tipo da entrada: "page /painel/rotas" vira "/painel/rotas".
    private static string Route(string capability) => capability[(capability.LastIndexOf(" /", StringComparison.Ordinal) + 1)..].Replace("[id]", "1", StringComparison.Ordinal);

    private static JsonObject Scenario(Written item) => new()
    {
        ["id"] = item.Id,
        ["title"] = $"Cenário {item.Id}",
        ["legacy"] = item.Legacy,
        ["modern"] = item.Modern,
        ["routes"] = new JsonObject { ["legacy"] = $"{Route(item.Legacy)}?cenario={item.Id}", ["modern"] = $"{Route(item.Modern)}?cenario={item.Id}" },
        ["steps"] = new JsonArray(new JsonObject { ["kind"] = Quality.Assessment.StepKinds.Request, ["method"] = "GET", ["path"] = ParityScenarioContract.RouteMarker, ["status"] = 200 })
    };

    private JsonObject File_(params Written[] scenarios) => new()
    {
        ["contract"] = ParityScenarioContract.Version,
        ["pairId"] = _pair.Id,
        ["scenarios"] = new JsonArray([.. scenarios.Select(item => (JsonNode)Scenario(item))])
    };

    private string ScenariosPath => ParityScenarioProposals.PathIn(new LocalProjectFilesFactory().Open(_modern.Root));

    private void Write(JsonObject file) => _modern.Write(ScenariosPath, file.ToJsonString());

    private void Write(params Written[] scenarios)
    {
        foreach (var item in scenarios)
        {
            _apps.States[(LegacyPort, item.Id)] = item.LegacyState;
            _apps.States[(ModernPort, item.Id)] = item.ModernState;
        }
        Write(File_(scenarios));
    }

    private ParityScenarioProposal? Proposal() => ParityScenarioProposals.Read(new LocalProjectFilesFactory().Open(_modern.Root), _pair.Id);

    private IReadOnlyList<string> Codes() => [.. Proposal()!.Problems.Select(problem => problem.Code)];

    // ---- a observação ----

    private async Task<string> NewAssessment(string projectId, int port) =>
        (await _quality.CreateAsync(projectId, new EnvironmentInput(EnvironmentKinds.Local, $"http://localhost:{port}", [], [], false), CancellationToken.None)).Assessment.Id;

    private async Task<(string Legacy, string Modern)> NewAssessments() =>
        (await NewAssessment(_pair.LegacyProjectId, LegacyPort), await NewAssessment(_pair.ModernProjectId, ModernPort));

    private static readonly string[] NotStarted = [ParitySideCodes.ExecutionMissing, ParitySideCodes.OtherExecution];

    // Espera as duas execuções que a observação iniciou gravarem o resultado final: antes do primeiro registro o lado aparece sem execução.
    private async Task<ParityObservationView> Finished()
    {
        var limit = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            var view = _reader.Latest(_pair)!;
            if (view.State == ParityObservationStates.Finished && !view.Scenarios.Any(item => NotStarted.Contains(item.Legacy.Code) || NotStarted.Contains(item.Modern.Code))) return view;
            Assert.True(DateTime.UtcNow < limit, "A execução dos cenários não terminou em 30 segundos.");
            await Task.Delay(20);
        }
    }

    // O resultado gravado passa a "finished" um instante antes de a execução liberar a avaliação: quem manda outra logo em seguida espera.
    private static async Task<T> WhenFree<T>(Func<T> act)
    {
        var limit = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            try
            {
                return act();
            }
            catch (EngineException busy) when (busy.Code == EngineErrors.RunInProgress().Code && DateTime.UtcNow < limit)
            {
                await Task.Delay(20);
            }
        }
    }

    private async Task<ParityObservationView> Observe((string Legacy, string Modern)? assessments = null)
    {
        var (legacy, modern) = assessments ?? await NewAssessments();
        await WhenFree(() => _service.Observe(_pair.Id, _service.Read(_pair.Id).Scenarios!.Hash!, legacy, modern, []));
        return await Finished();
    }

    private static readonly Written Agree = new("entrar", "page /entrar", "page /entrar", ScenarioStates.Passed, ScenarioStates.Passed);
    private static readonly Written Diverge = new("painel", "page /painel", "page /painel", ScenarioStates.Passed, ScenarioStates.Failed);

    // ---- o gabarito, escrito antes do código ----

    private static JsonObject Truth() =>
        (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(ContractFiles.Root, "intelligence", "evaluations", "datasets", "parity-corpus", "observed.json")))!;

    [Fact]
    public async Task Os_cenarios_do_gabarito_rodam_nos_dois_lados_e_o_desfecho_e_os_fatos_saem_como_escritos()
    {
        var truth = Truth();
        var expected = truth["scenarios"]!.AsArray().Select(item => item!.AsObject()).ToList();
        Write([.. expected.Select(item => new Written(
            item.Text("id"), item.Text("legacy"), item.Text("modern"), item["sides"]!["legacy"]!.GetValue<string>(), item["sides"]!["modern"]!.GetValue<string>()))]);

        var view = await Observe();

        Assert.Equal(ParityObservationStates.Finished, view.State);
        Assert.Equal(
            expected.Select(item => (item.Text("id"), item["sides"]!["legacy"]!.GetValue<string>(), item["sides"]!["modern"]!.GetValue<string>(), item.Text("outcome"), item["reason"]?.GetValue<string>())),
            view.Scenarios.Select(item => (item.Id, item.Legacy.State, item.Modern.State, item.Outcome, item.Reason)));
        Assert.Equal(
            truth["observations"]!.AsArray().Select(item => new ParityObservedFact(
                item!["legacy"]!.GetValue<string>(), item["modern"]!.GetValue<string>(), item["passed"]!.GetValue<int>(), item["failed"]!.GetValue<int>())),
            view.Facts);
        // Dez cenários: cinco concordam, dois divergem e três ficam sem dado, e nenhum "Sem dado" entra em fato.
        Assert.Equal(new ParityObservationTotals(5, 2, 3), view.Totals);
        Assert.Equal(7, view.Facts.Sum(fact => fact.Passed + fact.Failed));
        Assert.Equal(["observed_scope", "environment_version_unknown", "scenarios_without_data"], view.BlindSpots.Select(spot => spot.Kind));
        // Cada lado rodou os mesmos dez cenários, cada um no endereço daquele lado.
        Assert.Equal((10, 10), (_apps.Calls.Count(url => url.Port == LegacyPort), _apps.Calls.Count(url => url.Port == ModernPort)));
        Assert.Contains(_apps.Calls, url => url.Port == LegacyPort && url.AbsolutePath == "/painel/rotas");
        Assert.Contains(_apps.Calls, url => url.Port == ModernPort && url.AbsolutePath == "/logistica");
    }

    // ---- a derivação: o que o gabarito não produz de forma estável ----

    private static readonly ParityObservation Link = new(
        ParityObservation.Version, "pob-000000000001", "pair-dddddddddddd", 1, new string('a', 64), [new ParityObservedScenario("a", "A", "capability:legado", "capability:moderno")],
        new ParityObservedSide("p-aaaaaaaaaaaa", "qa-000000000001", "plano-do-legado", "run-legado"), new ParityObservedSide("p-bbbbbbbbbbbb", "qa-000000000002", "plano-do-moderno", "run-moderno"),
        ApprovalOrigins.Person, Now);

    private static ExecutionRecord Execution(string runId, string scenarioState, string state = ExecutionStates.Finished, string scenarioId = "a")
    {
        ScenarioResult[] scenarios = [new ScenarioResult(scenarioId, "A", scenarioState, null, null, [], [], [])];
        return new ExecutionRecord("quality.execution.v1", "qa-000000000001", runId, "plano", state, Now, Now, null, scenarios, ExecutionTotals.Of(scenarios), []);
    }

    private static ParityScenarioOutcome Derived(ExecutionRecord? legacy, ExecutionRecord? modern) =>
        Assert.Single(ParityObservationReading.Derive(Link, legacy, modern).Scenarios);

    private static ExecutionRecord Green(bool modern = false) => Execution(modern ? "run-moderno" : "run-legado", ScenarioStates.Passed);

    [Theory]
    [InlineData(ScenarioStates.Inconclusive)]
    [InlineData(ScenarioStates.NotRun)]
    [InlineData(ScenarioStates.Blocked)]
    [InlineData("estado-que-o-leitor-nao-conhece")]
    public void O_que_o_juiz_nao_deu_como_verde_nem_vermelho_e_sem_dado_e_nunca_reprovacao(string state)
    {
        var view = ParityObservationReading.Derive(Link, Green(), Execution("run-moderno", state));

        var scenario = Assert.Single(view.Scenarios);
        Assert.Equal((ParityOutcomes.NoData, ParityNoDataReasons.ModernNotObserved), (scenario.Outcome, scenario.Reason));
        Assert.Equal(ParitySideStates.Executed.Contains(state) ? state : ParitySideStates.Inconclusive, scenario.Modern.State);
        Assert.Empty(view.Facts);
        Assert.Equal(new ParityObservationTotals(0, 0, 1), view.Totals);
    }

    [Fact]
    public void Sem_execucao_com_a_de_outra_rodada_ou_sem_o_cenario_o_lado_fica_sem_dado_com_o_motivo()
    {
        var absent = Derived(null, Green(modern: true));
        var otherRun = Derived(Execution("run-de-antes", ScenarioStates.Passed), Green(modern: true));
        var noScenario = Derived(Green(), Execution("run-moderno", ScenarioStates.Passed, scenarioId: "outro"));
        var neither = Derived(null, null);

        Assert.Equal((ParitySideStates.Missing, ParitySideCodes.ExecutionMissing, ParityNoDataReasons.LegacyNotObserved), (absent.Legacy.State, absent.Legacy.Code, absent.Reason));
        // O verde gravado na avaliação é de outra execução, com o mesmo plano ou não: não é o dos cenários observados.
        Assert.Equal((ParitySideStates.Missing, ParitySideCodes.OtherExecution, ParityOutcomes.NoData), (otherRun.Legacy.State, otherRun.Legacy.Code, otherRun.Outcome));
        Assert.Equal((ParitySideStates.Missing, ParitySideCodes.ScenarioMissing, ParityNoDataReasons.ModernNotObserved), (noScenario.Modern.State, noScenario.Modern.Code, noScenario.Reason));
        Assert.Equal(ParityNoDataReasons.NeitherObserved, neither.Reason);
    }

    [Fact]
    public void O_resultado_parcial_de_uma_execucao_em_andamento_nao_conta()
    {
        var view = ParityObservationReading.Derive(Link, Green(), Execution("run-moderno", ScenarioStates.Passed, ExecutionStates.Running));

        Assert.Equal(ParityObservationStates.Running, view.State);
        Assert.Equal((ParitySideStates.Running, ParityOutcomes.NoData), (view.Scenarios[0].Modern.State, view.Scenarios[0].Outcome));
        Assert.Empty(view.Facts);
    }

    [Fact]
    public void Entre_o_pedido_e_o_primeiro_registro_o_lado_com_a_execucao_em_curso_aparece_em_andamento()
    {
        // O legado ainda não gravou nada, e o moderno guarda o resultado de uma execução anterior: os dois estão rodando a que a observação iniciou.
        var known = ParityObservationReading.Derive(Link, null, Execution("run-de-antes", ScenarioStates.Passed), legacyActive: true, modernActive: true);
        // Quem não sabe da execução em curso (o processo que só lê o disco) vê o mesmo instante como sem execução.
        var unknown = ParityObservationReading.Derive(Link, null, Execution("run-de-antes", ScenarioStates.Passed));
        // A execução em curso de outra rodada não muda um resultado já gravado desta.
        var finished = ParityObservationReading.Derive(Link, Green(), Green(modern: true), legacyActive: true, modernActive: true);

        Assert.Equal(ParityObservationStates.Running, known.State);
        Assert.Equal((ParitySideStates.Running, ParitySideStates.Running, ParityOutcomes.NoData), (known.Scenarios[0].Legacy.State, known.Scenarios[0].Modern.State, known.Scenarios[0].Outcome));
        Assert.Empty(known.Facts);
        Assert.Equal(ParityObservationStates.Finished, unknown.State);
        Assert.Equal((ParitySideCodes.ExecutionMissing, ParitySideCodes.OtherExecution), (unknown.Scenarios[0].Legacy.Code, unknown.Scenarios[0].Modern.Code));
        Assert.Equal((ParityObservationStates.Finished, ParityOutcomes.Agree), (finished.State, finished.Scenarios[0].Outcome));
    }

    [Theory]
    [InlineData(ScenarioStates.Passed, ScenarioStates.Passed, ParityOutcomes.Agree, null, 1, 0)]
    [InlineData(ScenarioStates.Passed, ScenarioStates.Failed, ParityOutcomes.Diverge, null, 0, 1)]
    [InlineData(ScenarioStates.Failed, ScenarioStates.Passed, ParityOutcomes.Diverge, null, 0, 1)]
    [InlineData(ScenarioStates.Failed, ScenarioStates.Failed, ParityOutcomes.NoData, ParityNoDataReasons.BothFailed, 0, 0)]
    public void So_verde_nos_dois_concorda_e_so_verde_num_e_vermelho_no_outro_diverge(string legacy, string modern, string outcome, string? reason, int passed, int failed)
    {
        var view = ParityObservationReading.Derive(Link, Execution("run-legado", legacy), Execution("run-moderno", modern));

        Assert.Equal((outcome, reason), (view.Scenarios[0].Outcome, view.Scenarios[0].Reason));
        Assert.Equal(passed + failed == 0 ? [] : [new ParityObservedFact("capability:legado", "capability:moderno", passed, failed)], view.Facts);
        Assert.DoesNotContain(typeof(ParityObservationView).GetProperties(), property => property.PropertyType == typeof(double) || property.PropertyType == typeof(decimal));
    }

    // ---- os cenários: o que o Spock confere antes de a pessoa mandar executar ----

    [Fact]
    public void Sem_arquivo_nao_ha_cenarios_e_o_arquivo_valido_vira_um_plano_por_lado()
    {
        Assert.Null(Proposal());

        Write(new Written("rotas", "page /painel/rotas", "page /logistica", ScenarioStates.Passed, ScenarioStates.Passed));
        var proposal = Proposal()!;

        Assert.True(proposal.Valid, string.Join("; ", proposal.Problems.Select(problem => $"{problem.Code} {problem.Where}")));
        Assert.Equal(64, proposal.Hash!.Length);
        // Os mesmos passos nos dois lados: só o endereço de entrada muda.
        Assert.Equal("/painel/rotas?cenario=rotas", proposal.LegacyPlan!.Scenarios[0].Steps[0].Path);
        Assert.Equal("/logistica?cenario=rotas", proposal.ModernPlan!.Scenarios[0].Steps[0].Path);
        Assert.Equal(proposal.LegacyPlan.Scenarios[0].Steps[0] with { Path = null }, proposal.ModernPlan.Scenarios[0].Steps[0] with { Path = null });
        Assert.EndsWith("/parity-scenarios.json", proposal.Path, StringComparison.Ordinal);
    }

    [Fact]
    public void O_hash_muda_com_o_passo_e_com_o_par_de_capacidades_e_nao_com_o_titulo()
    {
        var item = new Written("rotas", "page /painel/rotas", "page /logistica", ScenarioStates.Passed, ScenarioStates.Passed);
        Write(item);
        var first = Proposal()!.Hash;
        Write(item with { Modern = "page /logistica/rotas" });
        var otherCapability = Proposal()!.Hash;
        var file = File_(item);
        file["scenarios"]![0]!["steps"]![0]!["status"] = 204;
        Write(file);
        var otherStep = Proposal()!.Hash;
        Write(item);

        Assert.Equal(first, Proposal()!.Hash);
        Assert.NotEqual(first, otherCapability);
        Assert.NotEqual(first, otherStep);
    }

    // ---- o caminho de cada lado: passos só do legado ou só do moderno, antes dos comuns ----

    private const string Heading = """{ "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Rotas do dia" } }""";

    // O legado chega à tela por um item de menu e o moderno abre direto: o que o cenário afirma é igual nos dois.
    private JsonObject OwnPaths(string contract = ParityScenarioContract.Version) => (JsonObject)JsonNode.Parse($$"""
        {
          "contract": "{{contract}}", "pairId": "{{_pair.Id}}",
          "scenarios": [ {
            "id": "rotas", "title": "Ver as rotas do dia", "legacy": "page /painel/rotas", "modern": "page /logistica",
            "routes": { "legacy": "/painel", "modern": "/logistica" },
            "sideSteps": {
              "legacy": [
                { "kind": "open", "path": "{{ParityScenarioContract.RouteMarker}}" },
                { "kind": "click", "target": { "by": "role", "role": "link", "value": "Rotas" } } ],
              "modern": [ { "kind": "open", "path": "{{ParityScenarioContract.RouteMarker}}" } ]
            },
            "steps": [ {{Heading}} ]
          } ]
        }
        """)!;

    [Fact]
    public void O_caminho_de_cada_lado_entra_na_frente_e_o_que_o_cenario_afirma_e_igual_nos_dois()
    {
        Write(OwnPaths());
        var proposal = Proposal()!;

        Assert.True(proposal.Valid, string.Join("; ", proposal.Problems.Select(problem => $"{problem.Code} {problem.Where}")));
        Assert.Equal(ParityScenarioContract.Version, proposal.Set!.Contract);
        var legacy = proposal.LegacyPlan!.Scenarios[0].Steps;
        var modern = proposal.ModernPlan!.Scenarios[0].Steps;
        Assert.Equal([Quality.Assessment.StepKinds.Open, Quality.Assessment.StepKinds.Click, Quality.Assessment.StepKinds.WaitVisible], legacy.Select(step => step.Kind));
        Assert.Equal([Quality.Assessment.StepKinds.Open, Quality.Assessment.StepKinds.WaitVisible], modern.Select(step => step.Kind));
        Assert.Equal(("/painel", "/logistica"), (legacy[0].Path, modern[0].Path));
        Assert.Equal((2, 1), (proposal.Set.Scenarios[0].OwnSteps(ParityRoles.Legacy), proposal.Set.Scenarios[0].OwnSteps(ParityRoles.Modern)));
        // Tirando o caminho de cada lado, sobra o mesmo: todas as expectativas, na mesma ordem.
        Assert.Equal(legacy.Skip(2), modern.Skip(1));
        Assert.All(legacy.Take(2).Concat(modern.Take(1)), step => Assert.False(Quality.Assessment.StepKinds.IsExpectation(step.Kind)));
    }

    [Fact]
    public void O_hash_muda_com_um_passo_de_um_lado_so()
    {
        Write(OwnPaths());
        var first = Proposal()!.Hash;
        var file = OwnPaths();
        file["scenarios"]![0]!["sideSteps"]!["legacy"]![1]!["target"]!["value"] = "Rotas de hoje";
        Write(file);

        Assert.NotEqual(first, Proposal()!.Hash);
    }

    public static TheoryData<string, string, string, Action<JsonObject>> RefusedPaths => new()
    {
        { "expectativa no caminho de um lado", ParityScenarioProblems.SideSteps, "scenarios[0].sideSteps.legacy[2]", file => file["scenarios"]![0]!["sideSteps"]!["legacy"]!.AsArray().Add(JsonNode.Parse(Heading)) },
        { "requisição no caminho de um lado", ParityScenarioProblems.SideSteps, "scenarios[0].sideSteps.modern[1]", file => file["scenarios"]![0]!["sideSteps"]!["modern"]!.AsArray().Add(
            new JsonObject { ["kind"] = Quality.Assessment.StepKinds.Request, ["method"] = "GET", ["path"] = "/api/rotas", ["status"] = 200 }) },
        { "caminho no arquivo da versão anterior", ParityScenarioProblems.SideSteps, "scenarios[0].sideSteps", file => file["contract"] = ParityScenarioContract.Previous },
        { "caminho declarado e vazio", ParityScenarioProblems.SideSteps, "scenarios[0].sideSteps", file =>
        {
            // Sem o caminho, cada lado abre a tela pelos passos comuns: o que sobra de errado é só o sideSteps vazio.
            file["scenarios"]![0]!["sideSteps"] = new JsonObject { ["legacy"] = new JsonArray() };
            file["scenarios"]![0]!["steps"]!.AsArray().Insert(0, new JsonObject { ["kind"] = Quality.Assessment.StepKinds.Open, ["path"] = ParityScenarioContract.RouteMarker });
        } },
        { "campo desconhecido no caminho", ParityScenarioProblems.Unreadable, "$.scenarios[0].sideSteps", file => file["scenarios"]![0]!["sideSteps"]!["both"] = new JsonArray() },
        // O validador vê o plano de cada lado montado: o lugar do problema volta para o campo do arquivo.
        { "passo do caminho fora do vocabulário", PlanProblems.StepField, "scenarios[0].sideSteps.legacy[1]", file => file["scenarios"]![0]!["sideSteps"]!["legacy"]![1]!.AsObject().Remove("target") },
        { "passo comum fora do vocabulário", PlanProblems.StepField, "scenarios[0].steps[0]", file => file["scenarios"]![0]!["steps"]![0]!.AsObject().Remove("target") }
    };

    [Theory]
    [MemberData(nameof(RefusedPaths))]
    public void O_caminho_de_um_lado_so_leva_passo_de_acao_e_o_problema_diz_o_campo_do_arquivo(string what, string code, string where, Action<JsonObject> change)
    {
        var file = OwnPaths();
        change(file);
        Write(file);

        var proposal = Proposal()!;

        Assert.False(proposal.Valid, what);
        Assert.Null(proposal.Hash);
        Assert.Contains(proposal.Problems, problem => problem.Code == code && problem.Where.StartsWith(where, StringComparison.Ordinal));
        Assert.Equal(proposal.Problems.Count, proposal.Problems.Distinct().Count());
    }

    [Fact]
    public void O_arquivo_da_versao_anterior_continua_aceito_como_esta()
    {
        var previous = File_(Agree);
        previous["contract"] = ParityScenarioContract.Previous;
        Write(previous);
        var old = Proposal()!;
        Write(Agree);
        var current = Proposal()!;

        Assert.True(old.Valid, string.Join("; ", old.Problems.Select(problem => $"{problem.Code} {problem.Where}")));
        Assert.Equal(ParityScenarioContract.Previous, old.Set!.Contract);
        // Os mesmos planos nos dois lados; só o contrato declarado separa os dois arquivos, e ele entra no hash.
        Assert.Equal(current.LegacyPlan!.Scenarios[0].Steps, old.LegacyPlan!.Scenarios[0].Steps);
        Assert.Equal(current.ModernPlan!.Scenarios[0].Steps, old.ModernPlan!.Scenarios[0].Steps);
        Assert.NotEqual(current.Hash, old.Hash);
    }

    [Fact]
    public async Task Um_lado_roda_o_caminho_dele_e_os_dois_sao_julgados_pela_mesma_expectativa()
    {
        // O legado abre uma página antes da requisição; o moderno faz só a requisição. A expectativa (a resposta 200) é a mesma nos dois.
        var file = File_(Agree);
        file["scenarios"]![0]!["sideSteps"] = new JsonObject { ["legacy"] = new JsonArray(new JsonObject { ["kind"] = Quality.Assessment.StepKinds.Open, ["path"] = "/menu" }) };
        _apps.States[(LegacyPort, Agree.Id)] = ScenarioStates.Passed;
        _apps.States[(ModernPort, Agree.Id)] = ScenarioStates.Passed;
        Write(file);

        var view = await Observe();

        Assert.Equal((ParityOutcomes.Agree, new ParityObservationTotals(1, 0, 0)), (view.Scenarios[0].Outcome, view.Totals));
        // Só o legado abriu página, e só com o passo dele: a requisição comum não passa pelo navegador.
        var page = Assert.Single(_browser.Pages);
        Assert.Equal([Quality.Assessment.StepKinds.Open], page.Steps.Select(step => step.Kind));
        Assert.Equal((1, 1), (_apps.Calls.Count(url => url.Port == LegacyPort), _apps.Calls.Count(url => url.Port == ModernPort)));
    }

    public static TheoryData<string, string, Action<JsonObject>> Refused => new()
    {
        { "contrato de outra versão", ParityScenarioProblems.Contract, file => file["contract"] = "parity.scenarios.v3" },
        { "arquivo de outro par", ParityScenarioProblems.Pair, file => file["pairId"] = "pair-eeeeeeeeeeee" },
        { "sem cenário", ParityScenarioProblems.Empty, file => file["scenarios"] = new JsonArray() },
        { "campo desconhecido", ParityScenarioProblems.Unreadable, file => file["scenarios"]![0]!["expected"] = "passed" },
        { "resultado escrito pelo agente", ParityScenarioProblems.Unreadable, file => file["results"] = new JsonArray() },
        { "sem a capacidade do moderno", ParityScenarioProblems.Capability, file => file["scenarios"]![0]!["modern"] = " " },
        { "marcador sem o endereço dos dois lados", ParityScenarioProblems.Route, file => file["scenarios"]![0]!.AsObject().Remove("routes") },
        { "endereço de um lado só", ParityScenarioProblems.Route, file => file["scenarios"]![0]!["routes"]!["modern"] = "" },
        { "marcador no meio do endereço", ParityScenarioProblems.Route, file => file["scenarios"]![0]!["steps"]![0]!["path"] = "/api" + ParityScenarioContract.RouteMarker },
        { "endereços declarados sem uso", ParityScenarioProblems.Route, file => file["scenarios"]![0]!["steps"]![0]!["path"] = "/entrar" },
        { "escrita não declarada", PlanProblems.ApiWriteNotDeclared, file => file["scenarios"]![0]!["steps"]![0]!["method"] = "POST" }
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public void Arquivo_fora_do_contrato_e_recusado_inteiro_com_o_codigo(string what, string code, Action<JsonObject> change)
    {
        var file = File_(Agree);
        change(file);
        Write(file);

        var proposal = Proposal()!;

        Assert.False(proposal.Valid, what);
        Assert.Contains(code, Codes());
        Assert.Null(proposal.Hash);
        Assert.Null(proposal.LegacyPlan);
        // O problema que os dois lados têm igual é dito uma vez.
        Assert.Equal(proposal.Problems.Count, proposal.Problems.Distinct().Count());
    }

    // ---- o ato de observar: só a pessoa, e só o que ela viu ----

    [Fact]
    public async Task Observar_grava_o_vinculo_com_autor_e_data_e_nao_guarda_resultado()
    {
        Write(Agree, Diverge);
        var assessments = await NewAssessments();

        var view = await Observe(assessments);

        var link = Assert.Single(_store.List(_pair.Id));
        Assert.Matches("^pob-[0-9a-f]{12}$", link.Id);
        Assert.Equal((1, ApprovalOrigins.Person, Now), (link.Sequence, link.Author, link.RequestedAt));
        Assert.Equal((assessments.Legacy, assessments.Modern), (link.Legacy.AssessmentId, link.Modern.AssessmentId));
        Assert.Equal((_pair.LegacyProjectId, _pair.ModernProjectId), (link.Legacy.ProjectId, link.Modern.ProjectId));
        Assert.Equal(["entrar", "painel"], link.Scenarios.Select(scenario => scenario.Id));
        // O arquivo do vínculo não tem estado nem desfecho de cenário: o resultado é lido das duas execuções.
        var stored = File.ReadAllText(Path.Combine(DataDir, "parity-observations", _pair.Id, link.Id + ".json"));
        Assert.DoesNotContain("passed", stored, StringComparison.Ordinal);
        Assert.DoesNotContain("outcome", stored, StringComparison.Ordinal);
        Assert.Equal(new ParityObservationTotals(1, 1, 0), view.Totals);
        Assert.True(_service.Read(_pair.Id).Current);
        // Cada lado guarda o plano e a execução na avaliação dele, e o vínculo aponta o plano e a execução que iniciou.
        var legacyRun = _assessments.FindExecution(_pair.LegacyProjectId, assessments.Legacy)!;
        var modernRun = _assessments.FindExecution(_pair.ModernProjectId, assessments.Modern)!;
        Assert.Equal((link.Legacy.PlanHash, link.Legacy.RunId), (legacyRun.PlanHash, legacyRun.RunId));
        Assert.Equal((link.Modern.PlanHash, link.Modern.RunId), (modernRun.PlanHash, modernRun.RunId));
    }

    [Fact]
    public async Task Sem_cenarios_validos_ou_com_o_arquivo_mudado_nada_roda_e_nada_e_gravado()
    {
        var (legacy, modern) = await NewAssessments();

        var missing = Assert.Throws<EngineException>(() => _service.Observe(_pair.Id, new string('a', 64), legacy, modern, []));
        Write(Agree);
        var seen = Proposal()!.Hash!;
        Write(Agree, Diverge);
        var changed = Assert.Throws<EngineException>(() => _service.Observe(_pair.Id, seen, legacy, modern, []));
        var broken = File_(Agree);
        broken["results"] = new JsonArray();
        Write(broken);
        var invalid = Assert.Throws<EngineException>(() => _service.Observe(_pair.Id, seen, legacy, modern, []));

        Assert.Equal(
            (ParityObservationService.ScenariosMissing, ParityObservationService.ScenariosChanged, ParityObservationService.ScenariosInvalid),
            (missing.Code, changed.Code, invalid.Code));
        Assert.Empty(_store.List(_pair.Id));
        Assert.Empty(_apps.Calls);
        Assert.Null(_assessments.FindExecution(_pair.LegacyProjectId, legacy));
        Assert.Null(_service.Read(_pair.Id).Observation);
    }

    // ---- o segundo lado: ou os dois começam, ou nenhum fica rodando ----

    private const string OtherPlan = """
        { "contract": "quality.plan.v1", "scenarios": [ { "id": "outro", "title": "Outro plano", "steps": [ { "kind": "request", "method": "GET", "path": "/entrar?cenario=entrar", "status": 200 } ] } ] }
        """;

    private static async Task Until(Func<bool> done)
    {
        var limit = DateTime.UtcNow.AddSeconds(30);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < limit, "A condição esperada não chegou em 30 segundos.");
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task Se_o_moderno_nao_pode_comecar_nenhum_lado_roda_e_o_erro_diz_o_lado()
    {
        Write(Agree);
        var (legacy, modern) = await NewAssessments();
        // Outra avaliação do projeto moderno está executando: a aplicação dele só responde quando o teste libera.
        var busy = await NewAssessment(_pair.ModernProjectId, ModernPort);
        var hold = _apps.Holds[ModernPort] = new TaskCompletionSource();
        var other = _executions.Start(_pair.ModernProjectId, busy, _executions.SetPlan(_pair.ModernProjectId, busy, JsonNode.Parse(OtherPlan)).Stored!.Hash, []);

        var refused = Assert.Throws<EngineException>(() => _service.Observe(_pair.Id, Proposal()!.Hash!, legacy, modern, []));
        hold.SetResult();
        await other.Completion!.WaitAsync(TimeSpan.FromSeconds(30));

        // O código é o da recusa original, e o texto diz qual lado e que o outro não rodou.
        Assert.Equal(EngineErrors.RunInProgress().Code, refused.Code);
        Assert.Contains("moderno", refused.Message, StringComparison.Ordinal);
        Assert.Contains("Nada foi executado em nenhum dos lados", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_apps.Calls, url => url.Port == LegacyPort);
        Assert.Null(_assessments.FindExecution(_pair.LegacyProjectId, legacy));
        Assert.Empty(_store.List(_pair.Id));
    }

    [Fact]
    public async Task Se_o_moderno_falha_ao_comecar_depois_do_legado_o_legado_e_interrompido_e_nada_e_gravado()
    {
        Write(Agree);
        var (legacy, modern) = await NewAssessments();
        _apps.Holds[LegacyPort] = new TaskCompletionSource();
        _runs.RefuseFor = _pair.ModernProjectId;

        var failed = Assert.Throws<EngineException>(() => _service.Observe(_pair.Id, Proposal()!.Hash!, legacy, modern, []));
        await Until(() => _executions.ActiveRun(legacy) is null);

        Assert.Equal(ParityObservationService.SecondSideNotStarted, failed.Code);
        Assert.Contains("A do legado foi interrompida", failed.Message, StringComparison.Ordinal);
        // O texto de uma falha de disco não vai para a pessoa.
        Assert.DoesNotContain("dados-do-motor", failed.Message, StringComparison.Ordinal);
        Assert.Empty(_store.List(_pair.Id));
        Assert.Null(_service.Read(_pair.Id).Observation);
        Assert.NotEqual(ExecutionStates.Finished, _assessments.FindExecution(_pair.LegacyProjectId, legacy)?.State);
        Assert.Null(_assessments.FindExecution(_pair.ModernProjectId, modern));
        // O legado ficou livre: a pessoa manda de novo e a observação acontece.
        _runs.RefuseFor = null;
        _apps.Holds.Clear();
        Assert.Equal(new ParityObservationTotals(1, 0, 0), (await Observe((legacy, modern))).Totals);
    }

    // ---- os dados de teste: a aprovação de cada lado, como a avaliação do sistema a pede ----

    private string ModernDatabase => Path.Combine(_modern.Root, "db", "dev.sqlite");

    private long Customers()
    {
        using var connection = new SqliteConnection($"Data Source={ModernDatabase};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM customers";
        return (long)command.ExecuteScalar()!;
    }

    // A avaliação do moderno ganha um banco marcado como de teste e um plano de dados com uma linha a criar.
    private async Task<StoredDataPlan> ModernDataPlan(string assessmentId)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ModernDatabase)!);
        using (var connection = new SqliteConnection($"Data Source={ModernDatabase};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE customers (id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL)";
            command.ExecuteNonQuery();
        }
        _databases.Save(_pair.ModernProjectId, new DatabaseInput("local", "sqlite", false, "db/dev.sqlite", null, "", null, "", "", ""));
        _data.SetTarget(_pair.ModernProjectId, assessmentId, "local", true, DataIsolation.Database, "banco so de teste");
        var submission = await _data.SetPlanAsync(_pair.ModernProjectId, assessmentId, new JsonObject
        {
            ["contract"] = DataContract.Version,
            ["operations"] = new JsonArray(new JsonObject
            {
                ["id"] = "c1", ["kind"] = "insert", ["table"] = "customers",
                ["fields"] = new JsonArray(new JsonObject { ["column"] = "name", ["value"] = new JsonObject { ["kind"] = "literal", ["value"] = "Cliente sintetico" } })
            })
        }, CancellationToken.None);
        Assert.True(submission.Accepted, string.Join("; ", submission.Problems.Select(problem => $"{problem.Code} {problem.Where}")));
        return submission.Stored!;
    }

    [Fact]
    public async Task O_plano_de_dados_de_um_lado_pede_a_aprovacao_dele_e_sem_ela_nenhum_lado_roda()
    {
        // O banco só se configura num projeto com id gravado na declaração.
        _modern.Write(HarnessNaming.Spock.Declaration, "schema: 1\nproject:\n  id: spk-01M7GTEK00ABCDEFGHJKMNPQRS\n  name: moderno\nimplementationModel: mariliz\naiEnvironment: claude-code\n");
        Write(Agree);
        var (legacy, modern) = await NewAssessments();
        var dataPlan = await ModernDataPlan(modern);
        var hash = Proposal()!.Hash!;

        var unapproved = Assert.Throws<EngineException>(() => _service.Observe(_pair.Id, hash, legacy, modern, []));
        var otherPlan = Assert.Throws<EngineException>(() => _service.Observe(_pair.Id, hash, legacy, modern, [], new ParityDataApprovals(null, new DataApproval(new string('0', 64), false))));
        // A aprovação dada ao lado errado não vale para o outro.
        var wrongSide = Assert.Throws<EngineException>(() => _service.Observe(_pair.Id, hash, legacy, modern, [], new ParityDataApprovals(new DataApproval(dataPlan.Hash, false), null)));

        Assert.Equal((DataErrors.PlanNotApproved, DataErrors.PlanChanged, DataErrors.PlanNotApproved), (unapproved.Code, otherPlan.Code, wrongSide.Code));
        Assert.All(new[] { unapproved, otherPlan, wrongSide }, refused => Assert.Contains("A avaliação do moderno não pode executar agora", refused.Message, StringComparison.Ordinal));
        Assert.Empty(_apps.Calls);
        Assert.Empty(_store.List(_pair.Id));
        Assert.Null(_assessments.FindExecution(_pair.LegacyProjectId, legacy));
        Assert.Equal(0, Customers());

        _service.Observe(_pair.Id, hash, legacy, modern, [], new ParityDataApprovals(null, new DataApproval(dataPlan.Hash, false)));
        var view = await Finished();
        await Until(() => _executions.ActiveRun(modern) is null);

        // O vínculo guarda qual plano de dados a pessoa aprovou em cada lado, e o lado sem plano de dados fica sem.
        var link = Assert.Single(_store.List(_pair.Id));
        Assert.Equal((null, dataPlan.Hash), (link.Legacy.DataPlanHash, link.Modern.DataPlanHash));
        Assert.Equal((null, dataPlan.Hash), (view.Legacy.DataPlanHash, view.Modern.DataPlanHash));
        Assert.Equal(new ParityObservationTotals(1, 0, 0), view.Totals);
        // A linha foi criada para a execução e limpa no fim, como em qualquer execução da avaliação do sistema.
        var inventory = _data.FindInventory(_pair.ModernProjectId, modern)!;
        Assert.Equal(0, TestDataService.Cleanable(inventory));
        Assert.Equal(0, Customers());
    }

    [Fact]
    public async Task Observar_de_novo_grava_outro_vinculo_e_vale_o_mais_novo()
    {
        Write(Diverge);
        var first = await Observe();
        var firstFile = Directory.GetFiles(Path.Combine(DataDir, "parity-observations", _pair.Id)).Single();
        var before = File.ReadAllBytes(firstFile);
        _clock.UtcNow = Now.AddHours(1);
        // O moderno foi corrigido: o mesmo cenário agora fica verde nos dois lados.
        _apps.States[(ModernPort, Diverge.Id)] = ScenarioStates.Passed;

        var second = await Observe();

        Assert.Equal([1, 2], _store.List(_pair.Id).Select(item => item.Sequence));
        Assert.Equal(before, File.ReadAllBytes(firstFile));
        Assert.Equal((new ParityObservationTotals(0, 1, 0), new ParityObservationTotals(1, 0, 0)), (first.Totals, second.Totals));
        Assert.Equal((second.Id, Now.AddHours(1)), (_reader.Latest(_pair)!.Id, second.RequestedAt));
    }

    [Fact]
    public async Task Cenarios_mudados_depois_nao_apagam_a_observacao_e_outra_execucao_na_avaliacao_derruba_aquele_lado()
    {
        Write(Agree);
        var assessments = await NewAssessments();
        await Observe(assessments);

        Write(Agree, Diverge);
        var afterEdit = _service.Read(_pair.Id);
        // A avaliação do legado roda de novo, por fora da observação: o verde que fica gravado nela não é o da execução observada.
        var other = await WhenFree(() => _executions.SetPlan(_pair.LegacyProjectId, assessments.Legacy, JsonNode.Parse("""
            { "contract": "quality.plan.v1", "scenarios": [ { "id": "entrar", "title": "Outro plano", "steps": [ { "kind": "request", "method": "GET", "path": "/entrar?cenario=entrar", "status": 200 } ] } ] }
            """)));
        var run = await WhenFree(() => _executions.Start(_pair.LegacyProjectId, assessments.Legacy, other.Stored!.Hash, []));
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(30));
        var afterOtherRun = _reader.Latest(_pair)!;

        Assert.False(afterEdit.Current);
        Assert.Equal(new ParityObservationTotals(1, 0, 0), afterEdit.Observation!.Totals);
        Assert.Equal((ParitySideStates.Missing, ParitySideCodes.OtherExecution), (afterOtherRun.Scenarios[0].Legacy.State, afterOtherRun.Scenarios[0].Legacy.Code));
        Assert.Equal(ParitySideStates.Passed, afterOtherRun.Scenarios[0].Modern.State);
        Assert.Empty(afterOtherRun.Facts);
        Assert.Null(_reader.Facts(_pair));
    }

    [Fact]
    public async Task Remover_o_par_apaga_os_vinculos_e_nao_toca_nas_avaliacoes()
    {
        Write(Agree);
        var assessments = await NewAssessments();
        await Observe(assessments);

        await _pairs.RemoveAsync(_pair.Id, CancellationToken.None);

        Assert.False(Directory.Exists(Path.Combine(DataDir, "parity-observations", _pair.Id)));
        Assert.NotNull(_assessments.FindExecution(_pair.LegacyProjectId, assessments.Legacy));
    }

    [Fact]
    public void O_registro_so_acrescenta_e_recusa_id_fora_da_forma()
    {
        var link = Link with { PairId = _pair.Id };
        _store.Add(link);

        var again = Assert.Throws<EngineException>(() => _store.Add(link with { Sequence = 9 }));
        var outOfShape = Assert.Throws<EngineException>(() => _store.Add(link with { Id = "../fora" }));

        Assert.Equal((FileParityObservationStore.AlreadyRecorded, ProtocolErrorCodes.InvalidParams), (again.Code, outOfShape.Code));
        Assert.Equal(1, Assert.Single(_store.List(_pair.Id)).Sequence);
    }

    // ---- a evidência chegando aos estados de paridade ----

    [Fact]
    public async Task Sem_observacao_o_pedido_dos_estados_nao_leva_cenario_e_com_ela_leva_os_fatos_derivados()
    {
        await _parity.ReadAsync(_pair.Id, CancellationToken.None);
        Assert.False(StateRequests()[0].ContainsKey("observations"));

        // Os cenários reproduzem os fatos do pedido da fixture: dois verdes nos dois lados num par, e um verde e um divergente no outro.
        var sent = (JsonObject)ContractFiles.ReadFixture(Path.Combine("intelligence", "valid"), "ai.parity.state.start.v1--com-cenario-observado.json")!;
        var scenarios = sent["observations"]!.AsArray().SelectMany((fact, at) => Enumerable
            .Range(0, fact!["passed"]!.GetValue<int>() + fact["failed"]!.GetValue<int>())
            .Select(index => new Written(
                $"c{at}-{index}", fact["legacy"]!.GetValue<string>(), fact["modern"]!.GetValue<string>(), ScenarioStates.Passed,
                index < fact["passed"]!.GetValue<int>() ? ScenarioStates.Passed : ScenarioStates.Failed)));
        Write([.. scenarios]);
        await Observe();
        _states = "com-cenario-observado";

        var view = await _parity.ReadAsync(_pair.Id, CancellationToken.None);

        var request = StateRequests()[^1];
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("intelligence", "ai.parity.state.start.v1.schema.json"), request));
        Assert.Equal(sent["observations"]!.ToJsonString(), request["observations"]!.ToJsonString());
        Assert.False(request.ContainsKey("dependencies"));
        Assert.False(request.ContainsKey("rules"));
        var validated = Assert.Single(view.Parity.Items, item => item.Validation == ParityValidations.Validated);
        Assert.Equal((ParityStates.Implemented, ParitySustainedBy.Behavior, new ParityObserved(2, 0)), (validated.State, validated.SustainedBy, validated.Observed));
        var different = Assert.Single(view.Parity.Items, item => item.State == ParityStates.DifferentBehavior);
        Assert.Equal((ParityStateReasons.ScenarioFailed, new ParityObserved(1, 1)), (different.Reason, different.Observed));
        Assert.Contains(view.Parity.BlindSpots, spot => spot.Kind == "behavior_by_scenario");
        Assert.DoesNotContain(view.Parity.BlindSpots, spot => spot.Kind == "behavior_not_observed");
    }

    // ---- o protocolo ----

    private static string Line(string method, JsonObject parameters, string? auth = null)
    {
        var envelope = new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters };
        if (auth is not null) envelope["auth"] = auth;
        return envelope.ToJsonString();
    }

    private EngineSession Session(ChannelAuthenticator? channels = null) =>
        new("test", workspace: _workspace, modernizationPairs: _pairs, modernizationObservation: _service, channels: channels);

    private static string? Code(JsonObject response) => response["error"]?["code"]?.GetValue<string>();

    [Fact]
    public void Mandar_observar_e_so_da_pessoa_ler_e_aberto_e_nenhuma_ficha_do_Boot_oferece_os_dois()
    {
        Assert.Equal(MethodRoles.Person, MethodRoles.Required(ProtocolMethods.ModernizationParityObserve));
        Assert.Equal(MethodRoles.Open, MethodRoles.Required(ProtocolMethods.ModernizationParityObservation));
        Assert.Equal(MethodRoles.Open, MethodRoles.Required(ProtocolMethods.ModernizationParityScenarios));
        Assert.DoesNotContain(CapabilityCatalog.All, capability => capability.Methods.Intersect(ProtocolMethods.ModernizationObservation).Any());
    }

    [Fact]
    public async Task Nenhum_canal_de_agente_manda_executar_os_cenarios()
    {
        Write(Agree);
        var (legacy, modern) = await NewAssessments();
        var session = Session(ChannelAuthenticator.RequireCredential());
        session.Handle(Line("engine.hello", new JsonObject { ["protocol"] = new JsonArray(1), ["hostVersion"] = "teste" }, Credential));
        var observe = new JsonObject
        {
            ["pairId"] = _pair.Id, ["scenariosHash"] = Proposal()!.Hash, ["legacyAssessmentId"] = legacy, ["modernAssessmentId"] = modern, ["confirmedScenarios"] = new JsonArray()
        };

        foreach (var (auth, actor) in new (string?, string?)[] { (null, null), (null, "person"), ("SENTINELA-credencial-errada-ccccccccccccccccccccccc", "person") })
        {
            var parameters = observe.DeepClone().AsObject();
            if (actor is not null) parameters["actor"] = actor;
            Assert.Equal(ProtocolErrorCodes.ActorNotPermitted, Code(session.Handle(Line(ProtocolMethods.ModernizationParityObserve, parameters, auth)).Response));
        }
        foreach (var who in new[] { ChannelIdentity.Boot, ChannelIdentity.Routine })
        {
            var refused = await Assert.ThrowsAsync<EngineException>(() =>
                session.DispatchInternalAsync(who, ProtocolMethods.ModernizationParityObserve, observe.DeepClone().AsObject(), CancellationToken.None));
            Assert.Equal(ProtocolErrorCodes.ActorNotPermitted, refused.Code);
        }

        // A recusa vem antes de qualquer tratador: nada rodou e nada foi gravado. Ler continua aberto ao mesmo canal.
        Assert.Empty(_apps.Calls);
        Assert.Empty(_store.List(_pair.Id));
        Assert.Null(Code(session.Handle(Line(ProtocolMethods.ModernizationParityObservation, new JsonObject { ["pairId"] = _pair.Id })).Response));
    }

    [Fact]
    public async Task Pelo_protocolo_os_cenarios_sao_lidos_e_a_pessoa_manda_observar()
    {
        var session = Session();
        JsonObject Call(string method, JsonObject parameters) => session.Handle(Line(method, parameters)).Response;
        var empty = Call(ProtocolMethods.ModernizationParityObservation, new JsonObject { ["pairId"] = _pair.Id })["result"]!;
        Write(Agree, Diverge);
        var (legacy, modern) = await NewAssessments();

        var read = Call(ProtocolMethods.ModernizationParityObservation, new JsonObject { ["pairId"] = _pair.Id })["result"]!;
        var observed = Call(ProtocolMethods.ModernizationParityObserve, new JsonObject
        {
            ["pairId"] = _pair.Id, ["scenariosHash"] = read["scenarios"]!["hash"]!.GetValue<string>(), ["legacyAssessmentId"] = legacy, ["modernAssessmentId"] = modern
        });
        await Finished();
        var after = Call(ProtocolMethods.ModernizationParityObservation, new JsonObject { ["pairId"] = _pair.Id })["result"]!;
        var stale = Call(ProtocolMethods.ModernizationParityObserve, new JsonObject
        {
            ["pairId"] = _pair.Id, ["scenariosHash"] = new string('0', 64), ["legacyAssessmentId"] = legacy, ["modernAssessmentId"] = modern
        });

        Assert.Equal((null, null, null), (empty["scenarios"], empty["observation"], empty["current"]));
        Assert.True(read["scenarios"]!["valid"]!.GetValue<bool>());
        Assert.Equal(["entrar", "painel"], read["scenarios"]!["scenarios"]!.AsArray().Select(item => item!["id"]!.GetValue<string>()));
        Assert.Null(read["observation"]);
        Assert.Null(Code(observed));
        Assert.Equal(ParityObservationStates.Finished, after["observation"]!["state"]!.GetValue<string>());
        Assert.Equal([ParityOutcomes.Agree, ParityOutcomes.Diverge], after["observation"]!["scenarios"]!.AsArray().Select(item => item!["outcome"]!.GetValue<string>()));
        Assert.True(after["current"]!.GetValue<bool>());
        Assert.Equal(ParityObservationService.ScenariosChanged, Code(stale));
        // Os passos do agente não voltam na leitura da observação: quem os mostra é o plano de cada avaliação.
        Assert.DoesNotContain("\"steps\":[", read.ToJsonString(), StringComparison.Ordinal);

        var observation = after["observation"]!;
        string Normalize(string text) => text
            .Replace(_pair.Id, "pair-000000000001").Replace(_pair.LegacyProjectId, "p-000000000001").Replace(_pair.ModernProjectId, "p-000000000002")
            .Replace(legacy, "qa-000000000001").Replace(modern, "qa-000000000002")
            .Replace(observation["id"]!.GetValue<string>(), "pob-000000000001").Replace(observation["scenariosHash"]!.GetValue<string>(), new string('a', 64))
            .Replace(observation["legacy"]!["runId"]!.GetValue<string>(), "run-000000000001").Replace(observation["modern"]!["runId"]!.GetValue<string>(), "run-000000000002");
        ModernizationDestinationTests.Golden("modernization-parity-observation.json", after, Normalize);
    }

    // Os ids são os da fixture dos estados: um par que sustenta, um em aberto, um que o casamento não propõe e uma capacidade que a leitura não tem.
    private JsonObject Reviewed() => (JsonObject)JsonNode.Parse($$"""
        {
          "contract": "{{ParityScenarioContract.Version}}", "pairId": "{{_pair.Id}}",
          "scenarios": [
            {
              "id": "entrar", "title": "Abrir a tela de entrada",
              "legacy": "capability:entry_point:lib/app_router.dart#ep:page /entrar", "modern": "capability:entry_point:src/app/entrar/page.tsx#ep:page /entrar",
              "routes": { "legacy": "/inicio", "modern": "/entrar" },
              "sideSteps": {
                "legacy": [
                  { "kind": "open", "path": "{{ParityScenarioContract.RouteMarker}}" },
                  { "kind": "click", "target": { "by": "role", "role": "link", "value": "Entrar" } } ],
                "modern": [ { "kind": "open", "path": "{{ParityScenarioContract.RouteMarker}}" } ]
              },
              "steps": [ { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Entrar" } } ]
            },
            {
              "id": "cliente-novo", "title": "Cadastrar um cliente",
              "legacy": "capability:entry_point:lib/app_router.dart#ep:page /clientes", "modern": "capability:entry_point:src/app/clientes/novo/page.tsx#ep:page /clientes/novo",
              "steps": [ { "kind": "request", "method": "POST", "path": "/api/clientes", "status": 201, "body": "{\"nome\":\"Cliente de teste\"}" } ],
              "writes": [ { "method": "POST", "path": "/api/clientes" } ]
            },
            {
              "id": "pedidos-na-ajuda", "title": "Listar os pedidos",
              "legacy": "capability:entry_point:lib/app_router.dart#ep:page /pedidos", "modern": "capability:entry_point:src/app/ajuda/page.tsx#ep:page /ajuda",
              "routes": { "legacy": "/api/pedidos", "modern": "/api/encomendas" },
              "steps": [ { "kind": "request", "method": "GET", "path": "{{ParityScenarioContract.RouteMarker}}", "status": 200 } ]
            },
            {
              "id": "tela-antiga", "title": "Abrir uma tela que a leitura não tem",
              "legacy": "capability:entry_point:lib/antiga.dart#ep:page /antiga", "modern": "capability:entry_point:src/app/entrar/page.tsx#ep:page /entrar",
              "steps": [ { "kind": "request", "method": "GET", "path": "/api/antiga", "status": 200 } ]
            }
          ]
        }
        """)!;

    [Fact]
    public void Pelo_protocolo_a_pessoa_le_os_passos_de_cada_lado_e_o_que_a_paridade_diz_de_cada_par()
    {
        var session = Session();
        JsonNode Scenarios() => session.Handle(Line(ProtocolMethods.ModernizationParityScenarios, new JsonObject { ["pairId"] = _pair.Id })).Response["result"]!;
        var empty = Scenarios();
        var broken = Reviewed();
        broken["results"] = new JsonArray();
        Write(broken);
        var refused = Scenarios()["scenarios"]!;
        var asked = StateRequests().Count;
        Write(Reviewed());

        var result = Scenarios();

        Assert.Null(empty["scenarios"]);
        // O arquivo recusado volta com o problema e sem cenário, e a leitura da paridade nem é pedida.
        Assert.Equal((false, null, ParityCapabilityChecks.NotChecked), (refused["valid"]!.GetValue<bool>(), refused["hash"], refused["capabilities"]!.GetValue<string>()));
        Assert.Equal(ParityScenarioProblems.Unreadable, Assert.Single(refused["problems"]!.AsArray())!["code"]!.GetValue<string>());
        Assert.Empty(refused["scenarios"]!.AsArray());
        Assert.Equal(0, asked);
        var read = result["scenarios"]!;
        Assert.Equal((true, ParityCapabilityChecks.Checked, ParityScenarioContract.Version), (read["valid"]!.GetValue<bool>(), read["capabilities"]!.GetValue<string>(), read["contract"]!.GetValue<string>()));
        Assert.Equal(Proposal()!.Hash, read["hash"]!.GetValue<string>());
        var scenarios = read["scenarios"]!.AsArray();
        // O caminho de cada lado vem na frente e contado; o resto é o que os dois lados têm igual.
        Assert.Equal((2, 3, 1, 2), (
            scenarios[0]!["legacy"]!["ownSteps"]!.GetValue<int>(), scenarios[0]!["legacy"]!["steps"]!.AsArray().Count,
            scenarios[0]!["modern"]!["ownSteps"]!.GetValue<int>(), scenarios[0]!["modern"]!["steps"]!.AsArray().Count));
        Assert.Equal(("/inicio", "/entrar"), (scenarios[0]!["legacy"]!["steps"]![0]!["path"]!.GetValue<string>(), scenarios[0]!["modern"]!["steps"]![0]!["path"]!.GetValue<string>()));
        Assert.Equal(("/api/pedidos", "/api/encomendas"), (scenarios[2]!["legacy"]!["steps"]![0]!["path"]!.GetValue<string>(), scenarios[2]!["modern"]!["steps"]![0]!["path"]!.GetValue<string>()));
        Assert.Equal("POST", Assert.Single(scenarios[1]!["writes"]!.AsArray())!["method"]!.GetValue<string>());
        // Os avisos são os mesmos que o agente recebe ao conferir, e a capacidade que a leitura não conhece fica só com o id.
        Assert.Equal(
            [[], [ParityScenarioNoteCodes.PairNotSustaining], [ParityScenarioNoteCodes.PairNotProposed], [ParityScenarioNoteCodes.LegacyUnknown]],
            scenarios.Select(item => item!["notes"]!.AsArray().Select(note => note!["code"]!.GetValue<string>()).ToArray()));
        Assert.Equal("/entrar", scenarios[0]!["legacyCapability"]!["path"]!.GetValue<string>());
        Assert.Equal("/ajuda", scenarios[2]!["modernCapability"]!["path"]!.GetValue<string>());
        Assert.Null(scenarios[3]!["legacyCapability"]);
        // Ler não executa nem grava nada.
        Assert.Empty(_apps.Calls);
        Assert.Empty(_store.List(_pair.Id));

        ModernizationDestinationTests.Golden("modernization-parity-scenarios.json", result,
            text => text.Replace(_pair.Id, "pair-000000000001").Replace(read["hash"]!.GetValue<string>(), new string('a', 64)));
    }
}
