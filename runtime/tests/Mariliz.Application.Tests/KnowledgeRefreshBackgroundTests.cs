using System.Text.Json.Nodes;
using Mariliz.Application.Engineering;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;

namespace Mariliz.Application.Tests;

// A atualização em segundo plano e o projeto acima do que uma execução lê sozinha. Os arquivos ficam em memória (MemoryProjectFiles) e o
// índice é o dublê com a regra do Python (FakeKnowledgeIndex).
public class KnowledgeRefreshBackgroundTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(30);

    private sealed class Setup : IDisposable
    {
        public TempProject Project { get; } = new();
        public MemoryProjectFiles Files { get; } = new();
        public ReadCounter Reads { get; } = new();
        public FakeKnowledgeIndex Index { get; }
        public string ProjectId { get; }
        public KnowledgeRefreshService Service { get; }
        public EngineSession Session { get; }
        private readonly LocalEngine _engine;
        private readonly CountingFilesFactory _factory;

        public Setup(int guides = 2, TimeSpan? wait = null)
        {
            for (var i = 0; i < guides; i++) Files.Write(Guide(i), $"Guia {i} do projeto: como calcular o frete do carrinho de número {i}.");
            Index = new FakeKnowledgeIndex(Project.DataDir);
            _factory = new CountingFilesFactory(new MemoryFilesFactory(Files), Reads);
            _engine = LocalEngine.Create(Project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
            ProjectId = _engine.Workspace.Authorize(Project.Root).Project!.ProjectId;
            var store = new FileKnowledgeRefreshStore(Project.DataDir);
            Service = new KnowledgeRefreshService(_engine.Workspace, new KnowledgeFeed(_factory), Index, Index, store, Project.DataDir,
                new FakeClock { UtcNow = Now }, store)
            {
                ForegroundWait = wait ?? TimeSpan.FromSeconds(20)
            };
            var profiles = new TechnologyProfileService(_engine.Configure, null!, _engine.Workspace, null!, new FakeClock());
            Session = new EngineSession("test", profiles: profiles, knowledgeRefresh: Service);
        }

        public static string Guide(int number) => $"docs/guia-{number:00000}.md";

        public KnowledgeRefresh Refresh() => Service.RefreshAsync(ProjectId, CancellationToken.None).GetAwaiter().GetResult();

        public WorkflowContextBuilder Context(bool withRefresh, TimeSpan? wait = null) =>
            new(_engine.Workspace, Index, _factory, new SystemProcessRunner(), Project.DataDir, refresh: withRefresh ? Service : null)
            {
                LargeWait = wait ?? WorkflowContextBuilder.LargeProjectWait
            };

        public JsonObject Call(string method, string? projectId = null) =>
            Session.Handle(new JsonObject
            {
                ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method,
                ["params"] = new JsonObject { ["projectId"] = projectId ?? ProjectId }
            }.ToJsonString()).Response;

        /// <summary>Segura a gravação no índice a partir da chamada de número <paramref name="call"/>, até o teste soltar.</summary>
        public Hold HoldSync(int call = 1)
        {
            var hold = new Hold();
            var calls = 0;
            Index.BeforeSync = async ct =>
            {
                if (Interlocked.Increment(ref calls) < call) return;
                hold.Reached.TrySetResult();
                await hold.Release.Task.WaitAsync(ct);
            };
            return hold;
        }

        public void Dispose() => Project.Dispose();
    }

    private sealed class Hold
    {
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private static List<(string Path, string Hash, bool Text)> Sources(JsonObject context) =>
        [.. context["sources"]!.AsArray().Select(item => (item!["path"]!.GetValue<string>(), item["hash"]!.GetValue<string>(), item["text"] is not null))];

    [Fact]
    public void Projeto_acima_do_que_a_execucao_le_sozinha_entra_inteiro_pela_atualizacao()
    {
        using var s = new Setup(guides: KnowledgeSources.InlineFiles + 300);

        var result = s.Refresh();

        Assert.Equal(KnowledgeRefreshOutcomes.Updated, result.Outcome);
        Assert.Equal(0, result.Pending);
        Assert.Equal(KnowledgeSources.InlineFiles + 300, s.Index.Documents.Keys.Count(path => path.StartsWith("docs/", StringComparison.Ordinal)));
        Assert.True(KnowledgeSources.Large(s.Files));
    }

    [Fact]
    public void So_e_grande_o_projeto_com_mais_arquivos_permitidos_do_que_a_execucao_le()
    {
        var files = new MemoryProjectFiles();
        for (var i = 0; i < KnowledgeSources.InlineFiles; i++) files.Write(Setup.Guide(i), "Guia do projeto.");
        // Não contam: a imagem é barrada pelo tipo, o rascunho pela declaração do projeto e o log pelo .gitignore.
        for (var i = 0; i < 50; i++) files.Write($"assets/imagem-{i}.png", "binário");
        for (var i = 0; i < 50; i++) files.Write($"rascunho/ideia-{i}.md", "Rascunho.");
        files.Write("saida.log", "linha de log");
        files.Write(".gitignore", "*.log\n");
        files.Write("spock.yaml", "schema: 1\nknowledge:\n  exclude:\n    - rascunho/\n    - spock.yaml\n");

        Assert.False(KnowledgeSources.Large(files));

        files.Write("docs/mais-um.md", "Guia do projeto.");

        Assert.True(KnowledgeSources.Large(files));
    }

    [Fact]
    public async Task Quem_espera_recebe_o_estado_e_a_atualizacao_continua_ate_o_fim()
    {
        using var s = new Setup(guides: 3, wait: TimeSpan.FromMilliseconds(50));
        var hold = s.HoldSync();

        var answer = s.Call(ProtocolMethods.EngineeringKnowledgeRefresh)["result"]!;
        await hold.Reached.Task.WaitAsync(Soon);
        // Com a gravação segura, este pedido só pode devolver a atualização que já está rodando.
        var work = s.Service.StartDetached(s.ProjectId, KnowledgeRefreshMode.Reconcile);
        var during = s.Call(ProtocolMethods.EngineeringKnowledgeRefreshStatus)["result"]!;

        Assert.Equal(KnowledgeRefreshOutcomes.Running, answer["outcome"]!.GetValue<string>());
        Assert.Equal(KnowledgeRefreshStages.Writing, during["progress"]!["stage"]!.GetValue<string>());
        var sources = during["progress"]!["sources"]!.GetValue<int>();
        Assert.True(sources >= 3);
        Assert.Equal(sources, during["progress"]!["pending"]!.GetValue<int>());
        Assert.Equal(0, during["progress"]!["written"]!.GetValue<int>());
        Assert.Null(during["last"]);
        // A resposta "running" não foi gravada como última atualização.
        Assert.Null(s.Service.Last(s.ProjectId));

        hold.Release.SetResult();
        var finished = await work.WaitAsync(Soon);

        Assert.Equal(KnowledgeRefreshOutcomes.Updated, finished.Outcome);
        // Desistir de esperar não interrompeu nem repetiu o trabalho: foi um pedido só ao índice.
        Assert.Single(s.Index.Requests);
        var after = s.Call(ProtocolMethods.EngineeringKnowledgeRefreshStatus)["result"]!;
        Assert.Null(after["progress"]);
        Assert.Equal(KnowledgeRefreshOutcomes.Updated, after["last"]!["outcome"]!.GetValue<string>());
    }

    [Fact]
    public async Task Enquanto_os_arquivos_sao_lidos_o_estado_diz_que_esta_lendo()
    {
        using var s = new Setup(guides: 3);
        using var reading = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        s.Files.BeforeEnumerate = () =>
        {
            reading.Set();
            release.Wait(Soon);
        };

        var work = s.Service.StartDetached(s.ProjectId, KnowledgeRefreshMode.Reconcile);
        Assert.True(reading.Wait(Soon));
        var progress = s.Service.Status(s.ProjectId).Progress;
        release.Set();
        await work.WaitAsync(Soon);

        Assert.NotNull(progress);
        Assert.Equal(KnowledgeRefreshStages.Reading, progress.Stage);
        Assert.Equal((0, 0, 0), (progress.Sources, progress.Written, progress.Pending));
        Assert.Equal(Now, progress.StartedAt);
        Assert.Null(s.Service.Status(s.ProjectId).Progress);
    }

    [Fact]
    public async Task Pedidos_ao_mesmo_tempo_sao_a_mesma_atualizacao_e_a_conferencia_completa_nao_pega_carona_no_caminho_rapido()
    {
        using var s = new Setup(guides: 3);
        var hold = s.HoldSync();

        var fast = s.Service.StartDetached(s.ProjectId, KnowledgeRefreshMode.Fast);
        var sameFast = s.Service.StartDetached(s.ProjectId, KnowledgeRefreshMode.Fast);
        await hold.Reached.Task.WaitAsync(Soon);
        var full = s.Service.StartDetached(s.ProjectId, KnowledgeRefreshMode.Reconcile);
        var fastAfterFull = s.Service.StartDetached(s.ProjectId, KnowledgeRefreshMode.Fast);
        hold.Release.SetResult();
        await Task.WhenAll(fast, full).WaitAsync(Soon);

        Assert.Same(fast, sameFast);
        Assert.NotSame(fast, full);
        // Quem pede o caminho rápido com a conferência completa na fila fica com ela: cobre o que ele pediu.
        Assert.Same(full, fastAfterFull);
        Assert.Equal(KnowledgeRefreshOutcomes.Updated, (await fast).Outcome);
        Assert.Equal(KnowledgeRefreshOutcomes.UpToDate, (await full).Outcome);
    }

    [Fact]
    public async Task Orcamento_esgotado_no_meio_deixa_o_estado_parcial_e_a_proxima_parte_do_indice()
    {
        using var s = new Setup(guides: 3);
        // Cinco arquivos no teto por arquivo não cabem numa rodada de texto: a atualização precisa de duas.
        for (var i = 0; i < 5; i++) s.Files.Write($"docs/manual-{i}.md", new string((char)('a' + i), KnowledgeSources.MaxChars));
        using var budget = new CancellationTokenSource();
        var calls = 0;
        s.Index.BeforeSync = ct =>
        {
            if (++calls == 2) budget.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => s.Service.RefreshAsync(s.ProjectId, budget.Token));

        var partial = s.Service.Last(s.ProjectId);
        Assert.NotNull(partial);
        Assert.Equal(KnowledgeRefreshOutcomes.Partial, partial.Outcome);
        Assert.True(partial.Pending > 0);
        Assert.Equal(s.Index.Documents.Count, partial.Documents);
        Assert.Null(s.Service.Status(s.ProjectId).Progress);

        s.Index.BeforeSync = null;
        var written = s.Index.Documents.Keys.ToHashSet(StringComparer.Ordinal);
        var before = s.Index.Requests.Count;
        var resumed = s.Refresh();

        Assert.Equal(KnowledgeRefreshOutcomes.Updated, resumed.Outcome);
        Assert.Equal(0, resumed.Pending);
        // Parte do que o índice já tem: o texto do que foi gravado antes do corte não viaja de novo.
        var resent = s.Index.Requests.Skip(before).SelectMany(request => request["sources"]!.AsArray())
            .Where(source => source!["text"] is not null).Select(source => source!["path"]!.GetValue<string>());
        Assert.DoesNotContain(resent, written.Contains);
    }

    [Fact]
    public void O_estado_de_um_projeto_que_nao_esta_aberto_e_recusado()
    {
        using var s = new Setup();

        var response = s.Call(ProtocolMethods.EngineeringKnowledgeRefreshStatus, "p-ffffffffffff");

        Assert.Null(response["result"]);
        Assert.NotNull(response["error"]);
        Assert.Empty(s.Index.Requests);
    }

    // A mesma resposta que a tela Conhecimento lê enquanto acompanha a atualização.
    [Fact]
    public async Task O_estado_pelo_protocolo_segue_a_fixture_do_contrato()
    {
        using var s = new Setup(guides: 3);
        for (var i = 0; i < 5; i++) s.Files.Write($"docs/manual-{i}.md", new string((char)('a' + i), KnowledgeSources.MaxChars));
        var hold = s.HoldSync(call: 2);

        var work = s.Service.StartDetached(s.ProjectId, KnowledgeRefreshMode.Reconcile);
        await hold.Reached.Task.WaitAsync(Soon);
        var result = s.Call(ProtocolMethods.EngineeringKnowledgeRefreshStatus)["result"]!;
        hold.Release.SetResult();
        await work.WaitAsync(Soon);

        Assert.True(result["progress"]!["written"]!.GetValue<int>() > 0);
        Assert.True(result["progress"]!["pending"]!.GetValue<int>() > 0);
        var text = result.ToJsonString(new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).Replace(s.ProjectId, "p-000000000001").ReplaceLineEndings("\n");
        var path = ContractFiles.Path_("fixtures", "engineering", "knowledge-refresh-status.json");
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            File.WriteAllText(path, text + "\n");
            return;
        }
        Assert.True(text == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            "knowledge.refresh.status: a resposta mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1 e ajuste o Zod da interface.");
    }

    [Fact]
    public async Task Num_projeto_grande_a_execucao_manda_a_lista_sem_texto_e_nao_le_o_projeto()
    {
        using var s = new Setup(guides: KnowledgeSources.InlineFiles + 1);
        s.Refresh();
        s.Reads.Reset();

        var context = await s.Context(withRefresh: false).BuildAsync(s.ProjectId, CancellationToken.None);

        var sources = Sources(context);
        Assert.Equal(s.Index.Documents.Count, sources.Count);
        Assert.All(sources, source => Assert.False(source.Text));
        Assert.All(sources, source => Assert.Equal(s.Index.Documents[source.Path], source.Hash));
        Assert.DoesNotContain(s.Reads.Texts, path => path.StartsWith("docs/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Num_projeto_grande_o_que_mudou_vai_como_pendente_e_nada_do_indice_sai_da_lista()
    {
        using var s = new Setup(guides: KnowledgeSources.InlineFiles + 1);
        s.Refresh();
        var (changed, removed, added) = (Setup.Guide(1), Setup.Guide(2), "docs/novo.md");
        var (oldHash, removedHash) = (s.Index.Documents[changed], s.Index.Documents[removed]);
        s.Files.Write(changed, "Guia reescrito: o frete agora é calculado por faixa de peso.");
        s.Files.Remove(removed);
        s.Files.Write(added, "Guia novo: como estornar um pedido cancelado.");
        var documents = s.Index.Documents.Count;
        // A atualização em segundo plano leu o projeto, mas ainda não gravou: a execução não espera por ela.
        var hold = s.HoldSync();
        // Esperar a leitura chegar ao ponto de espera tira a corrida entre a thread da atualização e o prazo curto da execução.
        var work = s.Service.StartDetached(s.ProjectId, KnowledgeRefreshMode.Fast);
        await hold.Reached.Task.WaitAsync(Soon);

        var context = await s.Context(withRefresh: true, wait: TimeSpan.FromMilliseconds(100)).BuildAsync(s.ProjectId, CancellationToken.None);

        var sources = Sources(context).ToDictionary(source => source.Path);
        Assert.All(sources.Values, source => Assert.False(source.Text));
        Assert.Equal(documents + 1, sources.Count);
        Assert.NotEqual(oldHash, sources[changed].Hash);
        Assert.Equal(removedHash, sources[removed].Hash);
        Assert.Contains(added, sources.Keys);
        Assert.Equal(documents, s.Index.Documents.Count);

        hold.Release.SetResult();
        await work.WaitAsync(Soon);
        Assert.DoesNotContain(removed, s.Index.Documents.Keys);
        Assert.Contains(added, s.Index.Documents.Keys);
        Assert.Equal(sources[changed].Hash, s.Index.Documents[changed]);
    }

    [Fact]
    public async Task Num_projeto_grande_sem_indice_a_execucao_nao_manda_lista_vazia()
    {
        using var s = new Setup(guides: KnowledgeSources.InlineFiles + 1);

        var context = await s.Context(withRefresh: false).BuildAsync(s.ProjectId, CancellationToken.None);

        // Lista vazia apagaria o que a atualização gravasse nesse meio-tempo; sem lista, o fluxo diz que o índice não está pronto.
        Assert.Null(context["sources"]);
        Assert.Equal(s.Project.DataDir, context["knowledgeRoot"]!.GetValue<string>());
        Assert.Empty(s.Index.Requests);
    }

    [Fact]
    public async Task No_limite_do_que_a_execucao_le_ela_continua_mandando_o_texto()
    {
        using var s = new Setup(guides: 3);

        var context = await s.Context(withRefresh: true).BuildAsync(s.ProjectId, CancellationToken.None);

        var guides = Sources(context).Where(source => source.Path.StartsWith("docs/", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, guides.Count);
        Assert.All(guides, source => Assert.True(source.Text));
        // A execução pequena não aciona a atualização em segundo plano: ela mesma alimenta o índice, como antes.
        Assert.Empty(s.Index.Requests);
    }
}
