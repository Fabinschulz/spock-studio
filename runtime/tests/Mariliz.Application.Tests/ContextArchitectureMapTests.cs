using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using static Mariliz.Application.Tests.Support.BoundarySamples;

namespace Mariliz.Application.Tests;

// 6.5: a intenção architecture traz o mapa do índice (módulos, fronteiras com a classe de confiança, ciclos e o que o mapa não vê). O motor do índice é
// falso aqui: o que se confere é o que o pacote faz com a resposta, no orçamento, sem índice e com o mapa fora do ar.
public sealed class ContextArchitectureMapTests : IDisposable
{
    private readonly IntegrationHarness _h = new();

    public void Dispose() => _h.Dispose();

    private sealed class IndexState(KnowledgeRefresh? last) : IKnowledgeRefreshStore
    {
        public KnowledgeRefreshState? Read(string projectId) => last is null ? null : new KnowledgeRefreshState("resumo", last);
        public void Write(string projectId, KnowledgeRefreshState state) => throw new NotSupportedException();
    }

    private KnowledgeRefresh Refreshed(double hoursAgo = 1, int pending = 0) =>
        new(_h.ProjectId, pending > 0 ? "partial" : "upToDate", _h.Clock.UtcNow.AddHours(-hoursAgo), 12, 0, 0, pending, 12 - pending, 40, 0, true);

    private ContextEngine Engine(IKnowledgeSearchRuntime? map, IKnowledgeRefreshStore? index = null, ContextPackageCache? cache = null, TimeSpan? timeout = null, bool withFiles = false) =>
        new(_h.Workspace, new HarnessStatusService(_h.Workspace, new TestFilesFactory(), _h.Clock), new FileTechnologyProfileStore(_h.DataDir),
            new TiktokenTokenizers(), _h.Clock, sources: map is null ? null : new ContextSources(Map: new ProjectStructureMap(map, _h.DataDir), Files: withFiles ? new TestFilesFactory() : null), index: index, cache: cache)
        { MapTimeout = timeout ?? TimeSpan.FromSeconds(20) };

    private Task<ContextPackage> Compose(ContextEngine engine, int? budget = null) =>
        engine.ComposeAsync(_h.ProjectId, ContextIntents.Architecture, budget, null);

    private static FakeBoundariesEngine Loja() => new()
    {
        Modules = Graph("modules",
            Items(Unit("src/Loja", "src/Loja/Loja.csproj", 120), Unit("src/Dados", "src/Dados/Dados.csproj", 40), Unit("src/Web", "src/Web/Web.csproj", 30)),
            Items(
                Link("src/Loja", "src/Dados", 1, Edge("src/Loja/Pedido.cs", "src/Dados/Repo.cs", MapConfidence.Extracted, 12), Edge("src/Loja/Cliente.cs", "src/Dados/Repo.cs", MapConfidence.Inferred, 4)),
                Link("src/Dados", "src/Loja", 0, Edge("src/Dados/Repo.cs", "src/Loja/Pedido.cs", MapConfidence.Extracted, 7)),
                Link("src/Web", "src/Loja", 0, Edge("src/Web/Tela.cs", "src/Loja/Pedido.cs", MapConfidence.Ambiguous, null, "uses", "src/Loja/Pedido.cs", "src/Dados/Pedido.cs"))),
            Items(Cycle("src/Dados", "src/Loja")))
    };

    [Fact]
    public async Task Com_o_mapa_o_pacote_traz_resumo_pontos_cegos_ciclos_modulos_e_fronteiras_com_a_classe_de_confianca()
    {
        var package = await Compose(Engine(Loja()));

        Assert.Equal(ContextIntents.DefaultBudget(ContextIntents.Architecture), package.BudgetTokens);
        var sections = package.Items.Select(item => item.Section).Distinct().ToList();
        Assert.Contains("map", sections);
        Assert.Contains("blindspots", sections);
        Assert.Contains("cycles", sections);
        Assert.Contains("modules", sections);
        Assert.Contains("boundaries", sections);
        Assert.Contains("revisão 7: 3 módulos e 3 ligações", package.Items.Single(item => item.Section == "map").Text);

        var cycle = package.Items.Single(item => item.Section == "cycles");
        Assert.Contains("Ciclo 1 de 1: 2 módulos", cycle.Text);
        Assert.Contains("src/Dados, src/Loja", cycle.Text);

        var link = package.Items.Single(item => item.Ref == "src/Loja>src/Dados");
        Assert.Contains("src/Loja usa src/Dados: 3 relações (extracted 1, inferred 1)", link.Text);
        Assert.Contains("Exemplo: src/Loja/Pedido.cs:12 usa src/Dados/Repo.cs [imports, extracted]", link.Text);
        var ambiguous = package.Items.Single(item => item.Ref == "src/Web>src/Loja");
        Assert.Contains("ambiguous 1", ambiguous.Text);
        Assert.Contains("Chave ambígua, pode ser: src/Loja/Pedido.cs, src/Dados/Pedido.cs", ambiguous.Text);

        Assert.Contains("As relações entre arquivos são lidas do texto, sem o compilador.", package.Items.Single(item => item.Section == "blindspots").Text);
        Assert.Contains("src/Loja (120 arquivos)", package.Items.Single(item => item.Section == "modules").Text);
        Assert.Empty(package.Omitted);
        Assert.All(package.Items.Where(item => item.Section is "map" or "blindspots" or "cycles" or "modules" or "boundaries"),
            item => Assert.Equal(ContextClassifications.Calculated, item.Classification));
    }

    [Fact]
    public async Task O_pacote_nao_tem_numero_que_pareca_probabilidade()
    {
        var package = await Compose(Engine(Loja()));

        foreach (var item in package.Items.Where(item => item.Section is "map" or "blindspots" or "cycles" or "modules" or "boundaries"))
        {
            Assert.DoesNotMatch(@"\d+[.,]\d+", item.Text);
            Assert.DoesNotMatch(@"%", item.Text);
            Assert.DoesNotMatch(@"(?i)probabilidade|chance|confian[çc]a de \d|score|nota ", item.Text);
        }
    }

    [Fact]
    public async Task Sem_ciclo_o_pacote_diz_que_o_mapa_nao_achou_e_que_ligacao_ambiguous_fica_fora_do_calculo()
    {
        var engine = Loja();
        engine.Modules = Graph("modules", Items(Unit("src/Web"), Unit("src/Loja")),
            Items(Link("src/Web", "src/Loja", 0, Edge("src/Web/Tela.cs", "src/Loja/Pedido.cs", MapConfidence.Ambiguous, null, "uses", "src/Loja/Pedido.cs", "src/Loja/Outro.cs"))));

        var package = await Compose(Engine(engine));

        var cycles = package.Items.Single(item => item.Section == "cycles");
        Assert.Contains("o mapa não achou nenhum entre as ligações afirmadas; as ambiguous e broken ficam fora do cálculo", cycles.Text);
        Assert.Contains("Pode haver ciclo que o mapa não vê", cycles.Text);
    }

    [Fact]
    public async Task Os_pontos_cegos_do_motor_chegam_ao_pacote_por_tipo_e_arquivo()
    {
        var engine = Loja();
        engine.Modules["blindSpots"] = new JsonArray(
            new JsonObject { ["kind"] = "approximation", ["detail"] = "Lido do texto, sem o compilador.", ["where"] = null },
            new JsonObject { ["kind"] = "unmapped_languages", ["detail"] = "Sem extrator para a linguagem.", ["where"] = "dart" },
            new JsonObject { ["kind"] = "edges_cut", ["detail"] = "O extrator cortou as arestas.", ["where"] = "src/Loja/Fabrica.cs" },
            new JsonObject { ["kind"] = "edges_cut", ["detail"] = "O extrator cortou as arestas.", ["where"] = "src/Loja/Outra.cs" });

        var package = await Compose(Engine(engine));

        var texts = package.Items.Where(item => item.Section == "blindspots").Select(item => item.Text).ToList();
        Assert.Contains("Ponto cego: Lido do texto, sem o compilador.", texts);
        Assert.Contains("Ponto cego: [dart] Sem extrator para a linguagem.", texts);
        Assert.Contains("Ponto cego: O extrator cortou as arestas. Arquivos: src/Loja/Fabrica.cs, src/Loja/Outra.cs.", texts);
    }

    [Fact]
    public async Task O_corte_do_motor_e_dito_no_resumo()
    {
        var engine = Loja();
        engine.Modules["cut"] = new JsonObject { ["units"] = 4, ["links"] = 9, ["filesNotLoaded"] = 2 };

        var package = await Compose(Engine(engine));

        var summary = package.Items.Single(item => item.Section == "map").Text;
        Assert.Contains("4 módulos fora da lista pelo teto do índice", summary);
        Assert.Contains("9 ligações fora da resposta do motor", summary);
        Assert.Contains("2 arquivos do índice fora da análise", summary);
    }

    [Fact]
    public async Task Os_tetos_do_texto_dizem_o_que_ficou_de_fora_em_limitacao_e_em_omissao()
    {
        var engine = new FakeBoundariesEngine
        {
            Modules = Graph("modules",
                Items([.. Enumerable.Range(0, 30).Select(i => Unit($"src/M{i:00}", null, 100 - i))]),
                Items([.. Enumerable.Range(0, 30).Select(i => Link($"src/M{i:00}", $"src/M{(i + 1) % 30:00}", 0, Edge($"src/M{i:00}/A.cs", $"src/M{(i + 1) % 30:00}/B.cs", MapConfidence.Extracted, 1)))]),
                Items([.. Enumerable.Range(0, 7).Select(i => Cycle($"src/M{i:00}", $"src/M{i + 10:00}"))]))
        };

        var package = await Compose(Engine(engine), ContextEngine.MaxBudget);

        Assert.Equal(ContextEngine.ArchitectureLinks, package.Items.Count(item => item.Section == "boundaries"));
        Assert.Equal(ContextEngine.ArchitectureCycles, package.Items.Count(item => item.Section == "cycles"));
        Assert.Contains("e mais 5", package.Items.Single(item => item.Section == "modules").Text);
        Assert.Contains(package.Limitations, text => text.Contains("5 módulos, 10 ligações, 2 ciclos", StringComparison.Ordinal));
        Assert.Contains(package.Skipped!, omission => omission is { Section: "boundaries", Code: OmissionCodes.Limit });
        Assert.Contains(package.Skipped!, omission => omission is { Section: "cycles", Code: OmissionCodes.Limit });
        Assert.Contains(package.Skipped!, omission => omission is { Section: "modules", Code: OmissionCodes.Limit });
    }

    [Fact]
    public async Task Orcamento_apertado_corta_as_ligacoes_antes_dos_pontos_cegos_e_dos_ciclos_e_conta_o_que_saiu()
    {
        var engine = new FakeBoundariesEngine
        {
            Modules = Graph("modules",
                Items([.. Enumerable.Range(0, 20).Select(i => Unit($"src/M{i:00}", null, 10))]),
                Items([.. Enumerable.Range(0, 20).Select(i => Link($"src/M{i:00}", $"src/M{(i + 1) % 20:00}", 0, Edge($"src/M{i:00}/A.cs", $"src/M{(i + 1) % 20:00}/B.cs", MapConfidence.Extracted, 1)))]),
                Items(Cycle("src/M00", "src/M01")))
        };

        var package = await Compose(Engine(engine), 600);

        Assert.InRange(package.UsedTokens, 1, 600);
        Assert.NotEmpty(package.Omitted);
        Assert.Contains("ficaram de fora pelo orçamento de tokens", package.Text);
        Assert.DoesNotContain(package.Omitted, omission => omission.Section is "map" or "blindspots" or "cycles");
        Assert.Contains(package.Omitted, omission => omission.Section == "boundaries");
        Assert.Contains(package.Items, item => item.Section == "cycles");
    }

    [Fact]
    public async Task Sem_indice_montado_o_pacote_diz_o_estado_e_nem_pergunta_ao_motor()
    {
        var engine = Loja();

        var package = await Compose(Engine(engine, new IndexState(null)));

        Assert.Empty(engine.Requests);
        Assert.Contains(package.Limitations, text => text.Contains("índice do projeto ainda não foi montado", StringComparison.Ordinal));
        Assert.DoesNotContain(package.Items, item => item.Section is "map" or "boundaries" or "cycles");
        Assert.Contains(package.Items, item => item.Section == "identity");
    }

    [Fact]
    public async Task Indice_sem_o_grafo_diz_o_estado_e_pode_ser_reaproveitado()
    {
        var engine = Loja();
        engine.Revision = null;
        var cache = new ContextPackageCache();
        var built = Engine(engine, new IndexState(Refreshed()), cache);

        var first = await Compose(built);
        var second = await Compose(built);

        Assert.Contains(first.Limitations, text => text.Contains("ainda não tem o grafo de módulos", StringComparison.Ordinal));
        Assert.Same(first, second);
        Assert.Single(engine.Requests);
    }

    [Fact]
    public async Task Mapa_fora_do_ar_vira_aviso_visivel_e_o_pacote_nao_e_guardado()
    {
        var engine = Loja();
        engine.Fails = new EngineException("AI_RUNTIME_DOWN", "fora do ar");
        var cache = new ContextPackageCache();
        var built = Engine(engine, new IndexState(Refreshed()), cache);

        var down = await Compose(built);
        engine.Fails = null;
        var back = await Compose(built);

        Assert.Contains(down.Limitations, text => text.Contains("O mapa do projeto não respondeu agora", StringComparison.Ordinal) && text.Contains("não deve ser lido como ausência", StringComparison.Ordinal));
        Assert.Contains("O mapa do projeto não respondeu agora", down.Text);
        Assert.DoesNotContain(down.Items, item => item.Section is "map" or "boundaries" or "cycles");
        Assert.Contains(back.Items, item => item.Section == "boundaries");
        Assert.DoesNotContain(back.Limitations, text => text.Contains("não respondeu", StringComparison.Ordinal));
        Assert.NotSame(down, back);
    }

    [Fact]
    public async Task Resposta_fora_do_contrato_tambem_e_aviso_e_nao_mapa_vazio()
    {
        var engine = Loja();
        engine.Modules["blindSpots"] = new JsonArray();

        var package = await Compose(Engine(engine, new IndexState(Refreshed())));

        Assert.Contains(package.Limitations, text => text.Contains("resposta não é a do contrato", StringComparison.Ordinal));
        Assert.DoesNotContain(package.Items, item => item.Section == "cycles");
    }

    [Fact]
    public async Task Motor_que_nao_responde_no_prazo_vira_aviso_com_o_prazo()
    {
        var package = await Compose(Engine(new HangingEngine(), new IndexState(Refreshed()), timeout: TimeSpan.FromMilliseconds(150)));

        Assert.Contains(package.Limitations, text => text.Contains("não respondeu em 0.2 s", StringComparison.Ordinal) || text.Contains("não respondeu em 0.1 s", StringComparison.Ordinal));
        Assert.DoesNotContain(package.Items, item => item.Section == "map");
    }

    [Fact]
    public async Task O_cancelamento_de_quem_pediu_nao_vira_aviso()
    {
        using var cancel = new CancellationTokenSource();
        var pending = Engine(new HangingEngine(), new IndexState(Refreshed())).ComposeAsync(_h.ProjectId, ContextIntents.Architecture, null, null, cancel.Token);
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }

    [Fact]
    public async Task Sem_a_fonte_do_mapa_o_pacote_diz_que_nao_ha_mapa()
    {
        var package = await Compose(Engine(null));

        Assert.Contains(package.Limitations, text => text.Contains("não está disponível nesta montagem do motor", StringComparison.Ordinal));
        Assert.Contains(package.Items, item => item.Section == "identity");
    }

    [Fact]
    public void A_composicao_sincrona_nao_consulta_o_mapa_e_diz_isso()
    {
        var engine = Loja();

        var package = Engine(engine).Compose(_h.ProjectId, ContextIntents.Architecture);

        Assert.Empty(engine.Requests);
        Assert.Contains(package.Limitations, text => text.Contains("não consulta o mapa do projeto", StringComparison.Ordinal));
    }

    [Fact]
    public async Task O_mesmo_pedido_com_o_indice_como_estava_reaproveita_o_pacote_sem_perguntar_de_novo()
    {
        var engine = Loja();
        var cache = new ContextPackageCache();
        var built = Engine(engine, new IndexState(Refreshed()), cache);

        var first = await Compose(built);
        var second = await Compose(built);

        Assert.Same(first, second);
        Assert.Single(engine.Requests);
        Assert.Contains(first.Items, item => item.Section == "boundaries");
    }

    [Fact]
    public async Task Indice_atrasado_ou_incompleto_deixa_o_mapa_com_frescor_stale()
    {
        var old = await Compose(Engine(Loja(), new IndexState(Refreshed(hoursAgo: 30))));
        var partial = await Compose(Engine(Loja(), new IndexState(Refreshed(hoursAgo: 1, pending: 3))));
        var fresh = await Compose(Engine(Loja(), new IndexState(Refreshed(hoursAgo: 1))));

        Assert.All(old.Items.Where(item => item.Section == "map"), item => Assert.Equal(ContextFreshness.Stale, item.Freshness));
        Assert.All(partial.Items.Where(item => item.Section == "map"), item => Assert.Equal(ContextFreshness.Stale, item.Freshness));
        Assert.All(fresh.Items.Where(item => item.Section is "map" or "boundaries"), item => Assert.Equal(ContextFreshness.Fresh, item.Freshness));
        Assert.Equal(_h.Clock.UtcNow.AddHours(-1), fresh.Items.First(item => item.Section == "map").ObservedAt);
    }

    [Fact]
    public async Task Texto_de_fora_do_pacote_sai_limpo_e_sem_segredo()
    {
        var engine = Loja();
        engine.Modules = Graph("modules", Items(Unit("src/`Loja\"", null, 5)),
            Items(Link("src/`Loja\"", "src/Dados", 0, Edge("src/`Loja\"/A.cs", "src/Dados/B.cs", MapConfidence.Extracted, 3))));

        var package = await Compose(Engine(engine));

        Assert.DoesNotContain(package.Items.Where(item => item.Section is "boundaries" or "modules"), item => item.Text.Contains('`') || item.Text.Contains('"'));
    }

    [Fact]
    public async Task O_que_ja_existia_na_arquitetura_continua_no_pacote_com_o_mapa()
    {
        new FileTechnologyProfileStore(_h.DataDir).Write(new TechnologyProfile(_h.ProjectId, _h.Clock.UtcNow,
            [new ProfileTechnology("react", "react", "Framework web", ["1.0"], [""], Mariliz.Core.Discovery.Confidence.High, [])], [], [], [], [], []));

        var package = await Compose(Engine(Loja()), ContextEngine.MaxBudget);

        Assert.Contains(package.Items, item => item.Section == "stacks" && item.Ref == "react");
        Assert.Contains(package.Items, item => item.Section == "references" && item.Ref == "REF-R3");
        Assert.Contains(package.Items, item => item.Section == "boundaries");
        Assert.True(package.Text.IndexOf("## Mapa do projeto", StringComparison.Ordinal) < package.Text.IndexOf("## Referências da Organização", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Arquivo_que_as_regras_de_conhecimento_nao_deixam_citar_sai_do_exemplo_e_do_ponto_cego_com_o_aviso()
    {
        _h.Project.Write("src/Loja/Pedido.cs", "class Pedido {}\n");
        _h.Project.Write("src/Dados/Repo.cs", "class Repo {}\n");
        _h.Project.Write("src/Loja/Fabrica.cs", "class Fabrica {}\n");
        var engine = Loja();
        engine.Modules["blindSpots"] = new JsonArray(
            new JsonObject { ["kind"] = "approximation", ["detail"] = "Lido do texto.", ["where"] = null },
            new JsonObject { ["kind"] = "edges_cut", ["detail"] = "O extrator cortou as arestas.", ["where"] = "src/Loja/Fabrica.cs" },
            new JsonObject { ["kind"] = "edges_cut", ["detail"] = "O extrator cortou as arestas.", ["where"] = "src/Loja/Apagado.cs" });

        var package = await Compose(Engine(engine, withFiles: true));

        // Tela.cs não existe no disco: o exemplo da ligação que parte dele não é citado, o resto sim.
        Assert.Contains("Exemplo: src/Loja/Pedido.cs:12 usa src/Dados/Repo.cs", package.Items.Single(item => item.Ref == "src/Loja>src/Dados").Text);
        Assert.Contains("Exemplo fora das regras de conhecimento: não citado.", package.Items.Single(item => item.Ref == "src/Web>src/Loja").Text);
        var spot = package.Items.Single(item => item.Ref.StartsWith("edges_cut", StringComparison.Ordinal)).Text;
        Assert.Contains("Arquivos: src/Loja/Fabrica.cs (1 fora das regras de conhecimento, não citados).", spot);
        Assert.DoesNotContain("Apagado", package.Text);
        Assert.DoesNotContain("Tela.cs", package.Text);
    }

    [Fact]
    public async Task Foco_continua_recusado_na_arquitetura()
    {
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            Engine(Loja()).ComposeAsync(_h.ProjectId, ContextIntents.Architecture, null, "src/Loja"));

        Assert.Equal("INVALID_ARGUMENT", failure.Code);
    }

    private sealed class HangingEngine : IKnowledgeSearchRuntime
    {
        public async Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct)
        {
            await Task.Delay(Timeout.Infinite, ct);
            return [];
        }
    }
}
