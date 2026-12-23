using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Registry;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// 6.10: o texto que o motor monta para a pergunta sobre uma região do mapa, com o mapa trocado por respostas prontas. A travessia é do motor e o
// índice de verdade está em ContextFocusEndToEndTests.
public sealed class ContextFocusTextTests : IDisposable
{
    private const string Focus = "src/Orders/OrderService.cs";

    private readonly OAuthHubHarness _h = new();
    private readonly WorkspaceAuthorizer _workspace = new(new LocalWorkspaceFileSystem());

    public ContextFocusTextTests()
    {
        _workspace.Authorize(_h.Project.Root);
        _h.Project.Write(Focus, "public class OrderService { /* CORPO-DO-ARQUIVO */ }\n");
        _h.Project.Write("src/Orders/OrderRepo.cs", "public class OrderRepo { OrderService s; }\n");
        _h.Project.Write("src/Api/OrdersController.cs", "public class OrdersController { OrderService s; }\n");
        _h.Project.Write("src/Web/Routes.cs", "public class Routes { OrdersController c; }\n");
        _h.Project.Write("tests/OrderServiceTests.cs", "public class OrderServiceTests { OrderService s; }\n");
        _h.Project.Write("src/Shared/Money.cs", "public class Money { }\n");
    }

    public void Dispose() => _h.Dispose();

    private static FakeMap Map(bool reachMissing = false, bool indexed = true, int members = 1)
    {
        var map = new FakeMap { ReachMissing = reachMissing, Indexed = indexed, Members = members };
        map.Dependents[Focus] = ([("src/Api/OrdersController.cs", "uses"), ("tests/OrderServiceTests.cs", "tests")], false);
        map.Dependents["src/Api/OrdersController.cs"] = ([("src/Web/Routes.cs", "uses")], false);
        map.Neighbors.Add(("src/Shared/Money.cs", "uses", "out"));
        return map;
    }

    private ContextEngine Engine(FakeMap map, IKnowledgeStore? knowledge = null) => new(_workspace,
        new HarnessStatusService(_workspace, new TestFilesFactory(), _h.Clock), new FileTechnologyProfileStore(_h.DataDir), new TiktokenTokenizers(), _h.Clock,
        sources: new ContextSources(
            Search: new ProjectIndexSearch(new TestFilesFactory(), new FileDecisionStore(_h.DataDir), map, _h.DataDir),
            Files: new TestFilesFactory(), Map: new ProjectStructureMap(map, _h.DataDir), Knowledge: knowledge));

    private Task<FocusText> Ask(FakeMap map, string kind = FocusRegionKinds.File, string target = Focus, IKnowledgeStore? knowledge = null) =>
        Engine(map, knowledge).FocusTextAsync(_h.ProjectId, new FocusRegion(kind, target), CancellationToken.None);

    [Fact]
    public async Task O_texto_de_um_arquivo_traz_quem_depende_os_testes_o_que_ele_usa_e_os_pontos_cegos_sem_conteudo_de_arquivo()
    {
        var map = Map();

        var focus = await Ask(map);

        Assert.Equal(KnowledgeMapStates.Read, focus.State);
        var text = focus.Text!;
        Assert.StartsWith($"Sobre o arquivo `{Focus}`.\n\nImpacto do foco (até 2 saltos): 2 arquivos dependem dele e 1 teste a rodar; aqui: 2 e 1.\n", text);
        Assert.Contains("\nQuem depende direto:\n- src/Api/OrdersController.cs [uses] (strong)\n", text);
        Assert.Contains("\nTestes a rodar:\n- tests/OrderServiceTests.cs [tests] (strong)\n", text);
        Assert.Contains("\n- O que o foco usa (1): src/Shared/Money.cs (uses).\n", text);
        Assert.Contains("\nQuem depende por mais de um salto:\n- src/Web/Routes.cs [uses] (strong, 2 saltos) via src/Api/OrdersController.cs\n", text);
        Assert.Contains("\nPontos cegos:\n- ", text);
        Assert.Contains("é uma aproximação", text);
        Assert.EndsWith("\nMinha pergunta: ", text);
        Assert.DoesNotContain("CORPO-DO-ARQUIVO", text);
        Assert.NotEmpty(focus.BlindSpots);
        Assert.All(focus.BlindSpots, spot => Assert.Contains(spot, text));
        Assert.Equal((text.Length, ContextEngine.MaxFocusTextChars, 0), (focus.Characters, focus.MaxCharacters, focus.Omitted));
        Assert.True(focus.Tokens > 0);
        Assert.True(focus.Complete);
        Assert.False(text.Contains('\u2014') || text.Contains('\u2013'));
        // Uma travessia só, a mesma de spock_impact.
        Assert.Equal(2, Assert.Single(map.Reaches)["depth"]!.GetValue<int>());
    }

    [Fact]
    public async Task O_texto_nao_passa_do_teto_diz_quantos_nao_couberam_e_mantem_os_pontos_cegos()
    {
        var map = Map();
        var many = Enumerable.Range(1, 30).Select(number => $"src/{new string('a', 90)}/Consumidor{number:00}.cs").ToList();
        foreach (var path in many) _h.Project.Write(path, "class Usa {}\n");
        map.Dependents[Focus] = ([.. many.Select(path => (path, "uses"))], false);

        var focus = await Ask(map);

        Assert.True(focus.Characters <= ContextEngine.MaxFocusTextChars, $"{focus.Characters}");
        Assert.True(focus.Omitted > 0);
        Assert.Contains($"{focus.Omitted} arquivos ligados ao foco não couberam neste texto.", focus.Text);
        Assert.Contains("\nPontos cegos:\n", focus.Text);
        Assert.Contains("30 arquivos dependem dele", focus.Text);
        Assert.EndsWith("\nMinha pergunta: ", focus.Text);
    }

    [Fact]
    public async Task Com_dependentes_de_sobra_o_texto_ainda_lista_os_testes()
    {
        var map = Map();
        var many = Enumerable.Range(1, 30).Select(number => $"src/{new string('a', 90)}/Consumidor{number:00}.cs").ToList();
        foreach (var path in many) _h.Project.Write(path, "class Usa {}\n");
        map.Dependents[Focus] = ([.. many.Select(path => (path, "uses")), ("tests/OrderServiceTests.cs", "tests")], false);

        var focus = await Ask(map);

        Assert.Contains("\nTestes a rodar:\n- tests/OrderServiceTests.cs [tests] (strong)\n", focus.Text);
        Assert.Contains("\nQuem depende direto:\n- src/", focus.Text);
        Assert.True(focus.Omitted > 0);
        Assert.True(focus.Characters <= ContextEngine.MaxFocusTextChars, $"{focus.Characters}");
    }

    [Fact]
    public async Task Com_o_corte_por_salto_as_contagens_sao_piso_e_o_texto_nao_afirma_que_nao_ha_teste()
    {
        var map = Map();
        var many = Enumerable.Range(1, 130).Select(number => $"src/Uso/Consumidor{number:000}.cs").ToList();
        foreach (var path in many) _h.Project.Write(path, "class Usa {}\n");
        map.Dependents[Focus] = ([.. many.Select(path => (path, "uses"))], false);

        var focus = await Ask(map);

        Assert.Contains("ao menos 100 arquivos dependem dele e nenhum teste apareceu antes do corte", focus.Text);
        Assert.DoesNotContain("0 testes a rodar", focus.Text);
    }

    [Fact]
    public async Task O_texto_de_um_modulo_parte_dos_arquivos_dele_e_so_conta_o_que_e_de_fora()
    {
        var map = Map();
        map.Modules["Orders"] = [Focus, "src/Orders/OrderRepo.cs"];
        map.Dependents["src/Orders/OrderRepo.cs"] = ([(Focus, "uses"), ("src/Web/Routes.cs", "uses")], false);
        map.Depends[Focus] = [("src/Shared/Money.cs", "uses"), ("src/Orders/OrderRepo.cs", "uses")];
        map.Depends["src/Orders/OrderRepo.cs"] = [("src/Shared/Money.cs", "uses")];

        var focus = await Ask(map, FocusRegionKinds.Module, "Orders");

        var text = focus.Text!;
        Assert.StartsWith("Sobre o módulo `Orders` (2 arquivos no índice).\n", text);
        Assert.Equal([Focus, "src/Orders/OrderRepo.cs"], Assert.Single(map.Seeds));
        Assert.Contains("2 arquivos dependem dele e 1 teste a rodar", text);
        Assert.DoesNotContain("- src/Orders/", text);
        Assert.Contains("O que o foco usa (1): src/Shared/Money.cs (uses, 2 arquivos).", text);
    }

    [Fact]
    public async Task A_raiz_do_projeto_e_o_modulo_desconhecido_dizem_o_que_sao()
    {
        var map = Map();
        map.Modules["."] = [Focus];

        Assert.StartsWith("Sobre a raiz do projeto (1 arquivo no índice).\n", (await Ask(map, FocusRegionKinds.Module, ".")).Text);
        var unknown = (await Ask(map, FocusRegionKinds.Module, "nao-existe")).Text!;
        Assert.Contains("O mapa do índice não tem este módulo.", unknown);
        Assert.DoesNotContain("depende", unknown);
    }

    [Fact]
    public async Task Conhecimento_leva_so_onde_esta_ancorado_sem_titulo_nem_texto()
    {
        var store = new FileKnowledgeStore(_h.DataDir);
        var now = _h.Clock.UtcNow;
        store.Save(new KnowledgeEntry("kn-0123456789ab", _h.ProjectId, "pattern", "TITULO-SIGILOSO", "SEGREDO-FALSO", "valid", ContextClassifications.Declared,
            [new KnowledgeAnchor(Focus, null), new KnowledgeAnchor("src/Sumiu.cs", null)], null, null, [], new KnowledgeOrigin("person", null, null),
            now, now, now, null, false));
        var map = Map();

        var text = (await Ask(map, FocusRegionKinds.Knowledge, "kn-0123456789ab", store)).Text!;

        Assert.StartsWith($"Sobre um conhecimento aprovado deste projeto.\nEle está ancorado em: `{Focus}`.\n", text);
        Assert.Contains("1 âncora não existe mais no projeto.", text);
        Assert.Contains("- src/Api/OrdersController.cs [uses] (strong)", text);
        Assert.DoesNotContain("TITULO-SIGILOSO", text);
        Assert.DoesNotContain("SEGREDO-FALSO", text);
        await Assert.ThrowsAsync<EngineException>(() => Ask(map, FocusRegionKinds.Knowledge, "kn-ffffffffffff", store));
    }

    [Fact]
    public async Task Sem_resposta_do_impacto_o_texto_leva_as_relacoes_diretas_e_diz_o_motivo()
    {
        var map = Map(reachMissing: true);
        map.Neighbors.Add(("src/Api/OrdersController.cs", "uses", "in"));

        var focus = await Ask(map);

        Assert.False(focus.Complete);
        Assert.Contains("Quem usa o foco (1): src/Api/OrdersController.cs (uses).", focus.Text);
        Assert.Contains(focus.Limitations, line => line.Contains("não respondeu agora") && line.Contains("não conclua que ninguém mais usa"));
        Assert.Empty(focus.BlindSpots);
    }

    [Fact]
    public async Task Sem_o_impacto_o_texto_de_um_modulo_nao_afirma_nada_sobre_quem_o_usa()
    {
        var map = Map(reachMissing: true);
        map.Modules["Orders"] = [Focus];
        map.Depends[Focus] = [("src/Shared/Money.cs", "uses")];

        var focus = await Ask(map, FocusRegionKinds.Module, "Orders");

        Assert.False(focus.Complete);
        Assert.Contains("este texto não diz quem depende do foco", focus.Text);
        Assert.Contains("O que o foco usa (1): src/Shared/Money.cs (uses).", focus.Text);
        Assert.DoesNotContain("não registra relação direta", focus.Text);
    }

    [Fact]
    public async Task Sem_indice_nao_ha_texto_e_um_arquivo_fora_do_mapa_e_dito()
    {
        var empty = await Ask(Map(indexed: false));
        Assert.Equal((KnowledgeMapStates.NotIndexed, (string?)null, 0), (empty.State, empty.Text, empty.Characters));

        var outside = Map(members: 0);
        Assert.Contains("O mapa do índice não tem este arquivo", (await Ask(outside)).Text);
        Assert.Empty(outside.Reaches);
        Assert.Contains("O arquivo não existe mais no projeto", (await Ask(Map(), target: "src/Nada.cs")).Text);
    }

    [Theory]
    [InlineData("file", "../fora.cs")]
    [InlineData("file", "C:/fora/x.cs")]
    [InlineData("file", "APP-12")]
    [InlineData("file", "")]
    [InlineData("module", "a/../b")]
    [InlineData("module", "a\\b")]
    [InlineData("knowledge", "../x")]
    [InlineData("knowledge", "kn-1234")]
    [InlineData("pasta", "src")]
    public void Alvo_que_nao_serve_e_recusado_antes_de_qualquer_leitura(string kind, string target)
    {
        var error = Assert.Throws<EngineException>(() => FocusRegion.Of(kind, target, _h.Project.Root));

        Assert.Equal("INVALID_ARGUMENT", error.Code);
    }

    [Fact]
    public void O_contrato_leva_o_tamanho_o_corte_e_os_pontos_cegos()
    {
        var json = ContextFocusService.ToJson("p-1", new FocusText(KnowledgeMapStates.Read, "abc", 3, 3_200, 1, 2, ["cego"], ["limite"], true));

        Assert.Equal(["projectId", "state", "text", "characters", "maxCharacters", "tokens", "omitted", "complete", "blindSpots", "limitations"],
            json.Select(pair => pair.Key));
        Assert.Null(ContextFocusService.ToJson("p-1", FocusText.Without(KnowledgeMapStates.Unavailable))["text"]);
    }
}
