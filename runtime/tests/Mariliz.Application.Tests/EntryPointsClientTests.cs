using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// Os pontos de entrada pelo cliente do mapa. As fixtures do contrato são a resposta de verdade do runtime (o teste do Python as compara com o que a
// operação escreve): o que o cliente lê aqui é o que o Python manda.
public class EntryPointsClientTests
{
    private const string Project = "p-aaaaaaaaaaaa";

    private static JsonObject Fixture(string kind, string name) =>
        (JsonObject)ContractFiles.ReadFixture(Path.Combine("intelligence", kind), $"ai.knowledge.entrypoints.v1--{name}.json")!;

    private static FakeReachEngine Engine(JsonObject answer) => new() { RawGraph = new JsonObject { ["entryPoints"] = answer } };

    private static Task<EntryPointMap?> Ask(FakeReachEngine engine, IEnumerable<string>? paths = null, int limit = EntryPointLimits.DefaultLimit, string? root = null) =>
        new ProjectStructureMap(engine, "C:/dados").EntryPointsAsync(Project, CancellationToken.None, paths, limit, root);

    [Fact]
    public async Task Le_a_resposta_da_fixture_do_contrato_em_registros_tipados()
    {
        var map = await Ask(Engine(Fixture("valid", "gabarito")));

        Assert.NotNull(map);
        Assert.Equal(1, map.GraphRevision);
        Assert.Equal((77, 5, 2, 32), (map.Counts.Total, map.Counts.Unresolved, map.Counts.Partial, map.Counts.Files));
        Assert.Equal(map.Counts.Total, map.Items.Count);
        Assert.Equal(26, map.Counts.ByKind[EntryPointKinds.Endpoint]);
        Assert.Equal(14, map.Counts.ByFramework["react-router"]);
        Assert.Equal(["react-router", "aspnet-minimal", "aspnet-controller", "nextjs-app", "nextjs-pages", "flutter-navigator", "go-router", "getx", "auto-route"], map.Readers);
        Assert.Equal((0, EntryPointLimits.DefaultLimit), (map.Cut.Omitted, map.Cut.Limit));
        Assert.False(map.Stale.Checked);
        Assert.NotEmpty(map.Limitations);

        var page = map.Items.Single(item => item is { Path: "/pedidos/:id", File: "web/src/app/routes.tsx" });
        Assert.Equal((EntryPointKinds.Page, "react-router", null, true, null), (page.Kind, page.Framework, page.Method, page.Resolved, page.Expression));
        Assert.Equal(("OrderDetailPage", "web/src/pages/OrderDetailPage.tsx", MapConfidence.Extracted), (page.Component, page.Module, page.Confidence));
        Assert.Equal(new ReachEvidence("web/src/app/routes.tsx", page.Line, page.Line), page.Evidence.Single());
        Assert.StartsWith("entry_point:web/src/app/routes.tsx#ep:", page.Id);

        var redirect = map.Items.Single(item => item is { Kind: EntryPointKinds.Redirect, Framework: "react-router" });
        Assert.Equal(("/antigo", "/pedidos"), (redirect.Path, redirect.Target));

        var endpoint = map.Items.Single(item => item is { Method: "DELETE", Framework: "aspnet-minimal" });
        Assert.Equal(("/api/orders/{id:guid}", "api/Program.cs", false), (endpoint.Path, endpoint.File, endpoint.Partial));
        Assert.Equal(2, map.Items.Count(item => item.Partial));
    }

    [Fact]
    public async Task Rota_por_arquivo_chega_como_inferida_com_o_arquivo_de_evidencia_e_a_tela_do_flutter_como_escrita()
    {
        var map = await Ask(Engine(Fixture("valid", "gabarito")));

        var byFile = map!.Items.Single(item => item is { Framework: "nextjs-app", Kind: EntryPointKinds.Page, Path: "/produtos/[id]" });
        Assert.Equal((MapConfidence.Inferred, true, 1), (byFile.Confidence, byFile.Resolved, byFile.Line));
        Assert.Equal(new ReachEvidence(byFile.File, 1, 1), byFile.Evidence.Single());
        Assert.StartsWith($"entry_point:{byFile.File}#ep:", byFile.Id);
        Assert.Contains(map.Items, item => item is { Framework: "nextjs-pages", Kind: EntryPointKinds.Endpoint, Method: null, Path: "/api/contato" });

        var screen = map.Items.Single(item => item is { Framework: "go-router", Path: "/loja/produtos/:id" });
        Assert.Equal((EntryPointKinds.Page, MapConfidence.Extracted, "ProdutoPage"), (screen.Kind, screen.Confidence, screen.Component));
        Assert.Equal((7, 4, 6), (map.Counts.ByFramework["flutter-navigator"], map.Counts.ByFramework["getx"], map.Counts.ByFramework["go-router"]));
        var generated = map.Items.Single(item => item is { Framework: "auto-route", Path: "/conta/dados" });
        Assert.Equal(("DadosRoute", "movel/lib/auto/meus_dados.dart"), (generated.Component, generated.Module));
        var redirect = map.Items.Single(item => item is { Framework: "auto-route", Kind: EntryPointKinds.Redirect });
        Assert.Equal(("/conta", "/conta/dados"), (redirect.Path, redirect.Target));
        Assert.Contains(map.BlindSpots, spot => spot.Kind == "flutter_routes");
        Assert.Contains(map.BlindSpots, spot => spot.Kind == "unread_file_routes");
        Assert.Contains(map.BlindSpots, spot => spot.Kind == "unconfirmed_file_routes");
    }

    [Fact]
    public async Task Caminho_dinamico_chega_nao_resolvido_com_a_expressao_escrita_e_sem_caminho()
    {
        var map = await Ask(Engine(Fixture("valid", "gabarito")));

        var unresolved = map!.Items.Where(item => !item.Resolved).ToList();
        Assert.Equal(["/filial/$filialAtual", "ApiRoutes.Status", "AvisosRoute.page", "caminhoDoPerfil()", "tenantPath(matriz)"], unresolved.Select(item => item.Expression).Order(StringComparer.Ordinal));
        Assert.All(unresolved, item => Assert.Null(item.Path));
        Assert.Contains(map.BlindSpots, spot => spot.Kind == "unresolved_paths");
    }

    [Fact]
    public async Task Lista_vazia_vem_sempre_com_os_pontos_cegos_do_que_nenhum_leitor_le()
    {
        var map = await Ask(Engine(Fixture("valid", "sem-indice")));

        Assert.NotNull(map);
        Assert.Empty(map.Items);
        Assert.Null(map.GraphRevision);
        Assert.Equal(0, map.Counts.Total);
        Assert.Contains(map.BlindSpots, spot => spot.Kind == "not_indexed");
        Assert.Contains(map.BlindSpots, spot => spot.Kind == "file_routes");
        Assert.Contains(map.BlindSpots, spot => spot.Kind == "background_entries");
    }

    [Theory]
    [InlineData("resolvido-sem-caminho")]
    [InlineData("nao-resolvido-com-caminho")]
    [InlineData("sem-ponto-cego")]
    public async Task Resposta_que_o_contrato_recusa_nao_vira_lista(string name) =>
        Assert.Null(await Ask(Engine(Fixture("invalid", name))));

    [Theory]
    [InlineData("schema")]
    [InlineData("entryPoints")]
    [InlineData("counts")]
    [InlineData("cut")]
    [InlineData("stale")]
    [InlineData("blindSpots")]
    [InlineData("readers")]
    [InlineData("graphRevision")]
    public async Task Campo_do_contrato_faltando_recusa_a_resposta_toda(string field)
    {
        var answer = Fixture("valid", "gabarito");
        answer.Remove(field);

        Assert.Null(await Ask(Engine(answer)));
    }

    [Fact]
    public async Task Item_sem_um_campo_ou_resposta_de_outro_schema_recusa_a_resposta_toda()
    {
        var withoutFile = Fixture("valid", "gabarito");
        withoutFile["entryPoints"]![0]!.AsObject().Remove("file");
        var otherSchema = Fixture("valid", "gabarito");
        otherSchema["schema"] = "ai.knowledge.entrypoints.v2";

        Assert.Null(await Ask(Engine(withoutFile)));
        Assert.Null(await Ask(Engine(otherSchema)));
    }

    [Fact]
    public async Task Sem_indice_fora_do_ar_ou_sem_a_resposta_da_operacao_volta_nulo()
    {
        Assert.Null(await Ask(new FakeReachEngine { RawGraph = new JsonObject { ["entryPoints"] = Fixture("valid", "gabarito") }, Indexed = false }));
        Assert.Null(await Ask(new FakeReachEngine { Fails = new HttpRequestException("fora do ar") }));
        Assert.Null(await Ask(new FakeReachEngine { RawGraph = new JsonObject() }));
    }

    [Fact]
    public async Task O_pedido_do_projeto_inteiro_sai_sem_caminhos_com_o_teto_padrao_a_vista()
    {
        var engine = Engine(Fixture("valid", "gabarito"));

        await Ask(engine);

        var graph = engine.Graph;
        Assert.Equal(["op", "entryPoints"], graph.Select(item => item.Key));
        Assert.Equal("entryPoints", graph["op"]!.GetValue<string>());
        Assert.Equal(EntryPointLimits.DefaultLimit, graph["entryPoints"]!["limit"]!.GetValue<int>());
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("intelligence", "ai.knowledge.search.v1.schema.json"), engine.Requests.Single()));
    }

    [Fact]
    public async Task O_pedido_com_pasta_teto_e_raiz_e_o_da_fixture_do_contrato_e_passa_no_schema()
    {
        var fixture = (JsonObject)ContractFiles.ReadFixture(Path.Combine("intelligence", "valid"), "ai.knowledge.search.v1--grafo-pontos-de-entrada-de-uma-pasta.json")!;
        var wanted = fixture["graph"]!.AsObject();
        var engine = Engine(Fixture("valid", "gabarito"));

        await Ask(engine, wanted["paths"]!.AsArray().Select(node => node!.GetValue<string>()), wanted["entryPoints"]!["limit"]!.GetValue<int>(), wanted["root"]!.GetValue<string>());

        var sent = engine.Requests.Single();
        Assert.True(JsonNode.DeepEquals(wanted, sent["graph"]), "O graph do cliente difere do da fixture válida do contrato.");
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("intelligence", "ai.knowledge.search.v1.schema.json"), sent));
    }

    [Fact]
    public async Task O_teto_fora_da_faixa_e_ajustado_e_caminho_fora_do_formato_e_erro_de_quem_chama()
    {
        var engine = Engine(Fixture("valid", "gabarito"));

        await Ask(engine, limit: 100_000);

        Assert.Equal(EntryPointLimits.MaxLimit, engine.Graph["entryPoints"]!["limit"]!.GetValue<int>());
        await Assert.ThrowsAsync<ArgumentException>(() => Ask(Engine(Fixture("valid", "gabarito")), ["../fora"]));
    }
}
