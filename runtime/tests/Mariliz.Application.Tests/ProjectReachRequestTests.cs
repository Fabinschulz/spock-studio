using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// O pedido do impacto transitivo: o que o cliente monta e o que ele recusa antes de falar com o motor.
public class ProjectReachRequestTests
{
    private static readonly string[] Seeds = [ReachSamples.Seed];

    private static async Task<(FakeReachEngine Engine, ReachResult? Result)> Ask(
        IEnumerable<string>? seeds = null, ReachQuery? query = null, string? root = null, FakeReachEngine? engine = null)
    {
        engine ??= new FakeReachEngine();
        var result = await new ProjectStructureMap(engine, "C:/dados").ReachAsync("p-aaaaaaaaaaaa", seeds ?? Seeds, CancellationToken.None, query, root);
        return (engine, result);
    }

    [Fact]
    public async Task O_pedido_sai_no_envelope_da_busca_com_as_opcoes_padrao_a_vista()
    {
        var (engine, _) = await Ask();

        var request = engine.Requests.Single();
        Assert.Equal("ai.knowledge.search.v1", request["schema"]!.GetValue<string>());
        Assert.Equal("p-aaaaaaaaaaaa", request["projectId"]!.GetValue<string>());
        Assert.Equal("C:/dados", request["knowledgeRoot"]!.GetValue<string>());
        var graph = engine.Graph;
        Assert.Equal("reach", graph["op"]!.GetValue<string>());
        Assert.Equal([ReachSamples.Seed], graph["paths"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Null(graph["root"]);
        var options = graph["reach"]!.AsObject();
        Assert.Equal((3, 100, 300, ""), (options["depth"]!.GetValue<int>(), options["maxPerDepth"]!.GetValue<int>(), options["maxTotal"]!.GetValue<int>(), options["minConfidence"]!.GetValue<string>()));
        Assert.Equal(["imports", "uses", "tests"], options["kinds"]!.AsArray().Select(node => node!.GetValue<string>()));
    }

    [Fact]
    public async Task O_pedido_com_todas_as_opcoes_e_o_da_fixture_do_contrato_e_passa_no_schema()
    {
        var fixture = (JsonObject)ContractFiles.ReadFixture(Path.Combine("intelligence", "valid"), "ai.knowledge.search.v1--grafo-alcance.json")!;
        var wanted = fixture["graph"]!.AsObject();
        var options = wanted["reach"]!.AsObject();

        var (engine, _) = await Ask(
            wanted["paths"]!.AsArray().Select(node => node!.GetValue<string>()),
            new ReachQuery(options["depth"]!.GetValue<int>(), options["kinds"]!.AsArray().Select(node => node!.GetValue<string>()).ToList(),
                options["minConfidence"]!.GetValue<string>(), options["maxPerDepth"]!.GetValue<int>(), options["maxTotal"]!.GetValue<int>()),
            wanted["root"]!.GetValue<string>());

        var sent = engine.Requests.Single();
        Assert.True(JsonNode.DeepEquals(wanted, sent["graph"]), "O graph do cliente difere do da fixture válida do contrato.");
        sent["projectId"] = fixture["projectId"]!.DeepClone();
        sent["knowledgeRoot"] = fixture["knowledgeRoot"]!.DeepClone();
        sent["query"] = fixture["query"]!.DeepClone();
        sent["limit"] = fixture["limit"]!.DeepClone();
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("intelligence", "ai.knowledge.search.v1.schema.json"), sent));
    }

    [Fact]
    public async Task A_pasta_do_projeto_vai_no_pedido_e_a_pergunta_comum_continua_sem_opcoes_nem_pasta()
    {
        var (withRoot, _) = await Ask(root: "C:/projetos/loja");
        Assert.Equal("C:/projetos/loja", withRoot.Graph["root"]!.GetValue<string>());

        var engine = new FakeReachEngine(new JsonObject());
        await new ProjectStructureMap(engine, "C:/dados").SummaryAsync("p-aaaaaaaaaaaa", CancellationToken.None);
        Assert.Equal(["op"], engine.Graph.Select(item => item.Key));
    }

    [Theory]
    [InlineData(7, 6)]
    [InlineData(6, 6)]
    [InlineData(1, 1)]
    [InlineData(0, 1)]
    [InlineData(-3, 1)]
    public async Task A_profundidade_acima_do_teto_vem_para_o_teto_e_a_abaixo_de_um_para_um(int asked, int sent)
    {
        var (engine, _) = await Ask(query: new ReachQuery(Depth: asked));

        Assert.Equal(sent, engine.Graph["reach"]!["depth"]!.GetValue<int>());
    }

    [Fact]
    public async Task Os_tetos_de_arquivos_ficam_dentro_do_contrato()
    {
        var (engine, _) = await Ask(query: new ReachQuery(MaxPerDepth: 5000, MaxTotal: 0));

        var options = engine.Graph["reach"]!;
        Assert.Equal(ReachQuery.PerDepthCeiling, options["maxPerDepth"]!.GetValue<int>());
        Assert.Equal(1, options["maxTotal"]!.GetValue<int>());
    }

    [Fact]
    public async Task Tipos_repetidos_saem_uma_vez_e_a_lista_vazia_vale_todos()
    {
        var (some, _) = await Ask(query: new ReachQuery(Kinds: ["tests", "tests", "imports"]));
        var (all, _) = await Ask(query: new ReachQuery(Kinds: []));

        Assert.Equal(["tests", "imports"], some.Graph["reach"]!["kinds"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Equal(MapKinds.All, all.Graph["reach"]!["kinds"]!.AsArray().Select(node => node!.GetValue<string>()));
    }

    [Fact]
    public async Task Sem_sementes_nao_pergunta_e_devolve_nulo_como_as_outras_perguntas()
    {
        var (engine, result) = await Ask(seeds: []);

        Assert.Null(result);
        Assert.Empty(engine.Requests);
    }

    [Fact]
    public async Task Sementes_repetidas_saem_uma_vez()
    {
        var (engine, _) = await Ask(seeds: [ReachSamples.Seed, ReachSamples.Seed, "src/app/shell.ts"]);

        Assert.Equal([ReachSamples.Seed, "src/app/shell.ts"], engine.Graph["paths"]!.AsArray().Select(node => node!.GetValue<string>()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("src\\app\\main.ts")]
    [InlineData("../fora.ts")]
    [InlineData("src/../fora.ts")]
    public async Task Semente_invalida_e_erro_de_quem_chama_e_nada_sai(string seed)
    {
        var engine = new FakeReachEngine();

        await Assert.ThrowsAsync<ArgumentException>(() => Ask(seeds: [seed], engine: engine));

        Assert.Empty(engine.Requests);
    }

    [Fact]
    public async Task Semente_acima_de_500_caracteres_e_recusada()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Ask(seeds: [new string('a', 501)]));
    }

    [Fact]
    public async Task Tipo_ou_piso_fora_do_vocabulario_e_recusado_sem_chamar_o_motor()
    {
        var engine = new FakeReachEngine();

        await Assert.ThrowsAsync<ArgumentException>(() => Ask(query: new ReachQuery(Kinds: ["imports", "calls"]), engine: engine));
        await Assert.ThrowsAsync<ArgumentException>(() => Ask(query: new ReachQuery(MinConfidence: "ambiguous"), engine: engine));

        Assert.Empty(engine.Requests);
    }

    [Theory]
    [InlineData("extracted")]
    [InlineData("inferred")]
    public async Task O_piso_de_confianca_do_contrato_vai_no_pedido(string floor)
    {
        var (engine, _) = await Ask(query: new ReachQuery(MinConfidence: floor));

        Assert.Equal(floor, engine.Graph["reach"]!["minConfidence"]!.GetValue<string>());
    }
}
