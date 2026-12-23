using System.Text.RegularExpressions;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Mcp;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// 6.6: a seção relations do foco, com o mapa trocado por respostas prontas. O que importa aqui é o que o engine faz com o resumo de impacto; a travessia é do motor.
public sealed class ContextRelationsImpactTests : IDisposable
{
    private const string Focus = "src/Orders/OrderService.cs";

    private readonly OAuthHubHarness _h = new();
    private readonly WorkspaceAuthorizer _workspace = new(new LocalWorkspaceFileSystem());

    public ContextRelationsImpactTests()
    {
        _workspace.Authorize(_h.Project.Root);
        _h.Project.Write(Focus, "public class OrderService { }\n");
        _h.Project.Write("src/Orders/OrderRepo.cs", "public class OrderRepo { OrderService s; }\n");
        _h.Project.Write("src/Api/OrdersController.cs", "public class OrdersController { OrderService s; }\n");
        _h.Project.Write("src/Web/Routes.cs", "public class Routes { OrdersController c; }\n");
        _h.Project.Write("tests/OrderServiceTests.cs", "public class OrderServiceTests { OrderService s; }\n");
        _h.Project.Write("src/Shared/Money.cs", "public class Money { }\n");
    }

    public void Dispose() => _h.Dispose();

    private static FakeMap Map(bool reachMissing = false, int members = 1)
    {
        var map = new FakeMap { ReachMissing = reachMissing, Members = members };
        map.Dependents[Focus] = ([("src/Api/OrdersController.cs", "uses"), ("tests/OrderServiceTests.cs", "tests")], false);
        map.Dependents["src/Api/OrdersController.cs"] = ([("src/Web/Routes.cs", "uses")], false);
        map.Neighbors.Add(("src/Shared/Money.cs", "uses", "out"));
        map.Neighbors.Add(("src/Api/OrdersController.cs", "uses", "in"));
        return map;
    }

    private ContextEngine Engine(FakeMap map, bool structure = true, TimeSpan? mapTimeout = null, ContextPackageCache? cache = null) => new(_workspace,
        new HarnessStatusService(_workspace, new TestFilesFactory(), _h.Clock), new FileTechnologyProfileStore(_h.DataDir), new TiktokenTokenizers(), _h.Clock,
        sources: new ContextSources(
            Search: new ProjectIndexSearch(new TestFilesFactory(), new FileDecisionStore(_h.DataDir), map, _h.DataDir),
            Files: new TestFilesFactory(), Map: structure ? new ProjectStructureMap(map, _h.DataDir) : null), cache: cache)
    {
        MapTimeout = mapTimeout ?? TimeSpan.FromSeconds(20)
    };

    private Task<ContextPackage> Compose(FakeMap map, string focus = Focus, int? budget = null, bool structure = true, string intent = ContextIntents.Development) =>
        Engine(map, structure).ComposeAsync(_h.ProjectId, intent, budget, focus);

    private static List<ContextItem> Relations(ContextPackage package) => [.. package.Items.Where(item => item.Section == "relations")];

    [Theory]
    [InlineData(ContextIntents.Development)]
    [InlineData(ContextIntents.Investigation)]
    public async Task Relacoes_trazem_o_resumo_de_impacto_com_forca_testes_pontos_cegos_e_o_que_o_foco_usa(string intent)
    {
        var map = Map();

        var package = await Compose(map, intent: intent);

        var relations = Relations(package);
        Assert.StartsWith("Impacto do foco (até 2 saltos): 2 arquivos dependem dele e 1 teste a rodar; aqui: 2 e 1.", relations[0].Text);
        Assert.Contains(relations, item => item.Text.StartsWith("Ponto cego: ", StringComparison.Ordinal));
        Assert.Contains(relations, item => item.Text == "src/Api/OrdersController.cs [uses] (strong)");
        Assert.Contains(relations, item => item.Text == "src/Web/Routes.cs [uses] (strong, 2 saltos) via src/Api/OrdersController.cs");
        Assert.Contains(relations, item => item.Text == "tests/OrderServiceTests.cs [tests] (strong)");
        Assert.Contains(relations, item => item.Text == "O que o foco usa (1): src/Shared/Money.cs (uses).");
        // O mesmo texto de spock_impact: o bloco por arquivo, sem as linhas de código, que aqui iriam sem aspas.
        Assert.DoesNotContain(relations, item => Regex.IsMatch(item.Text, @"\n\s+L\d+:"));
        // Uma travessia só, a mesma de spock_impact, com testes e dois saltos; nada é chamado de probabilidade numérica.
        var asked = Assert.Single(map.Reaches);
        Assert.Equal(2, asked["depth"]!.GetValue<int>());
        Assert.DoesNotContain(relations, item => Regex.IsMatch(item.Text, @"\d+\s?%|probabilidade \d"));
        Assert.Contains(package.Limitations, text => text.Contains("é uma aproximação") && text.Contains("spock_impact"));
        Assert.Equal([$"{Focus}#impact"], relations.Where(item => item.Ref.EndsWith("#impact", StringComparison.Ordinal)).Select(item => item.Ref));
        var structured = ContextBootstrapTool.Structured(package);
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("mcp", "spock_context_bootstrap.output.schema.json"), structured), structured.ToJsonString());
    }

    [Fact]
    public async Task Com_a_fatia_curta_os_testes_entram_junto_com_os_dependentes_diretos()
    {
        var map = Map();
        var many = Enumerable.Range(1, 30).Select(number => $"src/{new string('a', 90)}/Consumidor{number:00}.cs").ToList();
        foreach (var path in many) _h.Project.Write(path, "class Usa {}\n");
        map.Dependents[Focus] = ([.. many.Select(path => (path, "uses")), ("tests/OrderServiceTests.cs", "tests")], false);

        var package = await Compose(map, budget: 1_500);

        var relations = Relations(package);
        Assert.Contains(relations, item => item.Text == "tests/OrderServiceTests.cs [tests] (strong)");
        Assert.Contains(relations, item => item.Ref.Contains("#dependent:", StringComparison.Ordinal));
        // A fatia era mesmo curta: nem todos os dependentes couberam.
        Assert.InRange(relations.Count(item => item.Ref.Contains("#dependent:", StringComparison.Ordinal)), 1, 14);
    }

    [Fact]
    public async Task Os_pontos_cegos_saem_antes_dos_dependentes_para_o_corte_nao_os_calar()
    {
        var refs = Relations(await Compose(Map())).Select(item => item.Ref.Split('#')[1].Split(':')[0]).ToList();

        Assert.Equal("impact", refs[0]);
        Assert.True(refs.LastIndexOf("blindspot") < refs.IndexOf("dependent"), string.Join(",", refs));
    }

    [Fact]
    public async Task Foco_sem_dependentes_diz_que_isso_nao_prova_que_ninguem_usa()
    {
        var map = Map();
        map.Dependents.Clear();

        var package = await Compose(map);

        Assert.Contains("nenhum arquivo do mapa depende dele, o que não prova que ninguém usa", Relations(package)[0].Text);
        Assert.Contains(Relations(package), item => item.Text.StartsWith("Ponto cego: ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Arquivo_que_mudou_depois_da_indexacao_sai_marcado()
    {
        var map = Map();
        map.StaleFiles.Add("src/Api/OrdersController.cs");

        var relations = Relations(await Compose(map));

        Assert.Contains("Mudaram depois da indexação: src/Api/OrdersController.cs.", relations[0].Text);
        Assert.Equal(ContextFreshness.Stale, relations.Single(item => item.Ref.EndsWith(":src/Api/OrdersController.cs", StringComparison.Ordinal)).Freshness);
    }

    [Fact]
    public async Task Sem_resposta_do_mapa_ficam_as_relacoes_diretas_com_aviso_e_o_pacote_nao_e_guardado()
    {
        var cache = new ContextPackageCache();
        var map = Map(reachMissing: true);
        var engine = Engine(map, cache: cache);

        var first = await engine.ComposeAsync(_h.ProjectId, ContextIntents.Development, null, Focus);
        var second = await engine.ComposeAsync(_h.ProjectId, ContextIntents.Development, null, Focus);

        Assert.Contains(Relations(first), item => item.Text == "Quem usa o foco (1): src/Api/OrdersController.cs (uses).");
        Assert.Contains(first.Limitations, text => text.Contains("resumo de impacto") && text.Contains("não respondeu agora") && text.Contains("não conclua que ninguém mais usa"));
        Assert.NotSame(first, second);
    }

    [Fact]
    public async Task Sem_o_mapa_na_montagem_ficam_as_relacoes_diretas_com_o_motivo()
    {
        var package = await Compose(Map(), structure: false);

        Assert.Contains(Relations(package), item => item.Text.StartsWith("Quem usa o foco", StringComparison.Ordinal));
        Assert.Contains(package.Limitations, text => text.Contains("não está disponível nesta montagem do motor"));
    }

    [Fact]
    public async Task Mapa_que_passa_do_prazo_vira_aviso()
    {
        var map = new SlowReach(Map());

        var package = await new ContextEngine(_workspace, new HarnessStatusService(_workspace, new TestFilesFactory(), _h.Clock),
            new FileTechnologyProfileStore(_h.DataDir), new TiktokenTokenizers(), _h.Clock,
            sources: new ContextSources(Search: new ProjectIndexSearch(new TestFilesFactory(), new FileDecisionStore(_h.DataDir), map, _h.DataDir),
                Files: new TestFilesFactory(), Map: new ProjectStructureMap(map, _h.DataDir))) { MapTimeout = TimeSpan.FromMilliseconds(50) }
            .ComposeAsync(_h.ProjectId, ContextIntents.Development, null, Focus);

        Assert.Contains(package.Limitations, text => text.Contains("não respondeu em 0.1 s") || text.Contains("não respondeu em 0 s"));
        Assert.Contains(Relations(package), item => item.Text.StartsWith("Quem usa o foco", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Sem_indice_o_foco_diz_o_estado_e_nao_pergunta_o_impacto()
    {
        var map = Map(members: 0);

        var package = await Compose(map);

        Assert.Empty(Relations(package));
        Assert.Empty(map.Reaches);
        Assert.Contains(package.Limitations, text => text.Contains("O mapa do índice não tem"));
    }

    [Fact]
    public async Task Foco_em_pasta_leva_os_arquivos_de_codigo_dela_como_sementes_e_so_conta_quem_e_de_fora()
    {
        _h.Project.Write("src/Orders/notas.md", "# nada de código\n");
        var map = Map(members: 2);
        map.Dependents["src/Orders/OrderRepo.cs"] = ([("src/Web/Routes.cs", "uses")], false);

        var package = await Compose(map, "src/Orders");

        Assert.Equal(["src/Orders/OrderRepo.cs", Focus], Assert.Single(map.Seeds));
        Assert.StartsWith("Impacto do foco (até 2 saltos): 2 arquivos dependem dele e 1 teste a rodar", Relations(package)[0].Text);
        Assert.DoesNotContain(Relations(package), item => item.Ref.Contains(":src/Orders/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pasta_maior_que_o_teto_de_sementes_nao_diz_que_ninguem_depende_dela()
    {
        foreach (var number in Enumerable.Range(1, ProjectStructureMap.MaxPaths + 5)) _h.Project.Write($"src/Grande/Tipo{number:000}.cs", "class Tipo {}\n");
        var map = Map(members: 105);
        map.Dependents.Clear();

        var summary = Relations(await Compose(map, "src/Grande"))[0].Text;

        Assert.Equal(ProjectStructureMap.MaxPaths, Assert.Single(map.Seeds).Count);
        Assert.Contains("nenhum dependente de fora nos arquivos lidos da pasta", summary);
        Assert.Contains("5 ficaram fora da travessia", summary);
        Assert.DoesNotContain("nenhum arquivo do mapa depende dele", summary);
    }

    [Fact]
    public async Task Pasta_sem_arquivo_de_codigo_fica_com_as_relacoes_diretas_e_diz_por_que()
    {
        _h.Project.Write("docs/guia.md", "# guia\n");
        var map = Map();

        var package = await Compose(map, "docs");

        Assert.Empty(map.Reaches);
        Assert.Contains(package.Limitations, text => text.Contains("a pasta não tem arquivo de código"));
    }

    [Fact]
    public async Task A_secao_leva_no_maximo_a_fatia_do_orcamento_corta_primeiro_o_mais_distante_e_diz_o_que_saiu()
    {
        var map = Map();
        var many = Enumerable.Range(1, 15).Select(number => $"src/Usos/Consumidor{number:00}.cs").ToList();
        foreach (var path in many) _h.Project.Write(path, "class Usa {}\n");
        map.Dependents[Focus] = ([.. many.Select(path => (path, "uses"))], false);

        var wide = await Compose(map);
        var tight = await Compose(map, budget: 1200);

        var counter = new TiktokenTokenizers().For(null, null);
        Assert.True(Relations(tight).Sum(item => counter.Count("- " + item.Text + "\n")) <= 1200 * ContextEngine.RelationsShare);
        Assert.True(Relations(tight).Count < Relations(wide).Count);
        Assert.StartsWith("Impacto do foco", Relations(tight)[0].Text);
        Assert.Contains(Relations(tight), item => item.Text.StartsWith("Ponto cego", StringComparison.Ordinal));
        var cut = Assert.IsAssignableFrom<IReadOnlyList<ContextOmission>>(tight.Skipped).Where(item => item.Section == "relations").ToList();
        Assert.NotEmpty(cut);
        Assert.All(cut, item => Assert.Equal(OmissionCodes.Limit, item.Code));
        Assert.Contains("aqui: ", Relations(tight)[0].Text);
        Assert.InRange(tight.UsedTokens, 1, 1200);
        var structured = ContextBootstrapTool.Structured(tight);
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("mcp", "spock_context_bootstrap.output.schema.json"), structured), structured.ToJsonString());
    }

    [Fact]
    public async Task O_hook_tem_um_teto_menor_e_a_secao_segue_o_orcamento_do_canal()
    {
        var map = Map();
        var package = await Engine(map).ComposeAsync(_h.ProjectId, ContextIntents.Development, 20_000, Focus, CancellationToken.None, ContextConsumer.Ide,
            new ContextDestination(ContextChannels.SessionHook));

        Assert.Equal(2_000, package.BudgetTokens);
        var counter = new TiktokenTokenizers().For(null, null);
        Assert.True(Relations(package).Sum(item => counter.Count("- " + item.Text + "\n")) <= 2_000 * ContextEngine.RelationsShare);
    }

    // O mapa de um salto responde; a travessia nunca termina.
    private sealed class SlowReach(FakeMap inner) : Ports.IKnowledgeSearchRuntime
    {
        public async Task<System.Text.Json.Nodes.JsonObject> SearchKnowledgeAsync(System.Text.Json.Nodes.JsonObject request, CancellationToken ct)
        {
            if (request["graph"] is not null) await Task.Delay(Timeout.Infinite, ct);
            return await inner.SearchKnowledgeAsync(request, ct);
        }
    }
}
