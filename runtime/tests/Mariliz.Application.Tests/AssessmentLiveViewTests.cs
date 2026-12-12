using System.Net;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Network;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// A visualização ao vivo: um quadro da página depois de cada passo do navegador, só na memória do motor, só quando a pessoa pede.
public sealed class AssessmentLiveViewTests : IDisposable
{
    private const string Home = """
        { "contract": "quality.plan.v1", "scenarios": [ { "id": "home", "title": "Abrir o painel", "steps": [
            { "kind": "open", "path": "/" },
            { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Painel" } },
            { "kind": "console_clean" } ] } ] }
        """;

    // Bytes que não se parecem com texto: se aparecerem em algum arquivo da pasta de dados, o quadro foi gravado.
    private static readonly byte[] Marker = [0xFF, 0xD8, 0xFF, 0xE0, 0x4D, 0x41, 0x52, 0x4B, 0x45, 0x52, 0x2D, 0x51, 0x41, 0x2D, 0x39, 0x31, 0xFF, 0xD9];

    private readonly TempProject _project = TempProject.Dotnet();
    private readonly FakeClock _clock = new();
    private readonly MemoryAudit _audit = new();
    private readonly FakeResolver _resolver = new();
    private readonly FakeBrowserDriver _driver = new();
    private readonly AssessmentSecrets _secrets;
    private readonly FileAssessmentStore _store;
    private readonly FileRunStore _runs;
    private readonly QualityAssessmentService _service;
    private readonly AssessmentExecutionService _execution;
    private readonly RunTracker _tracker = new();
    private readonly string _projectId;

    public AssessmentLiveViewTests()
    {
        _secrets = new AssessmentSecrets(_clock);
        _store = new FileAssessmentStore(_project.DataDir);
        _runs = new FileRunStore(_project.DataDir);
        _projectId = Workspace().Authorize(_project.Root).Project!.ProjectId;
        _resolver.Hosts["localhost"] = [IPAddress.Loopback];
        _service = new QualityAssessmentService(Workspace(), new GitRepositoryReader(new InterceptingRunner()), _store, new EnvironmentPolicy(_resolver),
            new EnvironmentChecker(new NetworkScopeGuard(_resolver), new FakeProbe(), _clock), _secrets, _clock, _audit);
        _execution = new AssessmentExecutionService(_service, _store, new ScenarioExecutor(_driver, new NetworkScopeGuard(_resolver), _store, _secrets, _clock),
            _tracker, _runs, _secrets, _clock, _audit, frames: new LiveFrameStore(_clock));
        _driver.PageFactory = page => page.Frame = () => Marker;
    }

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private async Task<(string Id, StoredPlan Plan)> Prepare()
    {
        var id = (await _service.CreateAsync(_projectId, new EnvironmentInput(EnvironmentKinds.Local, "http://localhost:3000", [], [], false), CancellationToken.None)).Assessment.Id;
        var submission = _execution.SetPlan(_projectId, id, JsonNode.Parse(Home));
        Assert.True(submission.Accepted);
        return (id, submission.Stored!);
    }

    private async Task<ExecutionRecord> Run(string id, StoredPlan plan, bool liveView)
    {
        var run = _execution.Start(_projectId, id, plan.Hash, [], liveView: liveView);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(20));
        return _execution.GetExecution(_projectId, id)!;
    }

    [Fact]
    public async Task Sem_pedir_a_visualizacao_nenhum_quadro_e_tirado()
    {
        var (id, plan) = await Prepare();

        var execution = await Run(id, plan, liveView: false);

        Assert.Equal(ExecutionStates.Finished, execution.State);
        Assert.All(_driver.Pages, page => Assert.Equal(0, page.FramesTaken));
        Assert.Null(_execution.GetFrame(_projectId, id, null));
        Assert.DoesNotContain(execution.Limitations, limit => limit.Contains("visualização ao vivo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pedindo_a_visualizacao_sai_um_quadro_por_passo_e_o_ultimo_fica_na_memoria()
    {
        var (id, plan) = await Prepare();

        var execution = await Run(id, plan, liveView: true);

        Assert.Equal(ScenarioStates.Passed, execution.Scenarios.Single().State);
        Assert.Equal(3, _driver.Pages.Sum(page => page.FramesTaken));
        var frame = _execution.GetFrame(_projectId, id, null);
        Assert.NotNull(frame);
        Assert.Equal(Marker, frame.Jpeg);
        Assert.Equal(("home", 0, 2, StepKinds.ConsoleClean), (frame.ScenarioId, frame.ScenarioIndex, frame.StepIndex, frame.StepKind));
        Assert.Contains(execution.Limitations, limit => limit.Contains("visualização ao vivo", StringComparison.Ordinal));
        Assert.Contains(_audit.Entries, entry => entry.Action == Audit.AuditActions.QualityAssessmentRunStarted && entry.Detail.Contains("\"liveView\":true", StringComparison.Ordinal));
    }

    [Fact]
    public async Task O_quadro_nunca_vai_para_o_disco_nem_para_o_diario_e_o_resultado_continua_so_texto()
    {
        var (id, plan) = await Prepare();

        var execution = await Run(id, plan, liveView: true);

        foreach (var file in Directory.EnumerateFiles(_project.DataDir, "*", SearchOption.AllDirectories))
            Assert.False(Contains(File.ReadAllBytes(file), Marker), $"o quadro foi gravado em {file}");
        Assert.All(execution.Scenarios.SelectMany(scenario => scenario.Evidence), item => Assert.Equal("snapshot", item.Kind));
        Assert.All(execution.Scenarios.SelectMany(scenario => scenario.Evidence), item => Assert.EndsWith(".txt", item.File, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Quem_pergunta_so_recebe_um_quadro_mais_novo_que_o_que_ja_tem()
    {
        var (id, plan) = await Prepare();
        await Run(id, plan, liveView: true);

        var frame = _execution.GetFrame(_projectId, id, null)!;

        Assert.Null(_execution.GetFrame(_projectId, id, frame.Seq));
        Assert.NotNull(_execution.GetFrame(_projectId, id, frame.Seq - 1));
    }

    [Fact]
    public async Task Um_quadro_que_nao_saiu_ou_deu_erro_nao_muda_o_resultado_do_cenario()
    {
        var (id, plan) = await Prepare();
        var calls = 0;
        _driver.PageFactory = page => page.Frame = () => ++calls == 1 ? null : throw new IOException("canal caiu");

        var execution = await Run(id, plan, liveView: true);

        Assert.Equal(ScenarioStates.Passed, execution.Scenarios.Single().State);
        Assert.Equal(3, calls);
        Assert.Null(_execution.GetFrame(_projectId, id, null));
    }

    [Fact]
    public async Task Uma_imagem_grande_demais_e_descartada_sem_derrubar_o_passo()
    {
        var (id, plan) = await Prepare();
        _driver.PageFactory = page => page.Frame = () => new byte[LiveFrameStore.MaxFrameBytes + 1];

        var execution = await Run(id, plan, liveView: true);

        Assert.Equal(ScenarioStates.Passed, execution.Scenarios.Single().State);
        Assert.Null(_execution.GetFrame(_projectId, id, null));
    }

    [Fact]
    public async Task Apagar_a_avaliacao_tira_o_quadro_da_memoria()
    {
        var (id, plan) = await Prepare();
        await Run(id, plan, liveView: true);
        Assert.NotNull(_execution.GetFrame(_projectId, id, null));

        _execution.Remove(_projectId, id);

        Assert.Throws<EngineException>(() => _execution.GetFrame(_projectId, id, null));
    }

    [Fact]
    public async Task Uma_execucao_sem_a_visualizacao_depois_de_uma_com_ela_nao_deixa_o_quadro_velho()
    {
        var (id, plan) = await Prepare();
        await Run(id, plan, liveView: true);

        await Run(id, plan, liveView: false);

        Assert.Null(_execution.GetFrame(_projectId, id, null));
    }

    private EngineSession Session() => new("test", workspace: Workspace(), qualityAssessment: _service, qualityExecution: _execution, tracker: _tracker,
        runs: new RunQueries(_tracker, _runs, new RunCatalog(_runs, Workspace(), _tracker, null)));

    private static JsonObject Call(EngineSession session, string method, JsonObject parameters) =>
        session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;

    [Fact]
    public async Task O_protocolo_pede_a_visualizacao_na_execucao_e_devolve_o_quadro_em_base64()
    {
        var session = Session();
        var (id, plan) = await Prepare();
        var target = new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id };

        var started = Call(session, ProtocolMethods.QualityAssessmentRun, new JsonObject
        {
            ["projectId"] = _projectId, ["assessmentId"] = id, ["planHash"] = plan.Hash, ["liveView"] = true
        });
        await _tracker.Find(started["result"]!["runId"]!.GetValue<string>())!.Completion!.WaitAsync(TimeSpan.FromSeconds(20));
        var first = Call(session, ProtocolMethods.QualityAssessmentFrame, target.DeepClone().AsObject());
        var frame = first["result"]!["frame"]!;
        var again = Call(session, ProtocolMethods.QualityAssessmentFrame, new JsonObject
        {
            ["projectId"] = _projectId, ["assessmentId"] = id, ["afterSeq"] = frame["seq"]!.GetValue<long>()
        });

        Assert.Equal("image/jpeg", frame["mime"]!.GetValue<string>());
        Assert.Equal(Marker, Convert.FromBase64String(frame["data"]!.GetValue<string>()));
        Assert.Equal(("home", 2), (frame["scenarioId"]!.GetValue<string>(), frame["stepIndex"]!.GetValue<int>()));
        Assert.Null(again["result"]!["frame"]);
        GoldenFixtures.Check("quality-assessment-frame", first["result"]!.AsObject());
    }

    [Fact]
    public async Task Pelo_protocolo_o_quadro_de_outro_projeto_nao_sai()
    {
        var session = Session();
        var (id, plan) = await Prepare();
        await Run(id, plan, liveView: true);

        var other = Call(session, ProtocolMethods.QualityAssessmentFrame, new JsonObject { ["projectId"] = "p-ffffffffffff", ["assessmentId"] = id });

        Assert.NotNull(other["error"]);
        Assert.Null(other["result"]);
    }

    private static bool Contains(byte[] haystack, byte[] needle) => haystack.AsSpan().IndexOf(needle) >= 0;
}
