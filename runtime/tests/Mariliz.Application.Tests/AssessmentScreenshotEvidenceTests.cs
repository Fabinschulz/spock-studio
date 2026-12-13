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

// A imagem da tela como evidência: PNG depois de cada passo do navegador, guardada no disco da avaliação, conferida pelo hash,
// sem a credencial de teste. Não há vídeo. O quadro da visualização ao vivo continua só na memória.
public sealed class AssessmentScreenshotEvidenceTests : IDisposable
{
    private const string Home = """
        { "contract": "quality.plan.v1", "scenarios": [ { "id": "home", "title": "Abrir o painel", "steps": [
            { "kind": "open", "path": "/" },
            { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Painel" } },
            { "kind": "console_clean" } ] } ] }
        """;

    private const string Login = """
        { "contract": "quality.plan.v1", "scenarios": [ { "id": "login", "title": "Entrar", "writes": [ { "method": "POST", "path": "/login" } ], "steps": [
            { "kind": "open", "path": "/" },
            { "kind": "fill", "target": { "by": "label", "value": "E-mail" }, "secret": "username" },
            { "kind": "fill", "target": { "by": "label", "value": "Senha" }, "secret": "password" },
            { "kind": "click", "target": { "by": "role", "role": "button", "value": "Entrar" } },
            { "kind": "wait_text", "text": "Bem-vinda" } ] } ] }
        """;

    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly TempProject _project = TempProject.Dotnet();
    private readonly FakeClock _clock = new();
    private readonly FakeResolver _resolver = new();
    private readonly FakeBrowserDriver _driver = new();
    private readonly AssessmentSecrets _secrets;
    private readonly FileAssessmentStore _store;
    private readonly QualityAssessmentService _service;
    private readonly AssessmentExecutionService _execution;
    private readonly string _projectId;
    private int _shots;

    public AssessmentScreenshotEvidenceTests() : this(null)
    {
    }

    private AssessmentScreenshotEvidenceTests(ExecutionLimits? limits)
    {
        _secrets = new AssessmentSecrets(_clock);
        _store = new FileAssessmentStore(_project.DataDir);
        var audit = new MemoryAudit();
        _projectId = Workspace().Authorize(_project.Root).Project!.ProjectId;
        _resolver.Hosts["localhost"] = [IPAddress.Loopback];
        _service = new QualityAssessmentService(Workspace(), new GitRepositoryReader(new InterceptingRunner()), _store, new EnvironmentPolicy(_resolver),
            new EnvironmentChecker(new NetworkScopeGuard(_resolver), new FakeProbe(), _clock), _secrets, _clock, audit);
        _execution = new AssessmentExecutionService(_service, _store, new ScenarioExecutor(_driver, new NetworkScopeGuard(_resolver), _store, _secrets, _clock, limits),
            new RunTracker(), new FileRunStore(_project.DataDir), _secrets, _clock, audit);
        _driver.PageFactory = page => page.Shot = NextImage;
    }

    public void Dispose() => _project.Dispose();

    // Uma imagem diferente a cada chamada: a tela que não muda não vira outra evidência, e aqui cada passo muda.
    private EvidenceShot NextImage() => new([.. PngHeader, .. BitConverter.GetBytes(++_shots)], null);

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private async Task<(string Id, StoredPlan Plan)> Prepare(string plan = Home)
    {
        var id = (await _service.CreateAsync(_projectId, new EnvironmentInput(EnvironmentKinds.Local, "http://localhost:3000", [], [], false), CancellationToken.None)).Assessment.Id;
        var submission = _execution.SetPlan(_projectId, id, JsonNode.Parse(plan));
        Assert.True(submission.Accepted);
        return (id, submission.Stored!);
    }

    private async Task<ExecutionRecord> Run(string id, StoredPlan plan)
    {
        var run = _execution.Start(_projectId, id, plan.Hash, ["login"]);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(20));
        return _execution.GetExecution(_projectId, id)!;
    }

    private static IEnumerable<EvidenceRef> Shots(ExecutionRecord record) => record.Scenarios.SelectMany(scenario => scenario.Evidence).Where(item => item.Kind == "screenshot");

    [Fact]
    public async Task Cada_passo_do_navegador_deixa_uma_imagem_png_no_disco_com_o_hash_do_resultado()
    {
        var (id, plan) = await Prepare();

        var execution = await Run(id, plan);

        Assert.Equal(ScenarioStates.Passed, execution.Scenarios.Single().State);
        var shots = Shots(execution).ToList();
        Assert.Equal([0, 1, 2], shots.Select(item => item.StepIndex));
        Assert.All(shots, item => Assert.EndsWith(".png", item.File, StringComparison.Ordinal));
        Assert.All(shots, item => Assert.True(_store.VerifyEvidence(_projectId, id, item)));
        var image = _execution.GetEvidenceImage(_projectId, id, shots[1].File);
        Assert.Equal("image/png", image.Mime);
        Assert.Equal(PngHeader, image.Data[..PngHeader.Length]);
        Assert.Equal(shots[1].Sha256, image.Sha256);
    }

    [Fact]
    public async Task A_imagem_nao_substitui_o_retrato_de_texto_que_o_juiz_confere()
    {
        var (id, plan) = await Prepare();

        var execution = await Run(id, plan);

        Assert.Equal(2, execution.Scenarios.Single().Evidence.Count(item => item.Kind == "snapshot"));
        Assert.Contains(execution.Limitations, limit => limit.Contains("imagens da tela", StringComparison.Ordinal));
        Assert.DoesNotContain(execution.Limitations, limit => limit.Contains("Não há captura de tela", StringComparison.Ordinal));
        Assert.Contains(execution.Limitations, limit => limit.Contains("Não há vídeo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_mesma_tela_duas_vezes_guarda_uma_imagem_so()
    {
        var (id, plan) = await Prepare();
        _driver.PageFactory = page => page.Shot = () => new EvidenceShot([.. PngHeader, 1], null);

        var execution = await Run(id, plan);

        Assert.Single(Shots(execution));
        Assert.Equal(ScenarioStates.Passed, execution.Scenarios.Single().State);
    }

    [Fact]
    public async Task Um_passo_que_usa_a_credencial_nunca_deixa_imagem()
    {
        var (id, plan) = await Prepare(Login);
        _service.SetCredentials(_projectId, id, "ana.teste@exemplo.test", "Zx9-senha/secreta&de teste");

        var execution = await Run(id, plan);

        var steps = Shots(execution).Select(item => item.StepIndex).ToList();
        Assert.DoesNotContain(1, steps);
        Assert.DoesNotContain(2, steps);
        Assert.Contains(0, steps);
    }

    [Fact]
    public async Task Se_o_adaptador_recusa_porque_o_segredo_esta_no_texto_da_pagina_nao_sai_imagem_nem_nos_passos_seguintes()
    {
        var (id, plan) = await Prepare();
        var calls = 0;
        _driver.PageFactory = page => page.Shot = () => ++calls == 2 ? new EvidenceShot(null, EvidenceRefusals.SecretOnPage) : NextImage();

        var execution = await Run(id, plan);

        Assert.Equal(ScenarioStates.Passed, execution.Scenarios.Single().State);
        Assert.Equal([0], Shots(execution).Select(item => item.StepIndex));
        Assert.Equal(2, calls);
        Assert.Contains(execution.Scenarios.Single().Notes, note => note.Contains("credencial de teste aparece no texto da página", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Uma_imagem_que_nao_saiu_ou_caiu_o_canal_nao_muda_o_resultado()
    {
        var (id, plan) = await Prepare();
        var calls = 0;
        _driver.PageFactory = page => page.Shot = () => ++calls == 1 ? new EvidenceShot(null, null) : throw new IOException("canal caiu");

        var execution = await Run(id, plan);

        Assert.Equal(ScenarioStates.Passed, execution.Scenarios.Single().State);
        Assert.Empty(Shots(execution));
    }

    [Fact]
    public async Task So_a_imagem_que_o_resultado_registrou_e_entregue()
    {
        var (id, plan) = await Prepare();
        await Run(id, plan);

        Assert.Throws<EngineException>(() => _execution.GetEvidenceImage(_projectId, id, "evidence/home/99-screenshot.png"));
        Assert.Throws<EngineException>(() => _execution.GetEvidenceImage(_projectId, id, "../../../Windows/win.ini"));
        Assert.Throws<EngineException>(() => _execution.GetEvidenceImage(_projectId, id, "evidence/home/02-snapshot.txt"));
    }

    [Fact]
    public async Task Uma_imagem_alterada_no_disco_nao_e_entregue()
    {
        var (id, plan) = await Prepare();
        var execution = await Run(id, plan);
        var shot = Shots(execution).First();
        var path = Path.Combine(_project.DataDir, "projects", _projectId, "assessments", id, shot.File.Replace('/', Path.DirectorySeparatorChar));

        File.WriteAllBytes(path, [.. PngHeader, 0xFF]);

        Assert.Throws<EngineException>(() => _execution.GetEvidenceImage(_projectId, id, shot.File));
        Assert.False(_store.VerifyEvidence(_projectId, id, shot));
    }

    [Fact]
    public async Task O_protocolo_entrega_a_imagem_em_base64_e_recusa_o_que_o_resultado_nao_registrou()
    {
        var (id, plan) = await Prepare();
        var execution = await Run(id, plan);
        var shot = Shots(execution).First();
        var session = new EngineSession("test", workspace: Workspace(), qualityAssessment: _service, qualityExecution: _execution);
        JsonObject Ask(string file) => session.Handle(new JsonObject
        {
            ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = ProtocolMethods.QualityAssessmentEvidenceImage,
            ["params"] = new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id, ["file"] = file }
        }.ToJsonString()).Response;

        var answer = Ask(shot.File);
        var refused = Ask("evidence/home/99-screenshot.png");

        Assert.Equal("image/png", answer["result"]!["mime"]!.GetValue<string>());
        Assert.Equal(PngHeader, Convert.FromBase64String(answer["result"]!["data"]!.GetValue<string>())[..PngHeader.Length]);
        Assert.Equal(shot.Sha256, answer["result"]!["sha256"]!.GetValue<string>());
        Assert.Equal("ASSESSMENT_EVIDENCE_NOT_FOUND", refused["error"]!["code"]!.GetValue<string>());
        GoldenFixtures.Check("quality-assessment-evidence-image", answer["result"]!.AsObject());
    }

    [Fact]
    public async Task Apagar_a_avaliacao_apaga_as_imagens()
    {
        var (id, plan) = await Prepare();
        await Run(id, plan);
        var folder = Path.Combine(_project.DataDir, "projects", _projectId, "assessments", id);
        Assert.NotEmpty(Directory.EnumerateFiles(folder, "*.png", SearchOption.AllDirectories));

        _execution.Remove(_projectId, id);

        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public async Task Passado_o_limite_de_vinte_avaliacoes_por_projeto_as_mais_antigas_saem_com_as_imagens()
    {
        var (oldest, plan) = await Prepare();
        await Run(oldest, plan);
        var folder = Path.Combine(_project.DataDir, "projects", _projectId, "assessments", oldest);
        Assert.NotEmpty(Directory.EnumerateFiles(folder, "*.png", SearchOption.AllDirectories));

        // O relógio anda: a ordem da retenção é a da criação, e o relógio de mentira pararia todas no mesmo instante.
        for (var count = 0; count < QualityAssessmentService.MaxStored; count++)
        {
            _clock.UtcNow = _clock.UtcNow.AddMinutes(1);
            await Prepare();
        }

        Assert.False(Directory.Exists(folder));
        Assert.Equal(QualityAssessmentService.MaxStored, _service.List(_projectId, 100).Count);
    }

    [Fact]
    public async Task O_relatorio_lista_a_imagem_com_o_hash_e_sem_o_conteudo()
    {
        var (id, plan) = await Prepare();
        await Run(id, plan);

        var report = _execution.GetReport(_projectId, id)!.Markdown;

        Assert.Contains("screenshot.png", report, StringComparison.Ordinal);
        Assert.DoesNotContain("iVBOR", report, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Passado_o_limite_de_tamanho_as_imagens_param_e_uma_nota_diz_por_que()
    {
        using var small = new AssessmentScreenshotEvidenceTestsWithLimit(ExecutionLimits.Default with { MaxEvidenceBytes = 4000 });
        await small.Check();
    }

    // Ao vivo e em evidência são coisas diferentes: o quadro não vai ao disco, a imagem de evidência sim.
    [Fact]
    public async Task Nao_ha_video_nem_trilha_so_texto_e_png()
    {
        var (id, plan) = await Prepare();
        await Run(id, plan);

        var extensions = Directory.EnumerateFiles(_project.DataDir, "*", SearchOption.AllDirectories).Select(file => Path.GetExtension(file).ToLowerInvariant()).ToHashSet();

        Assert.DoesNotContain(extensions, extension => extension is ".webm" or ".mp4" or ".zip" or ".jpg" or ".jpeg");
    }

    private sealed class AssessmentScreenshotEvidenceTestsWithLimit : IDisposable
    {
        private readonly AssessmentScreenshotEvidenceTests _inner;

        public AssessmentScreenshotEvidenceTestsWithLimit(ExecutionLimits limits) => _inner = new AssessmentScreenshotEvidenceTests(limits);

        public void Dispose() => _inner.Dispose();

        public async Task Check()
        {
            var (id, plan) = await _inner.Prepare();
            _inner._driver.PageFactory = page => page.Shot = () => new EvidenceShot([.. PngHeader, .. new byte[3000], (byte)++_inner._shots], null);

            var execution = await _inner.Run(id, plan);

            Assert.Equal(ScenarioStates.Passed, execution.Scenarios.Single().State);
            Assert.True(Shots(execution).Count() < 3);
            Assert.Contains(execution.Scenarios.Single().Notes, note => note.Contains("limite de tamanho", StringComparison.Ordinal));
        }
    }
}
