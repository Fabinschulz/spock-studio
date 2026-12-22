using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Tests.Support;
using static Mariliz.Application.Tests.Support.BoundarySamples;

namespace Mariliz.Application.Tests;

// O pedido e a resposta do boundaries: o que o cliente monta, entende, ignora e recusa. O motor falso devolve o JSON; nada aqui sobe o Python.
public class ProjectBoundariesTests
{
    private static async Task<(FakeBoundariesEngine Engine, BoundaryMap? Result)> Ask(BoundaryQuery? query = null, FakeBoundariesEngine? engine = null)
    {
        engine ??= new FakeBoundariesEngine();
        var result = await new ProjectStructureMap(engine, "C:/dados").BoundariesAsync("p-aaaaaaaaaaaa", CancellationToken.None, query);
        return (engine, result);
    }

    private static JsonObject Options(FakeBoundariesEngine engine) => (JsonObject)((JsonObject)engine.Requests.Single()["graph"]!)["boundaries"]!;

    [Fact]
    public async Task O_pedido_padrao_pergunta_pelos_modulos_com_os_tetos_a_vista()
    {
        var (engine, _) = await Ask();

        var graph = (JsonObject)engine.Requests.Single()["graph"]!;
        Assert.Equal("boundaries", graph["op"]!.GetValue<string>());
        Assert.Null(graph["paths"]);
        var options = Options(engine);
        Assert.Equal((BoundaryQuery.DefaultPerLink, BoundaryQuery.DefaultLinks), (options["maxPerLink"]!.GetValue<int>(), options["maxLinks"]!.GetValue<int>()));
        Assert.Null(options["under"]);
    }

    [Fact]
    public async Task O_pedido_de_pastas_leva_a_pasta_base_e_as_extras_e_os_tetos_sao_aparados()
    {
        var (engine, _) = await Ask(new BoundaryQuery("web/src/features", ["web/src/shared"], MaxPerLink: 5000, MaxLinks: 0));

        var options = Options(engine);
        Assert.Equal("web/src/features", options["under"]!.GetValue<string>());
        Assert.Equal(["web/src/shared"], options["also"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Equal((BoundaryQuery.PerLinkCeiling, 1), (options["maxPerLink"]!.GetValue<int>(), options["maxLinks"]!.GetValue<int>()));
    }

    [Theory]
    [InlineData("web/")]
    [InlineData("/web")]
    [InlineData("web\\src")]
    [InlineData("web/../x")]
    [InlineData("")]
    public async Task Pasta_fora_do_formato_e_erro_de_quem_chama_e_nada_sai_para_o_motor(string folder)
    {
        var engine = new FakeBoundariesEngine();
        var query = folder.Length == 0 ? new BoundaryQuery("web", [folder]) : new BoundaryQuery(folder);

        await Assert.ThrowsAsync<ArgumentException>(() => Ask(query, engine));

        Assert.Empty(engine.Requests);
    }

    [Fact]
    public async Task Pastas_extras_sem_pasta_base_sao_recusadas()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Ask(new BoundaryQuery(Also: ["web/src/shared"])));
    }

    [Fact]
    public async Task A_resposta_completa_vira_o_grafo_tipado_com_classe_e_trecho_de_cada_aresta()
    {
        var engine = new FakeBoundariesEngine
        {
            Modules = Graph("modules", Items(Unit("src/Loja", "src/Loja/Loja.csproj", 9)),
                Items(Link("src/Loja", "src/Dados", 2,
                    Edge("src/Loja/A.cs", "src/Dados/B.cs", MapConfidence.Inferred, 12),
                    Edge("src/Loja/C.cs", "src/Dados/D.cs", MapConfidence.Ambiguous, null, "uses", "src/Dados/D.cs", "src/Dados/E.cs"))),
                Items(Cycle("src/Loja", "src/Dados")))
        };

        var (_, map) = await Ask(engine: engine);

        Assert.NotNull(map);
        Assert.Equal((7, BoundaryModes.Modules), (map.GraphRevision, map.Mode));
        Assert.Equal(new BoundaryUnit("src/Loja", 9, 0, "src/Loja/Loja.csproj"), Assert.Single(map.Units));
        var link = Assert.Single(map.Links);
        Assert.Equal((4, 2), (link.Total, link.Omitted));
        Assert.Equal(1, link.ByConfidence[MapConfidence.Inferred]);
        Assert.Equal(new BoundaryEvidence(12, 12), link.Edges[0].Evidence);
        Assert.Null(link.Edges[1].Evidence);
        Assert.Equal(["src/Dados/D.cs", "src/Dados/E.cs"], link.Edges[1].Candidates);
        Assert.Equal(1, map.Cycles.Total);
        Assert.Equal(["src/Loja", "src/Dados"], map.Cycles.Components[0].Example);
        Assert.NotEmpty(map.BlindSpots);
        Assert.NotEmpty(map.Limitations);
    }

    [Fact]
    public async Task Indice_que_nao_existe_e_resposta_nula()
    {
        var (_, map) = await Ask(engine: new FakeBoundariesEngine { Indexed = false });

        Assert.Null(map);
    }

    [Theory]
    [InlineData("sem_ponto_cego")]
    [InlineData("sem_limite")]
    [InlineData("classe_fora_do_vocabulario")]
    [InlineData("modo_desconhecido")]
    [InlineData("revisao_ausente")]
    public async Task Resposta_fora_do_contrato_e_recusada_inteira_em_vez_de_descartar_uma_ligacao(string defect)
    {
        var modules = Graph("modules", Items(Unit("a")), Items(Link("a", "b", 0, Edge("a/x.cs", "b/y.cs", MapConfidence.Inferred, 1))));
        switch (defect)
        {
            case "sem_ponto_cego": modules["blindSpots"] = new JsonArray(); break;
            case "sem_limite": modules["limitations"] = new JsonArray(); break;
            case "classe_fora_do_vocabulario": modules["links"]![0]!["edges"]![0]!["confidence"] = "quase"; break;
            case "modo_desconhecido": modules["mode"] = "arvore"; break;
            case "revisao_ausente": modules.Remove("graphRevision"); break;
        }
        var engine = new RawBoundariesEngine(modules);

        var map = await new ProjectStructureMap(engine, "C:/dados").BoundariesAsync("p-aaaaaaaaaaaa", CancellationToken.None);

        Assert.Null(map);
    }

    [Fact]
    public async Task Campo_novo_do_motor_nao_derruba_a_leitura()
    {
        var modules = Graph("modules", Items(Unit("a")));
        modules["campoNovo"] = "x";
        modules["units"]![0]!["outro"] = 1;

        var map = await new ProjectStructureMap(new RawBoundariesEngine(modules), "C:/dados").BoundariesAsync("p-aaaaaaaaaaaa", CancellationToken.None);

        Assert.NotNull(map);
    }

    // Devolve a resposta como está, inclusive sem revisão, que o FakeBoundariesEngine sempre preenche.
    private sealed class RawBoundariesEngine(JsonObject answer) : Mariliz.Application.Ports.IKnowledgeSearchRuntime
    {
        public Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct) =>
            Task.FromResult(new JsonObject
            {
                ["schema"] = "ai.knowledge.search.ack.v1", ["indexed"] = true, ["graph"] = new JsonObject { ["boundaries"] = answer.DeepClone() }
            });
    }
}
