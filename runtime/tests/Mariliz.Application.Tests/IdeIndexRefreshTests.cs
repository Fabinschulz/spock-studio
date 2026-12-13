using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Mcp;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// A busca do processo da IDE com o índice conferido antes. O índice é o dublê em memória (FakeKnowledgeIndex); a atualização é a de verdade.
public sealed class IdeIndexRefreshTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private const string Frete = "public class Frete\n{\n    // calculo de frete do carrinho\n}\n";

    private readonly TempProject _project = new();
    private readonly MemoryAudit _audit = new();
    private readonly FakeClock _clock = new() { UtcNow = Now };
    private readonly List<string> _order = [];
    private readonly FakeKnowledgeIndex _index;
    private readonly string _projectId;

    public IdeIndexRefreshTests()
    {
        _project.Write("README.md", "Guia do projeto: como calcular o frete do carrinho.");
        _index = new FakeKnowledgeIndex(_project.DataDir) { BeforeSync = _ => { Mark("sync"); return Task.CompletedTask; } };
        _projectId = Workspace().Authorize(_project.Root).Project!.ProjectId;
    }

    public void Dispose() => _project.Dispose();

    private void Mark(string step)
    {
        lock (_order) _order.Add(step);
    }

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    // Como o processo da IDE monta: pasta relida a cada atualização, mesma lista de fontes do aplicativo.
    private Task<KnowledgeRefresh> Refresh(string projectId, CancellationToken ct) => RefreshWith(_index, _index, projectId, ct);

    private Task<KnowledgeRefresh> RefreshWith(IAiRuntime runtime, IKnowledgeIndexRuntime index, string projectId, CancellationToken ct)
    {
        var workspace = Workspace();
        var feed = new KnowledgeFeed(new LocalProjectFilesFactory(), memory: new DecisionMemory(workspace, new FileDecisionStore(_project.DataDir)));
        return new KnowledgeRefreshService(workspace, feed, runtime, index, new FileKnowledgeRefreshStore(_project.DataDir), _project.DataDir, _clock)
            .RefreshAsync(projectId, ct);
    }

    private IdeIndexRefresh Upkeep(Func<string, CancellationToken, Task<KnowledgeRefresh>>? refresh = null, TimeSpan? wait = null,
        CancellationToken lifetime = default, FakeSearch? inner = null) =>
        new(inner ?? new FakeSearch(Mark), refresh ?? Refresh, _clock, _audit, lifetime) { Wait = wait ?? IdeIndexRefresh.DefaultWait };

    private JsonObject Request() => new()
    {
        ["schema"] = "ai.knowledge.search.v1", ["projectId"] = _projectId, ["query"] = "frete", ["knowledgeRoot"] = _project.DataDir, ["limit"] = 5
    };

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 400 && !done(); i++) await Task.Delay(10);
        Assert.True(done(), "A atualização em segundo plano não terminou.");
    }

    [Fact]
    public async Task EnsureFresh_atualiza_o_indice_sem_buscar_e_registra_na_auditoria()
    {
        _project.Write("src/Frete.cs", Frete);
        var upkeep = Upkeep();

        await upkeep.EnsureFreshAsync(_projectId);

        Assert.Equal(["sync"], _order);
        Assert.Equal(IdeIndexState.Current, upkeep.State(_projectId));
        Assert.Equal(AuditActions.IdeIndexRefreshed, Assert.Single(_audit.Entries).Action);
    }

    [Fact]
    public async Task A_primeira_busca_da_sessao_atualiza_o_indice_antes_de_buscar_e_registra_na_auditoria()
    {
        // O aplicativo nunca abriu este projeto: o índice não existe, e o arquivo foi escrito com ele fechado.
        _project.Write("src/Frete.cs", Frete);
        var upkeep = Upkeep();
        Assert.Equal(IdeIndexState.NotChecked, upkeep.State(_projectId));

        await upkeep.SearchKnowledgeAsync(Request(), CancellationToken.None);

        Assert.Equal(["sync", "search"], _order);
        Assert.Contains("src/Frete.cs", _index.Documents.Keys);
        Assert.Contains("README.md", _index.Documents.Keys);
        Assert.Equal(IdeIndexState.Current, upkeep.State(_projectId));
        var (action, detail) = Assert.Single(_audit.Entries);
        Assert.Equal(AuditActions.IdeIndexRefreshed, action);
        var recorded = JsonNode.Parse(detail)!;
        Assert.Equal(_projectId, recorded["projectId"]!.GetValue<string>());
        Assert.Equal(KnowledgeRefreshOutcomes.Updated, recorded["outcome"]!.GetValue<string>());
        Assert.Equal(_index.Documents.Count, recorded["documents"]!.GetValue<int>());
        // A trilha diz o que foi feito, não o que o projeto tem dentro.
        Assert.DoesNotContain("Frete", detail, StringComparison.Ordinal);

        await upkeep.SearchKnowledgeAsync(Request(), CancellationToken.None);

        Assert.Equal(["sync", "search", "search"], _order);
        Assert.Single(_audit.Entries);
    }

    [Fact]
    public async Task Depois_do_intervalo_a_busca_confere_de_novo_e_acha_o_que_mudou_durante_a_sessao()
    {
        var upkeep = Upkeep();
        await upkeep.SearchKnowledgeAsync(Request(), CancellationToken.None);

        _project.Write("src/Frete.cs", Frete);
        _clock.UtcNow = Now + IdeIndexRefresh.DefaultRecheck - TimeSpan.FromSeconds(1);
        await upkeep.SearchKnowledgeAsync(Request(), CancellationToken.None);
        Assert.DoesNotContain("src/Frete.cs", _index.Documents.Keys);

        _clock.UtcNow = Now + IdeIndexRefresh.DefaultRecheck;
        await upkeep.SearchKnowledgeAsync(Request(), CancellationToken.None);

        Assert.Contains("src/Frete.cs", _index.Documents.Keys);
        Assert.Equal(2, _audit.Entries.Count);
        Assert.All(_audit.Entries, entry => Assert.Equal(AuditActions.IdeIndexRefreshed, entry.Action));
    }

    [Fact]
    public async Task Projeto_que_nao_mudou_e_conferido_sem_gravar_no_indice()
    {
        await Upkeep().SearchKnowledgeAsync(Request(), CancellationToken.None);
        var written = _index.Requests.Count;

        // Outra janela da IDE: outro processo, o mesmo índice no disco.
        var other = Upkeep();
        await other.SearchKnowledgeAsync(Request(), CancellationToken.None);

        Assert.Equal(written, _index.Requests.Count);
        Assert.Equal(IdeIndexState.Current, other.State(_projectId));
        Assert.Contains(KnowledgeRefreshOutcomes.UpToDate, _audit.Entries[^1].Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Atualizacao_demorada_nao_segura_a_busca_e_termina_em_segundo_plano_sem_ser_repetida()
    {
        var gate = new TaskCompletionSource();
        var started = 0;
        var upkeep = Upkeep(async (projectId, ct) =>
        {
            Interlocked.Increment(ref started);
            await gate.Task.WaitAsync(ct);
            return await Refresh(projectId, ct);
        }, wait: TimeSpan.FromMilliseconds(50));

        await upkeep.SearchKnowledgeAsync(Request(), CancellationToken.None);
        await upkeep.SearchKnowledgeAsync(Request(), CancellationToken.None);

        Assert.Equal(["search", "search"], _order);
        Assert.Equal(IdeIndexState.Running, upkeep.State(_projectId));
        Assert.Equal(1, started);
        Assert.Empty(_audit.Entries);

        gate.SetResult();
        await Until(() => upkeep.State(_projectId) != IdeIndexState.Running);

        Assert.Equal(IdeIndexState.Current, upkeep.State(_projectId));
        Assert.Contains("README.md", _index.Documents.Keys);
        Assert.Single(_audit.Entries);
    }

    [Fact]
    public async Task Falha_da_atualizacao_nao_derruba_a_busca_fica_na_auditoria_e_e_tentada_de_novo_depois_de_um_tempo()
    {
        var attempts = 0;
        var upkeep = Upkeep((_, _) =>
        {
            attempts++;
            throw new EngineException("AI_RUNTIME_UNAVAILABLE", "O serviço de inteligência não respondeu.");
        });

        await upkeep.SearchKnowledgeAsync(Request(), CancellationToken.None);

        Assert.Equal(["search"], _order);
        Assert.Equal(IdeIndexState.Failed, upkeep.State(_projectId));
        var (action, detail) = Assert.Single(_audit.Entries);
        Assert.Equal(AuditActions.IdeIndexRefreshed, action);
        Assert.Contains("failed", detail, StringComparison.Ordinal);
        Assert.Contains("AI_RUNTIME_UNAVAILABLE", detail, StringComparison.Ordinal);
        Assert.DoesNotContain("não respondeu", detail, StringComparison.Ordinal);

        await upkeep.SearchKnowledgeAsync(Request(), CancellationToken.None);
        Assert.Equal(1, attempts);

        _clock.UtcNow = Now + IdeIndexRefresh.DefaultRetry;
        await upkeep.SearchKnowledgeAsync(Request(), CancellationToken.None);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task Cancelar_a_busca_nao_cancela_a_atualizacao_e_o_fim_do_processo_encerra_sem_registrar()
    {
        using var lifetime = new CancellationTokenSource();
        var upkeep = Upkeep(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException();
        }, lifetime: lifetime.Token);
        using var caller = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => upkeep.SearchKnowledgeAsync(Request(), caller.Token));

        Assert.Empty(_order);
        Assert.Equal(IdeIndexState.Running, upkeep.State(_projectId));

        await lifetime.CancelAsync();
        await Until(() => upkeep.State(_projectId) != IdeIndexState.Running);

        Assert.Equal(IdeIndexState.Failed, upkeep.State(_projectId));
        Assert.Empty(_audit.Entries);
    }

    // O terceiro aceite da PB-1: sem o aplicativo, com o Python que o processo da IDE sobe.
    [Fact]
    public async Task Com_o_python_de_verdade_a_IDE_sozinha_acha_o_que_foi_escrito_com_o_aplicativo_fechado_e_o_que_mudou_na_sessao()
    {
        _project.Write("src/Frete.cs", Frete);
        var python = new LoopbackAiRuntime();
        try
        {
            var upkeep = new IdeIndexRefresh(python, (projectId, ct) => RefreshWith(python, python, projectId, ct), _clock, _audit);
            var search = new ProjectIndexSearch(new LocalProjectFilesFactory(), new FileDecisionStore(_project.DataDir), upkeep, _project.DataDir);

            var first = await search.SearchAsync(Workspace(), _projectId, "calculo de frete do carrinho", 5, [], CancellationToken.None);

            Assert.True(first.Indexed);
            var hit = Assert.Single(first.Delivered, item => item.Path == "src/Frete.cs");
            Assert.False(hit.Stale);
            Assert.Equal(IdeIndexState.Current, upkeep.State(_projectId));

            _project.Write("src/Entrega.cs", "public class Entrega\n{\n    // prazo da entrega expressa em dias uteis\n}\n");
            _clock.UtcNow = Now + IdeIndexRefresh.DefaultRecheck;
            var later = await search.SearchAsync(Workspace(), _projectId, "prazo da entrega expressa", 5, [], CancellationToken.None);

            Assert.Contains(later.Delivered, item => item.Path == "src/Entrega.cs");
            Assert.Equal(2, _audit.Entries.Count);
        }
        finally
        {
            await python.ShutdownAsync();
        }
    }

    [Fact]
    public void O_texto_da_busca_diz_quando_o_indice_ainda_esta_sendo_montado_e_quando_nao_pode_ser_conferido()
    {
        _project.Write("src/Frete.cs", Frete);
        var hit = new JsonObject
        {
            ["filePath"] = "src/Frete.cs", ["hash"] = Hashing.Sha256(Frete), ["heading"] = "Frete", ["startLine"] = 3, ["kind"] = "code", ["body"] = Frete,
            ["indexedAt"] = "2026-12-03T09:00:00+00:00"
        };
        var gate = new TaskCompletionSource<KnowledgeRefresh>();
        var building = Upkeep((_, _) => gate.Task, wait: TimeSpan.FromMilliseconds(50), inner: new FakeSearch(Mark) { Indexed = false });
        var failing = Upkeep((_, _) => throw new EngineException("KNOWLEDGE_UNAVAILABLE", "x"), inner: new FakeSearch(Mark, hit));

        var missing = Search(building);
        var stale = Search(failing);
        var plain = Search(Upkeep(inner: new FakeSearch(Mark, hit)));

        Assert.Contains("está sendo montado agora", missing, StringComparison.Ordinal);
        Assert.DoesNotContain("quando o projeto é aberto no aplicativo", missing, StringComparison.Ordinal);
        Assert.Contains("## src/Frete.cs:3 · Frete", stale, StringComparison.Ordinal);
        Assert.Contains("O índice não pôde ser conferido agora", stale, StringComparison.Ordinal);
        Assert.Contains("## src/Frete.cs:3 · Frete", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("conferido agora", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("ainda não terminou", plain, StringComparison.Ordinal);
    }

    [Fact]
    public void A_trilha_do_projeto_descreve_a_conferencia_pelo_resultado()
    {
        static AuditEntry Describe(JsonObject detail)
        {
            detail["projectId"] = "p-1";
            return Assert.Single(ProjectAuditService.Describe(new AuditRecord(1, Now, AuditActions.IdeIndexRefreshed, detail), [], []));
        }

        var updated = Describe(new JsonObject { ["outcome"] = "updated", ["documents"] = 12, ["updated"] = 2, ["removed"] = 1, ["pending"] = 0 });
        var same = Describe(new JsonObject { ["outcome"] = "upToDate", ["documents"] = 12, ["updated"] = 0, ["removed"] = 0, ["pending"] = 0 });
        var partial = Describe(new JsonObject { ["outcome"] = "partial", ["documents"] = 12, ["updated"] = 5, ["removed"] = 0, ["pending"] = 3 });
        var failed = Describe(new JsonObject { ["outcome"] = "failed", ["errorCode"] = "AI_RUNTIME_UNAVAILABLE" });

        Assert.Equal(AuditCategories.Context, updated.Category);
        Assert.Equal("Índice de busca conferido antes de uma busca da IDE", updated.Title);
        Assert.Equal("2 fontes regravadas e 1 retirada: 12 documentos no índice.", updated.Detail);
        Assert.Equal("Nada mudou desde a última conferência: 12 documentos no índice.", same.Detail);
        Assert.Equal("Atualizado em parte: 3 fontes ficaram por indexar; 12 documentos no índice.", partial.Detail);
        Assert.Equal("A atualização falhou (AI_RUNTIME_UNAVAILABLE): a busca respondeu com o índice que já existia.", failed.Detail);
    }

    private string Search(IdeIndexRefresh upkeep)
    {
        var server = new McpServer("1.2.3", new ProjectContextTools(
            Workspace, new LocalProjectFilesFactory(), _clock, new FileTechnologyProfileStore(_project.DataDir), new FileDecisionStore(_project.DataDir),
            _project.Root, McpScope.For(_project.Root), upkeep, _project.DataDir, _audit, upkeep: upkeep).Tools());
        var result = McpWire.Exchange(server, McpWire.Initialize(), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = "search_project", ["arguments"] = new JsonObject { ["query"] = "frete" } }))[^1]["result"]!;
        Assert.False(result["isError"]!.GetValue<bool>());
        return result["content"]![0]!["text"]!.GetValue<string>();
    }

    private sealed class FakeSearch(Action<string> mark, params JsonObject[] hits) : IKnowledgeSearchRuntime
    {
        public bool Indexed { get; init; } = true;

        public Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct)
        {
            mark("search");
            return Task.FromResult(new JsonObject
            {
                ["schema"] = "ai.knowledge.search.ack.v1", ["indexed"] = Indexed, ["hits"] = new JsonArray(hits.Select(hit => (JsonNode)hit.DeepClone()).ToArray())
            });
        }
    }
}
