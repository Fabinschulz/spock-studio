using System.Net;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Network;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O aceite da T2: um plano escrito à mão roda num navegador de verdade contra a aplicação de exemplo, com cenário aprovado,
// reprovado e bloqueado, e a senha não aparece em nenhum arquivo. Precisa do executável Mariliz.Browser (construído junto com os
// testes) e do Edge ou do Chrome instalado; sem eles o teste é pulado, e dizendo por quê.
public sealed class AssessmentRealBrowserTests : IDisposable
{
    private const string Email = "ana.teste@exemplo.test";
    private const string Password = "Zx9-senha/secreta&de teste";

    private const string Plan = """
        { "contract": "quality.plan.v1", "scenarios": [
          { "id": "login", "title": "Entrar com a credencial de teste", "writes": [ { "method": "POST", "path": "/login" } ], "steps": [
              { "kind": "open", "path": "/" },
              { "kind": "fill", "target": { "by": "label", "value": "E-mail" }, "secret": "username" },
              { "kind": "fill", "target": { "by": "label", "value": "Senha" }, "secret": "password" },
              { "kind": "click", "target": { "by": "role", "role": "button", "value": "Entrar" } },
              { "kind": "wait_url", "path": "/painel" },
              { "kind": "wait_text", "text": "Bem-vinda" } ] },
          { "id": "pedidos", "title": "Ver a lista de pedidos", "steps": [
              { "kind": "open", "path": "/pedidos" },
              { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Pedidos" } },
              { "kind": "wait_response", "path": "/api/pedidos", "status": 200 },
              { "kind": "wait_text", "text": "Pedido 2" },
              { "kind": "console_clean" } ] },
          { "id": "quebrada", "title": "Tela que nao mostra o prometido", "steps": [
              { "kind": "open", "path": "/quebrada" },
              { "kind": "wait_text", "text": "Bem-vinda" } ] },
          { "id": "ambigua", "title": "Botao repetido", "steps": [
              { "kind": "open", "path": "/ambigua" },
              { "kind": "click", "target": { "by": "role", "role": "button", "value": "Salvar" } },
              { "kind": "wait_text", "text": "Salvo" } ] },
          { "id": "escreve", "title": "Pagina que escreve sem declarar", "steps": [
              { "kind": "open", "path": "/escreve" },
              { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Escreve" } } ] },
          { "id": "externo", "title": "Pagina que chama outra origem", "steps": [
              { "kind": "open", "path": "/externo" },
              { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Externo" } } ] },
          { "id": "redireciona", "title": "Redirecionamento para fora da lista", "steps": [
              { "kind": "open", "path": "/redireciona" },
              { "kind": "wait_text", "text": "Bem-vinda" } ] } ] }
        """;

    private readonly TempProject _project = TempProject.Dotnet();
    private readonly SampleApp _app = new(Email, Password);
    private readonly FakeClock _clock = new();
    private readonly MemoryAudit _audit = new();
    private readonly FileAssessmentStore _store;
    private readonly AssessmentSecrets _secrets;
    private readonly QualityAssessmentService _service;
    private readonly AssessmentExecutionService _execution;
    private readonly AssessmentSurfaceService _surface;
    private readonly FileRunStore _runs;
    private readonly string _projectId;

    public AssessmentRealBrowserTests()
    {
        var resolver = new FakeResolver();
        resolver.Hosts["localhost"] = [IPAddress.Loopback];
        _secrets = new AssessmentSecrets(_clock);
        _store = new FileAssessmentStore(_project.DataDir);
        _runs = new FileRunStore(_project.DataDir);
        var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = workspace.Authorize(_project.Root).Project!.ProjectId;
        _service = new QualityAssessmentService(workspace, new GitRepositoryReader(new InterceptingRunner()), _store, new EnvironmentPolicy(resolver),
            new EnvironmentChecker(new NetworkScopeGuard(resolver), new FakeProbe(), _clock), _secrets, _clock, _audit);
        var executor = new ScenarioExecutor(new ProcessBrowserDriver(AdapterPath()), new NetworkScopeGuard(resolver), _store, _secrets, _clock);
        _execution = new AssessmentExecutionService(_service, _store, executor, new RunTracker(), _runs, _secrets, _clock, _audit, frames: new LiveFrameStore(_clock));
        _surface = new AssessmentSurfaceService(_service, workspace, new LocalProjectFilesFactory(), new LoopbackAiRuntime(), _store, _clock, _audit, executor);
    }

    public void Dispose()
    {
        _app.Dispose();
        _project.Dispose();
    }

    private static string AdapterPath()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "Mariliz.Browser", "bin", "Debug", "net10.0", OperatingSystem.IsWindows() ? "Mariliz.Browser.exe" : "Mariliz.Browser");
            if (File.Exists(candidate)) return candidate;
        }
        return "";
    }

    private async Task<(string Id, ExecutionRecord Execution)> RunReal(string plan, bool credentials)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Medido só no Windows com o Edge; os outros sistemas ainda não foram rodados.");
        Assert.SkipUnless(AdapterPath() != "", "O executável Mariliz.Browser não foi construído.");
        var id = (await _service.CreateAsync(_projectId, new EnvironmentInput(EnvironmentKinds.Local, _app.BaseUrl, [], [], false), CancellationToken.None)).Assessment.Id;
        var submission = _execution.SetPlan(_projectId, id, JsonNode.Parse(plan));
        Assert.True(submission.Accepted);
        if (credentials) _service.SetCredentials(_projectId, id, Email, Password);
        var run = _execution.Start(_projectId, id, submission.Stored!.Hash, ["login"]);
        await run.Completion!.WaitAsync(TimeSpan.FromMinutes(3));
        var execution = _execution.GetExecution(_projectId, id)!;
        if (execution.Code == "BROWSER_LAUNCH_FAILED") Assert.Skip("Nem o Edge nem o Chrome estão instalados neste computador.");
        return (id, execution);
    }

    // A imagem de evidência com o navegador de verdade: PNG sem perda, da página como ela está, e sem imagem do passo que digita a credencial.
    [Fact]
    public async Task A_imagem_de_evidencia_e_um_png_de_verdade_e_o_passo_da_credencial_nao_deixa_imagem()
    {
        var (id, execution) = await RunReal(Plan, credentials: true);

        var login = execution.Scenarios.Single(scenario => scenario.ScenarioId == "login");
        var shots = login.Evidence.Where(item => item.Kind == "screenshot").ToList();
        Assert.DoesNotContain(shots, item => item.StepIndex is 1 or 2);
        Assert.NotEmpty(shots);
        foreach (var shot in execution.Scenarios.SelectMany(scenario => scenario.Evidence).Where(item => item.Kind == "screenshot"))
        {
            var image = _execution.GetEvidenceImage(_projectId, id, shot.File);
            Assert.Equal([0x89, 0x50, 0x4E, 0x47], image.Data[..4]);
            Assert.True(image.Data.Length > 500, $"imagem de {image.Data.Length} bytes");
        }
        Assert.Contains(execution.Scenarios.Single(scenario => scenario.ScenarioId == "pedidos").Evidence, item => item.Kind == "screenshot");
    }

    [Fact]
    public async Task Uma_pagina_que_mostra_o_usuario_de_teste_nao_vira_imagem()
    {
        const string plan = """
            { "contract": "quality.plan.v1", "scenarios": [
              { "id": "login", "title": "Entrar e ver o eco", "writes": [ { "method": "POST", "path": "/login" } ], "steps": [
                  { "kind": "open", "path": "/" },
                  { "kind": "fill", "target": { "by": "label", "value": "E-mail" }, "secret": "username" },
                  { "kind": "fill", "target": { "by": "label", "value": "Senha" }, "secret": "password" },
                  { "kind": "open", "path": "/eco" },
                  { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Eco" } } ] } ] }
            """;

        var (_, execution) = await RunReal(plan, credentials: true);

        var result = execution.Scenarios.Single(scenario => scenario.ScenarioId == "login");
        Assert.Equal(ScenarioStates.Passed, result.State);
        Assert.DoesNotContain(result.Evidence, item => item.Kind == "screenshot" && item.StepIndex >= 3);
        Assert.Contains(result.Notes, note => note.Contains("credencial de teste aparece no texto da página", StringComparison.Ordinal));
    }

    // O quadro da visualização ao vivo com o navegador de verdade: sai uma imagem JPEG depois de cada passo, e só na memória.
    [Fact]
    public async Task A_visualizacao_ao_vivo_entrega_um_quadro_jpeg_do_navegador_de_verdade()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Medido só no Windows com o Edge; os outros sistemas ainda não foram rodados.");
        Assert.SkipUnless(AdapterPath() != "", "O executável Mariliz.Browser não foi construído.");
        const string plan = """
            { "contract": "quality.plan.v1", "scenarios": [
              { "id": "pedidos", "title": "Ver a lista de pedidos", "steps": [
                  { "kind": "open", "path": "/pedidos" },
                  { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Pedidos" } } ] } ] }
            """;
        var id = (await _service.CreateAsync(_projectId, new EnvironmentInput(EnvironmentKinds.Local, _app.BaseUrl, [], [], false), CancellationToken.None)).Assessment.Id;
        var submission = _execution.SetPlan(_projectId, id, JsonNode.Parse(plan));
        Assert.True(submission.Accepted);

        var run = _execution.Start(_projectId, id, submission.Stored!.Hash, [], liveView: true);
        await run.Completion!.WaitAsync(TimeSpan.FromMinutes(3));
        var execution = _execution.GetExecution(_projectId, id)!;

        if (execution.Code == "BROWSER_LAUNCH_FAILED") Assert.Skip("Nem o Edge nem o Chrome estão instalados neste computador.");
        Assert.Equal(ScenarioStates.Passed, execution.Scenarios.Single().State);
        var frame = _execution.GetFrame(_projectId, id, null);
        Assert.NotNull(frame);
        Assert.Equal([0xFF, 0xD8], frame.Jpeg[..2]);
        Assert.True(frame.Jpeg.Length > 1000, $"quadro de {frame.Jpeg.Length} bytes");
        Assert.Equal(1, frame.StepIndex);
    }

    // O tamanho da janela e o endereço do quadro, medidos no navegador de verdade: o JPEG sai do tamanho escolhido e o endereço não
    // leva a consulta nem o fragmento do link que a página seguiu (`/sobre?origem=menu#topo`).
    [Fact]
    public async Task O_quadro_sai_do_tamanho_da_janela_escolhida_e_com_o_endereco_sem_consulta()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Medido só no Windows com o Edge; os outros sistemas ainda não foram rodados.");
        Assert.SkipUnless(AdapterPath() != "", "O executável Mariliz.Browser não foi construído.");
        const string plan = """
            { "contract": "quality.plan.v1", "scenarios": [
              { "id": "sobre", "title": "Seguir o link Sobre", "steps": [
                  { "kind": "open", "path": "/pedidos" },
                  { "kind": "click", "target": { "by": "role", "role": "link", "value": "Sobre" } },
                  { "kind": "wait_url", "path": "/sobre" } ] } ] }
            """;
        var id = (await _service.CreateAsync(_projectId, new EnvironmentInput(EnvironmentKinds.Local, _app.BaseUrl, [], [], false), CancellationToken.None)).Assessment.Id;
        var submission = _execution.SetPlan(_projectId, id, JsonNode.Parse(plan));
        Assert.True(submission.Accepted);

        var run = _execution.Start(_projectId, id, submission.Stored!.Hash, [], liveView: true, viewport: "mobile");
        await run.Completion!.WaitAsync(TimeSpan.FromMinutes(3));
        var execution = _execution.GetExecution(_projectId, id)!;

        if (execution.Code == "BROWSER_LAUNCH_FAILED") Assert.Skip("Nem o Edge nem o Chrome estão instalados neste computador.");
        Assert.Equal(ScenarioStates.Passed, execution.Scenarios.Single().State);
        var frame = _execution.GetFrame(_projectId, id, null)!;
        Assert.Equal((390, 844), JpegSize(frame.Jpeg));
        Assert.Equal($"{_app.BaseUrl}/sobre", frame.Url);
        Assert.Contains(execution.Limitations, limit => limit.Contains("390×844", StringComparison.Ordinal));
    }

    // Lê a largura e a altura do cabeçalho do JPEG (marcador SOF), sem depender de biblioteca de imagem.
    private static (int Width, int Height) JpegSize(byte[] jpeg)
    {
        var at = 2;
        while (at + 9 < jpeg.Length)
        {
            if (jpeg[at] != 0xFF) { at++; continue; }
            var marker = jpeg[at + 1];
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
                return ((jpeg[at + 7] << 8) | jpeg[at + 8], (jpeg[at + 5] << 8) | jpeg[at + 6]);
            at += 2 + ((jpeg[at + 2] << 8) | jpeg[at + 3]);
        }
        throw new InvalidDataException("JPEG sem cabeçalho de tamanho.");
    }

    // A medição da acessibilidade com o retrato de verdade do navegador: o gabarito está escrito no HTML das duas páginas de exemplo.
    [Fact]
    public async Task A_conferencia_de_acessibilidade_decide_as_regras_sobre_o_retrato_de_verdade_do_navegador()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Medido só no Windows com o Edge; os outros sistemas ainda não foram rodados.");
        Assert.SkipUnless(AdapterPath() != "", "O executável Mariliz.Browser não foi construído.");
        const string plan = """
            { "contract": "quality.plan.v1", "scenarios": [
              { "id": "boa", "title": "Pagina que atende", "steps": [
                  { "kind": "open", "path": "/a11y-boa" },
                  { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Boa" } },
                  { "kind": "a11y" } ] },
              { "id": "ruim", "title": "Pagina com problemas", "steps": [
                  { "kind": "open", "path": "/a11y-ruim" },
                  { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Ruim" } },
                  { "kind": "a11y" } ] } ] }
            """;
        var id = (await _service.CreateAsync(_projectId, new EnvironmentInput(EnvironmentKinds.Local, _app.BaseUrl, [], [], false), CancellationToken.None)).Assessment.Id;
        var submission = _execution.SetPlan(_projectId, id, JsonNode.Parse(plan));
        Assert.True(submission.Accepted, string.Join("; ", submission.Problems.Select(problem => $"{problem.Code} {problem.Where}")));

        var run = _execution.Start(_projectId, id, submission.Stored!.Hash, []);
        await run.Completion!.WaitAsync(TimeSpan.FromMinutes(3));
        var execution = _execution.GetExecution(_projectId, id)!;

        if (execution.Code == "BROWSER_LAUNCH_FAILED") Assert.Skip("Nem o Edge nem o Chrome estão instalados neste computador.");
        var summary = string.Join("; ", execution.Scenarios.Select(item => $"{item.ScenarioId}={item.State}/{item.Code} [{string.Join(",", item.Steps.Select(step => $"{step.Kind}:{step.State}:{step.Detail}"))}]"));
        Assert.True(ExecutionStates.Finished == execution.State, $"{execution.State} {execution.Code}: {summary}");

        IReadOnlyList<A11yRuleResult> Rules(string scenario) => execution.Scenarios.Single(item => item.ScenarioId == scenario).Steps[^1].Accessibility!;
        string Got(string scenario) => string.Join(" ", Rules(scenario).Select(rule => $"{rule.Rule}={rule.Status}:{rule.Checked}/{rule.Violations}"));

        // Gabarito do HTML: regra=resultado:verificados/violações. Uma divergência conhecida, medida e dita na documentação: o gabarito do
        // HTML manda 1 imagem sem alternativa na página ruim, mas o navegador expõe também o <svg> sem nome (ícone dentro do botão vazio)
        // como imagem, e o retrato não separa uma coisa da outra. São 9 violações verdadeiras achadas, nenhuma perdida, e 1 falso positivo.
        const string good = "button-name=passed:2/0 link-name=passed:6/0 image-alt=passed:1/0 field-name=passed:1/0 heading-name=passed:2/0 heading-order=passed:2/0 landmark-main=passed:1/0 dialog-name=not_applicable:0/0 document-title=passed:1/0";
        const string bad = "button-name=violated:3/2 link-name=passed:5/0 image-alt=violated:2/2 field-name=violated:1/1 heading-name=violated:3/1 heading-order=violated:3/1 landmark-main=violated:1/1 dialog-name=violated:1/1 document-title=violated:1/1";
        Assert.True((ScenarioStates.Passed, ScenarioStates.Failed) == (execution.Scenarios[0].State, execution.Scenarios[1].State), $"{summary} | boa: {Got("boa")} | ruim: {Got("ruim")}");
        Assert.True(bad == Got("ruim"), $"ruim: {Got("ruim")}");
        Assert.True(good == Got("boa"), $"boa: {Got("boa")}");
    }

    [Fact]
    public async Task Um_plano_escrito_a_mao_roda_no_navegador_de_verdade_e_a_senha_nao_aparece_em_nenhum_arquivo()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Medido só no Windows com o Edge; os outros sistemas ainda não foram rodados.");
        Assert.SkipUnless(AdapterPath() != "", "O executável Mariliz.Browser não foi construído.");
        var id = (await _service.CreateAsync(_projectId, new EnvironmentInput(EnvironmentKinds.Local, _app.BaseUrl, [], [], false), CancellationToken.None)).Assessment.Id;
        _service.SetCredentials(_projectId, id, Email, Password);
        var submission = _execution.SetPlan(_projectId, id, JsonNode.Parse(Plan));
        Assert.True(submission.Accepted, string.Join("; ", submission.Problems.Select(problem => $"{problem.Code} {problem.Where}")));

        var run = _execution.Start(_projectId, id, submission.Stored!.Hash, []);
        await run.Completion!.WaitAsync(TimeSpan.FromMinutes(3));
        var execution = _execution.GetExecution(_projectId, id)!;

        if (execution.Code == "BROWSER_LAUNCH_FAILED") Assert.Skip("Nem o Edge nem o Chrome estão instalados neste computador.");
        string State(string scenario) => execution.Scenarios.Single(item => item.ScenarioId == scenario).State;
        string? Code(string scenario) => execution.Scenarios.Single(item => item.ScenarioId == scenario).Code;
        var summary = string.Join("; ", execution.Scenarios.Select(item => $"{item.ScenarioId}={item.State}/{item.Code} [{string.Join(",", item.Steps.Select(step => $"{step.Kind}:{step.State}:{step.Detail}"))}]"));

        Assert.True(ExecutionStates.Finished == execution.State, $"{execution.State} {execution.Code}: {summary}");
        Assert.True(State("login") == ScenarioStates.Passed, summary);
        Assert.True(State("pedidos") == ScenarioStates.Passed, summary);
        Assert.True(State("quebrada") == ScenarioStates.Failed, summary);
        Assert.True((State("ambigua"), Code("ambigua")) == (ScenarioStates.Blocked, ExecutionCodes.LocatorAmbiguous), summary);
        Assert.True((State("escreve"), Code("escreve")) == (ScenarioStates.Failed, ExecutionCodes.UndeclaredWrite), summary);
        Assert.True((State("externo"), Code("externo")) == (ScenarioStates.Blocked, NetworkDenials.Origin), summary);
        // O redirecionamento para um endereço fora da lista não chega a abrir: o nome fixado não resolve o IP literal e o passo fica bloqueado.
        Assert.True(State("redireciona") == ScenarioStates.Blocked, summary);

        // A escrita não declarada foi barrada antes de sair do navegador: a aplicação nunca a recebeu.
        Assert.DoesNotContain("POST /api/apagar", _app.Seen);
        Assert.DoesNotContain(_app.Seen, request => request.Contains("servico-externo", StringComparison.Ordinal));
        Assert.Contains("POST /login", _app.Seen);

        // A senha não está em nenhum arquivo da pasta de dados, nem no resultado, nem na auditoria.
        var everything = string.Join("\n", Directory.EnumerateFiles(_project.DataDir, "*", SearchOption.AllDirectories).Select(File.ReadAllText))
            + System.Text.Json.JsonSerializer.Serialize(execution) + string.Join("\n", _audit.Entries.Select(entry => entry.Detail));
        Assert.DoesNotContain(Password, everything, StringComparison.Ordinal);
        Assert.DoesNotContain(Uri.EscapeDataString(Password), everything, StringComparison.Ordinal);
        Assert.False(_secrets.Status(id).Provided);
        Assert.NotEmpty(execution.Scenarios.Single(item => item.ScenarioId == "login").Evidence);
    }

    [Fact]
    public async Task A_aplicacao_aberta_e_lida_so_por_leitura_e_o_que_nao_abre_vira_link_quebrado()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Medido só no Windows com o Edge; os outros sistemas ainda não foram rodados.");
        Assert.SkipUnless(AdapterPath() != "", "O executável Mariliz.Browser não foi construído.");
        var id = (await _service.CreateAsync(_projectId, new EnvironmentInput(EnvironmentKinds.Local, _app.BaseUrl, [], [], false), CancellationToken.None)).Assessment.Id;

        StoredSurface map;
        try
        {
            map = await _surface.ObserveAsync(_projectId, id, CancellationToken.None);
        }
        catch (EngineException failure) when (failure.Code is ExecutionCodes.BrowserFailed or "BROWSER_LAUNCH_FAILED")
        {
            Assert.Skip("Nem o Edge nem o Chrome estão instalados neste computador.");
            return;
        }

        var summary = string.Join("; ", map.Items.Select(item => $"{item.Kind}:{item.Path}->{item.Target}"));
        Assert.Equal(["/", "/pedidos", "/sobre"], map.Items.Where(item => item.Kind == SurfaceKinds.Page).Select(item => item.Path).Order(StringComparer.Ordinal));
        Assert.True(map.Items.Any(item => item is { Kind: SurfaceKinds.BrokenLink, Path: "/ausente" }), summary);
        Assert.All(map.Items, item => Assert.Equal(SurfaceOrigins.Observed, item.Origin));
        Assert.True(map.Observation!.OtherOrigins >= 1, summary);
        // Só leitura: a aplicação recebeu GET e nenhum outro método, e a sonda do ambiente não conta como escrita.
        Assert.All(_app.Seen, request => Assert.StartsWith("GET ", request));
        Assert.DoesNotContain(_app.Seen, request => request.Contains("fora.example", StringComparison.Ordinal));
        Assert.DoesNotContain(_app.Seen, request => request.Contains('#') || request.Contains("origem=menu", StringComparison.Ordinal));
    }
}
