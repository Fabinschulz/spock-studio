using System.Net;
using System.Text;
using Mariliz.Application.Execution;
using Mariliz.Application.Models.Local;
using Mariliz.Infrastructure.Local;

namespace Mariliz.Application.Tests;

public class LocalFitPolicyTests
{
    private const long Gb = 1_000_000_000;
    private static LocalModelSpec Spec(string reference) => LocalModelCatalog.Find(reference)!;

    [Theory]
    [InlineData(16, LocalFits.Fits)]
    [InlineData(8, LocalFits.Fits)]
    [InlineData(6, LocalFits.Tight)]
    [InlineData(4, LocalFits.TooLarge)]
    [InlineData(0, LocalFits.Unknown)]
    public void Um_modelo_de_8_GB_de_memoria_cabe_aperta_ou_nao_cabe_pela_memoria_total(int totalGb, string expected) =>
        Assert.Equal(expected, LocalFitPolicy.Classify(Spec("qwen2.5-coder:7b"), totalGb * Gb));

    [Theory]
    // 8 GB: só coding cabe com folga (general pede ≥9 GB com headroom).
    [InlineData(8, "qwen2.5-coder:1.5b", null)]
    [InlineData(16, "qwen2.5-coder:7b", "llama3.1:8b")]
    // 32 GB: general sobe para gemma4:12b (maior RamGb que ainda cabe).
    [InlineData(32, "qwen2.5-coder:14b", "gemma4:12b")]
    public void Recomenda_o_maior_modelo_de_cada_categoria_que_cabe_com_folga(int totalGb, string coding, string? general)
    {
        var recommended = LocalFitPolicy.Recommended(LocalModelCatalog.All, totalGb * Gb);

        Assert.Contains(coding, recommended);
        if (general is null)
        {
            Assert.Single(recommended);
            return;
        }

        Assert.Contains(general, recommended);
        Assert.Equal(2, recommended.Count);
    }

    [Fact]
    public void Sem_leitura_da_memoria_nao_recomenda_nada() =>
        Assert.Empty(LocalFitPolicy.Recommended(LocalModelCatalog.All, 0));

    [Fact]
    public void O_disco_precisa_do_tamanho_do_modelo_com_uma_folga_mas_a_leitura_que_falhou_nao_bloqueia()
    {
        var spec = Spec("qwen2.5-coder:14b");

        Assert.False(LocalFitPolicy.HasRoomFor(spec, spec.SizeBytes));
        Assert.True(LocalFitPolicy.HasRoomFor(spec, spec.SizeBytes + spec.SizeBytes / 10));
        Assert.True(LocalFitPolicy.HasRoomFor(spec, 0));
    }
}

public class LocalEngineAllowlistTests
{
    [Fact]
    public void So_o_destino_exato_do_motor_em_loopback_passa() => Assert.NotNull(LocalEngines.ByEndpoint(LocalEngines.Ollama.ChatEndpoint));

    [Theory]
    [InlineData("http://127.0.0.1:9999/v1/chat/completions")]
    [InlineData("http://localhost:11434/v1/chat/completions")]
    [InlineData("http://192.168.0.10:11434/v1/chat/completions")]
    [InlineData("https://127.0.0.1:11434/v1/chat/completions")]
    [InlineData("http://127.0.0.1:11434/api/pull")]
    public void Qualquer_outro_endereco_e_recusado(string url) => Assert.Null(LocalEngines.ByEndpoint(new Uri(url)));
}

public class FileLocalModelSelectionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "spock-local-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Guarda_a_escolha_e_a_devolve_depois_de_reabrir()
    {
        new FileLocalModelSelection(_root).Write("qwen3:4b");

        Assert.Equal("qwen3:4b", new FileLocalModelSelection(_root).Read());
    }

    [Fact]
    public void Nome_fora_do_catalogo_nao_e_gravado()
    {
        var store = new FileLocalModelSelection(_root);

        Assert.Throws<InvalidOperationException>(() => store.Write("qualquer:coisa"));
        Assert.Null(store.Read());
    }

    [Fact]
    public void Arquivo_adulterado_com_nome_fora_do_catalogo_vira_sem_escolha()
    {
        var folder = Path.Combine(_root, "models", "local");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "selection.json"), "{\"model\":\"../../etc\"}");

        Assert.Null(new FileLocalModelSelection(_root).Read());
    }

    [Fact]
    public void Limpar_desfaz_a_escolha()
    {
        var store = new FileLocalModelSelection(_root);
        store.Write("qwen3:4b");

        store.Clear();

        Assert.Null(store.Read());
    }
}

public class LocalModelServiceTests
{
    private const long Gb = 1_000_000_000;

    private sealed class FakeEngine : ILocalModelEngine
    {
        public bool Reachable = true;
        public List<string> Installed = [];
        public TaskCompletionSource Release = new();
        public bool PullStarted;
        public readonly List<string> Removed = [];

        public LocalEngineSpec Spec => LocalEngines.Ollama;

        public Task<LocalEngineProbe> ProbeAsync(CancellationToken ct) => Task.FromResult(new LocalEngineProbe(Reachable, Reachable ? [.. Installed] : []));

        public async Task PullAsync(string modelRef, IProgress<LocalPullProgress> progress, CancellationToken ct)
        {
            PullStarted = true;
            progress.Report(new LocalPullProgress("pulling", 1 * Gb, 4 * Gb));
            await Release.Task.WaitAsync(ct);
            Installed.Add(modelRef);
        }

        public Task RemoveAsync(string modelRef, CancellationToken ct)
        {
            Removed.Add(modelRef);
            Installed.Remove(modelRef);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeHardware(long memory = 16 * Gb, long disk = 100 * Gb) : ILocalHardwareProbe
    {
        public LocalHardware Read() => new(memory, disk);
    }

    private sealed class MemorySelection : ILocalModelSelection
    {
        public string? Chosen;
        public string? Read() => Chosen;
        public void Write(string modelRef) => Chosen = modelRef;
        public void Clear() => Chosen = null;
    }

    private readonly FakeEngine _engine = new();
    private readonly MemorySelection _selection = new();

    private LocalModelService Service(long disk = 100 * Gb) => new(_engine, new FakeHardware(disk: disk), _selection);

    private static async Task Eventually(Func<Task<bool>> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(5);
        while (!await condition())
        {
            Assert.True(DateTime.UtcNow < until, "A condição não aconteceu a tempo.");
            await Task.Delay(10);
        }
    }

    private static LocalModelState Model(LocalModelsStatus status, string reference) => status.Models.Single(model => model.Ref == reference);

    [Fact]
    public async Task O_estado_mostra_o_motor_o_catalogo_inteiro_e_a_recomendacao_pela_memoria()
    {
        var status = await Service().StatusAsync(CancellationToken.None);

        Assert.True(status.Engine.Available);
        Assert.Equal(LocalModelCatalog.All.Count, status.Models.Count);
        Assert.True(Model(status, "qwen2.5-coder:7b").Recommended);
        Assert.False(Model(status, "qwen2.5-coder:14b").Recommended);
        Assert.All(status.Models, model => Assert.Equal(LocalModelStates.Available, model.State));
    }

    [Fact]
    public async Task Motor_desligado_aparece_como_indisponivel_sem_falhar()
    {
        _engine.Reachable = false;

        var status = await Service().StatusAsync(CancellationToken.None);

        Assert.False(status.Engine.Available);
        Assert.Equal("https://ollama.com/download", status.Engine.DownloadUrl);
    }

    [Fact]
    public async Task Modelo_instalado_e_o_escolhido_ficam_ativos()
    {
        _engine.Installed = ["qwen2.5-coder:7b", "qwen3:4b"];
        _selection.Chosen = "qwen3:4b";

        var status = await Service().StatusAsync(CancellationToken.None);

        Assert.Equal(LocalModelStates.Installed, Model(status, "qwen2.5-coder:7b").State);
        Assert.Equal(LocalModelStates.Active, Model(status, "qwen3:4b").State);
        Assert.Equal("qwen3:4b", status.Active);
    }

    [Fact]
    public async Task A_escolha_de_um_modelo_que_o_motor_nao_tem_mais_nao_vale()
    {
        _selection.Chosen = "qwen3:4b";

        var status = await Service().StatusAsync(CancellationToken.None);

        Assert.Null(status.Active);
        Assert.Equal(LocalModelStates.Available, Model(status, "qwen3:4b").State);
    }

    [Fact]
    public async Task Baixar_volta_na_hora_com_o_andamento_e_termina_instalado()
    {
        var service = Service();

        var started = await service.StartPullAsync("qwen2.5-coder:7b", CancellationToken.None);

        Assert.Equal(LocalModelStates.Downloading, Model(started, "qwen2.5-coder:7b").State);
        await Eventually(async () => Model(await service.StatusAsync(CancellationToken.None), "qwen2.5-coder:7b").Pull is { Completed: > 0 });
        var progress = Model(await service.StatusAsync(CancellationToken.None), "qwen2.5-coder:7b").Pull!;
        Assert.Equal(4 * Gb, progress.Total);

        _engine.Release.SetResult();
        await Eventually(async () => Model(await service.StatusAsync(CancellationToken.None), "qwen2.5-coder:7b").State == LocalModelStates.Installed);
    }

    [Fact]
    public async Task Pedir_o_mesmo_download_de_novo_nao_abre_um_segundo()
    {
        var service = Service();
        await service.StartPullAsync("qwen3:4b", CancellationToken.None);

        var again = await service.StartPullAsync("qwen3:4b", CancellationToken.None);

        Assert.Equal(LocalModelStates.Downloading, Model(again, "qwen3:4b").State);
        _engine.Release.SetResult();
    }

    [Fact]
    public async Task Cancelar_interrompe_o_download_e_o_modelo_volta_a_disponivel()
    {
        var service = Service();
        await service.StartPullAsync("qwen3:4b", CancellationToken.None);

        await service.CancelPullAsync("qwen3:4b", CancellationToken.None);

        await Eventually(async () => Model(await service.StatusAsync(CancellationToken.None), "qwen3:4b").State == LocalModelStates.Available);
        Assert.DoesNotContain("qwen3:4b", _engine.Installed);
    }

    [Fact]
    public async Task Sem_espaco_em_disco_recusa_antes_de_baixar()
    {
        var failure = await Assert.ThrowsAsync<EngineException>(() => Service(disk: 1 * Gb).StartPullAsync("qwen2.5-coder:14b", CancellationToken.None));

        Assert.Equal("LOCAL_MODEL_NO_DISK", failure.Code);
        Assert.False(_engine.PullStarted);
    }

    [Fact]
    public async Task Sem_o_motor_rodando_recusa_baixar_e_diz_o_que_fazer()
    {
        _engine.Reachable = false;

        var failure = await Assert.ThrowsAsync<EngineException>(() => Service().StartPullAsync("qwen3:4b", CancellationToken.None));

        Assert.Equal("LOCAL_ENGINE_UNAVAILABLE", failure.Code);
        Assert.Contains("Abra o Ollama", failure.Message);
    }

    [Fact]
    public async Task Nome_fora_do_catalogo_e_recusado_em_todas_as_acoes()
    {
        var service = Service();

        foreach (var action in new Func<Task>[]
                 {
                     () => service.StartPullAsync("evil;rm -rf", CancellationToken.None),
                     () => service.CancelPullAsync("evil", CancellationToken.None),
                     () => service.RemoveAsync("evil", CancellationToken.None),
                     () => service.ActivateAsync("evil", CancellationToken.None)
                 })
            Assert.Equal("LOCAL_MODEL_UNKNOWN", (await Assert.ThrowsAsync<EngineException>(action)).Code);
        Assert.False(_engine.PullStarted);
    }

    [Fact]
    public async Task Falha_do_download_fica_registrada_ate_a_proxima_tentativa()
    {
        var failing = new FailingEngine();
        var service = new LocalModelService(failing, new FakeHardware(), _selection);

        await service.StartPullAsync("qwen3:4b", CancellationToken.None);

        await Eventually(async () => Model(await service.StatusAsync(CancellationToken.None), "qwen3:4b").Error is not null);
        var state = Model(await service.StatusAsync(CancellationToken.None), "qwen3:4b");
        Assert.Equal(LocalModelStates.Available, state.State);
        Assert.Contains("Ollama", state.Error);
    }

    private sealed class FailingEngine : ILocalModelEngine
    {
        public LocalEngineSpec Spec => LocalEngines.Ollama;
        public Task<LocalEngineProbe> ProbeAsync(CancellationToken ct) => Task.FromResult(new LocalEngineProbe(true, []));
        public Task PullAsync(string modelRef, IProgress<LocalPullProgress> progress, CancellationToken ct) =>
            throw new EngineException("LOCAL_MODEL_PULL_FAILED", "O Ollama não conseguiu baixar o modelo.");
        public Task RemoveAsync(string modelRef, CancellationToken ct) => Task.CompletedTask;
    }

    [Fact]
    public async Task Ativar_exige_o_modelo_instalado_e_guarda_a_escolha()
    {
        var service = Service();
        var missing = await Assert.ThrowsAsync<EngineException>(() => service.ActivateAsync("qwen3:4b", CancellationToken.None));
        Assert.Equal("LOCAL_MODEL_NOT_INSTALLED", missing.Code);

        _engine.Installed = ["qwen3:4b"];
        var status = await service.ActivateAsync("qwen3:4b", CancellationToken.None);

        Assert.Equal("qwen3:4b", _selection.Chosen);
        Assert.Equal(LocalModelStates.Active, Model(status, "qwen3:4b").State);
    }

    [Fact]
    public async Task Ativar_sem_nome_desfaz_a_escolha()
    {
        _selection.Chosen = "qwen3:4b";

        await Service().ActivateAsync(null, CancellationToken.None);

        Assert.Null(_selection.Chosen);
    }

    [Fact]
    public async Task Remover_apaga_no_motor_e_desfaz_a_escolha_se_era_o_modelo_ativo()
    {
        _engine.Installed = ["qwen3:4b", "qwen2.5:7b"];
        _selection.Chosen = "qwen3:4b";
        var service = Service();

        var status = await service.RemoveAsync("qwen3:4b", CancellationToken.None);

        Assert.Equal(["qwen3:4b"], _engine.Removed);
        Assert.Null(_selection.Chosen);
        Assert.Equal(LocalModelStates.Available, Model(status, "qwen3:4b").State);
        Assert.Equal(LocalModelStates.Installed, Model(status, "qwen2.5:7b").State);
    }
}

public class OllamaEngineTests
{
    private sealed class Scripted(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        public readonly List<(HttpMethod Method, string Path, string Body)> Calls = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls.Add((request.Method, request.RequestUri!.AbsolutePath, request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
            return reply(request);
        }
    }

    private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class Down : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException(HttpRequestError.ConnectionError);
    }

    private sealed class Capture : IProgress<LocalPullProgress>
    {
        public readonly List<LocalPullProgress> Reports = [];
        public void Report(LocalPullProgress value) => Reports.Add(value);
    }

    [Fact]
    public async Task Motor_desligado_e_uma_resposta_nao_uma_falha()
    {
        var probe = await new OllamaEngine(new Down()).ProbeAsync(CancellationToken.None);

        Assert.False(probe.Reachable);
        Assert.Empty(probe.Installed);
    }

    [Fact]
    public async Task Lista_os_nomes_dos_modelos_instalados()
    {
        var handler = new Scripted(_ => Json("{\"models\":[{\"name\":\"qwen3:4b\"},{\"name\":\"llama3.2:3b\"}]}"));

        var probe = await new OllamaEngine(handler).ProbeAsync(CancellationToken.None);

        Assert.True(probe.Reachable);
        Assert.Equal(["qwen3:4b", "llama3.2:3b"], probe.Installed);
        Assert.Equal("/api/tags", handler.Calls.Single().Path);
    }

    [Fact]
    public async Task Resposta_que_nao_e_JSON_conta_como_motor_que_nao_responde()
    {
        var probe = await new OllamaEngine(new Scripted(_ => Json("<html>"))).ProbeAsync(CancellationToken.None);

        Assert.False(probe.Reachable);
    }

    [Fact]
    public async Task O_download_soma_as_camadas_e_termina_no_sucesso()
    {
        var stream = string.Join('\n',
            "{\"status\":\"pulling manifest\"}",
            "{\"status\":\"pulling a\",\"digest\":\"sha256:a\",\"total\":100,\"completed\":10}",
            "{\"status\":\"pulling b\",\"digest\":\"sha256:b\",\"total\":50,\"completed\":0}",
            "{\"status\":\"pulling a\",\"digest\":\"sha256:a\",\"total\":100,\"completed\":100}",
            "{\"status\":\"success\"}");
        var handler = new Scripted(_ => Json(stream));
        var progress = new Capture();

        await new OllamaEngine(handler).PullAsync("qwen3:4b", progress, CancellationToken.None);

        Assert.Equal(new LocalPullProgress("pulling a", 100, 150), progress.Reports[^2]);
        Assert.Equal("success", progress.Reports[^1].Status);
        var call = handler.Calls.Single();
        Assert.Equal((HttpMethod.Post, "/api/pull"), (call.Method, call.Path));
        Assert.Contains("\"model\":\"qwen3:4b\"", call.Body);
    }

    [Fact]
    public async Task Erro_no_meio_do_download_vira_falha_sem_repetir_o_texto_do_motor()
    {
        var handler = new Scripted(_ => Json("{\"status\":\"pulling manifest\"}\n{\"error\":\"detalhe interno do motor\"}"));

        var failure = await Assert.ThrowsAsync<EngineException>(() => new OllamaEngine(handler).PullAsync("qwen3:4b", new Capture(), CancellationToken.None));

        Assert.Equal("LOCAL_MODEL_PULL_FAILED", failure.Code);
        Assert.DoesNotContain("detalhe interno", failure.Message);
    }

    [Fact]
    public async Task Conexao_que_cai_no_download_pede_para_tentar_de_novo()
    {
        var failure = await Assert.ThrowsAsync<EngineException>(() => new OllamaEngine(new Down()).PullAsync("qwen3:4b", new Capture(), CancellationToken.None));

        Assert.Equal("LOCAL_ENGINE_UNAVAILABLE", failure.Code);
        Assert.Contains("retoma", failure.Message);
    }

    [Fact]
    public async Task Apagar_usa_o_metodo_DELETE_e_aceita_o_que_ja_nao_existe()
    {
        var handler = new Scripted(_ => Json("{}", HttpStatusCode.NotFound));

        await new OllamaEngine(handler).RemoveAsync("qwen3:4b", CancellationToken.None);

        Assert.Equal((HttpMethod.Delete, "/api/delete"), (handler.Calls.Single().Method, handler.Calls.Single().Path));
    }

    [Fact]
    public async Task Recusa_do_motor_ao_apagar_e_falha()
    {
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            new OllamaEngine(new Scripted(_ => Json("{}", HttpStatusCode.InternalServerError))).RemoveAsync("qwen3:4b", CancellationToken.None));

        Assert.Equal("LOCAL_ENGINE_ERROR", failure.Code);
    }
}
