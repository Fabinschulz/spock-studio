using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Context;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// As capacidades candidatas pelo cliente do mapa. As fixtures do contrato são a resposta de verdade do runtime (o teste do Python as compara com o que a
// operação escreve): o que o cliente lê aqui é o que o Python manda.
public partial class CapabilitiesClientTests
{
    private const string Project = "p-aaaaaaaaaaaa";
    private const string Reports = "web/src/pages/ReportsPage.tsx";

    internal static JsonObject Fixture(string kind, string name) =>
        (JsonObject)ContractFiles.ReadFixture(Path.Combine("intelligence", kind), $"ai.knowledge.capabilities.v1--{name}.json")!;

    internal static FakeReachEngine Engine(JsonObject answer) => new() { RawGraph = new JsonObject { ["capabilities"] = answer } };

    private static Task<CapabilityMap?> Ask(FakeReachEngine engine, IEnumerable<string>? paths = null, int limit = CapabilityLimits.DefaultLimit, string? root = null) =>
        new ProjectStructureMap(engine, "C:/dados").CapabilitiesAsync(Project, CancellationToken.None, paths, limit, root);

    private static Task<CapabilityMap?> AskOne(FakeReachEngine engine, string id, int maxFiles = CapabilityLimits.DefaultFiles, string? root = null) =>
        new ProjectStructureMap(engine, "C:/dados").CapabilityAsync(Project, id, CancellationToken.None, maxFiles, root);

    private static string ReportsId() => Fixture("valid", "detalhe")["capabilities"]![0]!["entryPoint"]!["id"]!.GetValue<string>();

    // Nome de campo que afirmaria chance, nota ou quanto da migração está feito.
    [GeneratedRegex("probabil|likel|percent|pct|score|ratio|migrat|progress|coverage", RegexOptions.IgnoreCase)]
    private static partial Regex Forbidden();

    [Fact]
    public async Task Le_a_lista_da_fixture_do_contrato_em_registros_tipados()
    {
        var map = await Ask(Engine(Fixture("valid", "lista")));

        Assert.NotNull(map);
        Assert.Equal(1, map.GraphRevision);
        Assert.Equal((6, 5, 5, 1, 0, 4, 0), (map.Counts.EntryPoints, map.Counts.Candidates, map.Counts.Selected, map.Counts.Skipped, map.Counts.BeyondCeiling,
            map.Counts.Origins, map.Counts.ClosuresCut));
        Assert.Equal((4, 4), (map.Counts.Boundaries, map.Counts.BoundariesReached));
        Assert.Equal(5, map.Counts.ByBasis[CapabilityOriginBasis.Module]);
        Assert.Equal((5, 5, 11, 4, 6, 1), (map.Overlap.Population, map.Overlap.CoreAt, map.Overlap.Files, map.Overlap.Exclusive, map.Overlap.Shared, map.Overlap.Core));
        Assert.Equal(["web/src/shared/ui/Button.tsx"], map.Overlap.CoreSample);
        Assert.Equal((0, CapabilityLimits.DefaultLimit), (map.Cut.Omitted, map.Cut.Limit));
        Assert.False(map.Stale.Checked);
        Assert.NotEmpty(map.Limitations);
        Assert.Equal(5, map.Items.Count);

        var reports = map.Items.Single(item => item.EntryPoint.Path == "/relatorios");
        Assert.Equal(("capability:" + reports.EntryPoint.Id, CapabilityStates.Candidate), (reports.Id, reports.State));
        Assert.Equal(new CapabilityOrigin(Reports, CapabilityOriginBasis.Module), reports.Origin);
        Assert.Equal((EntryPointKinds.Page, "web/src/app/routes.tsx", Reports), (reports.EntryPoint.Kind, reports.EntryPoint.File, reports.EntryPoint.Module));
        Assert.Equal(new CapabilityClosure(8, 3, 2, 5, 1, new ClosureStrengths(8, 0, 0), new CapabilityCut(0, CapabilityLimits.MaxFiles)), reports.Closure);
        Assert.Equal(new CapabilityTestCounts(3, 1, 1, 1), reports.Tests);
        Assert.Equal(new CapabilityBoundaries(3, 1, 2, 0, 1), reports.Boundaries);
        Assert.Equal(new CapabilityBoundaries(0, 0, 0, 0, 0), map.Items.Single(item => item.EntryPoint.Path == "/pedidos/:id").Boundaries);
        Assert.Equal(0, reports.SharedOrigin);
        Assert.Null(reports.Detail);
    }

    [Fact]
    public async Task Toda_capacidade_e_candidata_e_o_que_o_leitor_de_bordas_nao_le_vem_dito()
    {
        var map = await Ask(Engine(Fixture("valid", "lista")));

        Assert.All(map!.Items, item => Assert.Equal(CapabilityStates.Candidate, item.State));
        Assert.Contains(map.BlindSpots, spot => spot.Kind == "boundaries_by_file");
        Assert.Contains(map.BlindSpots, spot => spot.Kind == "boundary_readers_only");
        Assert.Contains(map.BlindSpots, spot => spot.Kind == "file_closure");
    }

    [Fact]
    public async Task Duas_rotas_para_a_mesma_tela_chegam_com_o_mesmo_fecho_e_nada_exclusivo()
    {
        var map = await Ask(Engine(Fixture("valid", "lista")));

        var orders = map!.Items.Single(item => item.EntryPoint.Path == "/pedidos");
        var purchases = map.Items.Single(item => item.EntryPoint.Path == "/compras");
        Assert.Equal((orders.Origin, orders.Closure), (purchases.Origin, purchases.Closure));
        Assert.Equal((1, 0), (orders.SharedOrigin, orders.Closure.Exclusive));
        Assert.Contains(map.BlindSpots, spot => spot.Kind == "shared_origin");
    }

    [Fact]
    public async Task Le_o_detalhe_com_os_arquivos_do_fecho_em_ordem_de_salto_e_os_testes()
    {
        var map = await AskOne(Engine(Fixture("valid", "detalhe")), ReportsId(), CapabilityLimits.MaxFiles);

        var detail = Assert.Single(map!.Items).Detail;
        Assert.NotNull(detail);
        var origin = detail.Members[0];
        Assert.Equal((Reports, 0, ImpactStrength.Strong, ClosureBands.Exclusive, 1, null), (origin.File, origin.Distance, origin.Strength, origin.Band, origin.Owners, origin.Via));
        Assert.Empty(origin.Evidence);
        Assert.Equal(8, detail.Members.Count);
        Assert.Equal(detail.Members.Select(member => member.Distance).Order(), detail.Members.Select(member => member.Distance));
        var index = detail.Members.Single(member => member.File == "web/src/features/orders/index.ts");
        Assert.Equal((1, ClosureBands.Shared, 3, Reports), (index.Distance, index.Band, index.Owners, index.Via));
        Assert.Equal(new ReachEvidence(Reports, 1, 1), index.Evidence.Single());
        Assert.Equal((ClosureBands.Core, 5), (detail.Members.Single(member => member.File == "web/src/shared/ui/Button.tsx").Band, map.Overlap.Population));
        Assert.Equal(new CapabilityCut(0, CapabilityLimits.MaxFiles), detail.MembersCut);
        Assert.Equal(
            [
                new CapabilityTest("web/src/features/reports/ReportTable.test.tsx", 1, ClosureBands.Exclusive),
                new CapabilityTest("web/src/features/orders/OrderList.test.tsx", 1, ClosureBands.Shared),
                new CapabilityTest("web/src/shared/ui/Button.test.tsx", 1, ClosureBands.Core)
            ],
            detail.Tests);
        Assert.Equal(0, detail.TestsCut.Omitted);
    }

    [Fact]
    public async Task Le_no_detalhe_as_bordas_com_a_faixa_do_arquivo_que_as_escreve()
    {
        var map = await AskOne(Engine(Fixture("valid", "detalhe")), ReportsId(), CapabilityLimits.MaxFiles);

        var detail = Assert.Single(map!.Items).Detail!;
        Assert.Equal(
            [("POST", "/relatorios/exportar", ClosureBands.Exclusive, 1), ("GET", "/pedidos", ClosureBands.Shared, 2), ("GET", null, ClosureBands.Shared, 3)],
            detail.Boundaries.Select(call => (call.Method, call.Path, call.Band, call.Distance)));
        var export = detail.Boundaries[0];
        Assert.Equal(("fetch", "web/src/features/reports/ReportTable.tsx", 4, 1, true, false), (export.Called, export.File, export.Line, export.Sites, export.Resolved, export.Partial));
        Assert.Equal((null, null, null, 0), (export.Host, export.Base, export.Expression, export.Parameters));
        Assert.Equal(new ReachEvidence("web/src/features/reports/ReportTable.tsx", 4, 4), export.Evidence.Single());
        // Sem literal no endereço a chamada não some: sai sem caminho e com o que foi escrito.
        Assert.Equal((false, "path"), (detail.Boundaries[2].Resolved, detail.Boundaries[2].Expression));
        Assert.Equal((0, 200), (detail.BoundariesCut.Omitted, detail.BoundariesCut.Limit));
    }

    [Fact]
    public async Task Borda_fora_do_contrato_recusa_a_resposta_toda()
    {
        static JsonObject First(JsonObject answer) => answer["capabilities"]![0]!["detail"]!["boundaries"]![0]!.AsObject();
        var kind = Fixture("valid", "detalhe");
        First(kind)["kind"] = "queue";
        var band = Fixture("valid", "detalhe");
        First(band)["band"] = "unique";
        var both = Fixture("valid", "detalhe");
        First(both)["expression"] = "endereco";
        var neither = Fixture("valid", "detalhe");
        First(neither)["path"] = null;
        var line = Fixture("valid", "detalhe");
        First(line)["line"] = 0;
        var count = Fixture("valid", "lista");
        count["capabilities"]![0]!["boundaries"]!.AsObject().Remove("unresolved");
        var total = Fixture("valid", "lista");
        total["counts"]!.AsObject().Remove("boundariesReached");
        var cut = Fixture("valid", "detalhe");
        cut["capabilities"]![0]!["detail"]!.AsObject().Remove("boundariesCut");

        foreach (var answer in new[] { kind, band, both, neither, line, count, total, cut })
            Assert.Null(await Ask(Engine(answer)));
    }

    [Fact]
    public async Task Lista_vazia_vem_sempre_com_os_pontos_cegos()
    {
        var map = await Ask(Engine(Fixture("valid", "sem-indice")));

        Assert.NotNull(map);
        Assert.Empty(map.Items);
        Assert.Null(map.GraphRevision);
        Assert.Equal((0, 0), (map.Counts.Candidates, map.Overlap.Files));
        Assert.Contains(map.BlindSpots, spot => spot.Kind == "not_indexed");
        Assert.Contains(map.BlindSpots, spot => spot.Kind == "boundary_readers_only");
    }

    [Theory]
    [InlineData("sem-ponto-cego")]
    [InlineData("estado-aprovado")]
    [InlineData("faixa-fora-do-vocabulario")]
    [InlineData("bordas-no-formato-antigo")]
    [InlineData("borda-como-fato-extraido")]
    [InlineData("borda-sem-caminho-dita-resolvida")]
    public async Task Resposta_que_o_contrato_recusa_nao_vira_lista(string name) =>
        Assert.Null(await Ask(Engine(Fixture("invalid", name))));

    [Theory]
    [InlineData("schema")]
    [InlineData("capabilities")]
    [InlineData("counts")]
    [InlineData("overlap")]
    [InlineData("cut")]
    [InlineData("stale")]
    [InlineData("blindSpots")]
    [InlineData("limitations")]
    [InlineData("graphRevision")]
    public async Task Campo_do_contrato_faltando_recusa_a_resposta_toda(string field)
    {
        var answer = Fixture("valid", "lista");
        answer.Remove(field);

        Assert.Null(await Ask(Engine(answer)));
    }

    [Theory]
    [InlineData("id")]
    [InlineData("state")]
    [InlineData("entryPoint")]
    [InlineData("origin")]
    [InlineData("sharedOrigin")]
    [InlineData("closure")]
    [InlineData("boundaries")]
    [InlineData("tests")]
    [InlineData("detail")]
    public async Task Capacidade_sem_um_campo_recusa_a_resposta_toda(string field)
    {
        var answer = Fixture("valid", "lista");
        answer["capabilities"]![0]!.AsObject().Remove(field);

        Assert.Null(await Ask(Engine(answer)));
    }

    [Fact]
    public async Task Valor_fora_do_vocabulario_fechado_ou_de_outro_schema_recusa_a_resposta_toda()
    {
        var basis = Fixture("valid", "lista");
        basis["capabilities"]![0]!["origin"]!["basis"] = "guess";
        var strength = Fixture("valid", "detalhe");
        strength["capabilities"]![0]!["detail"]!["members"]![1]!["strength"] = "certain";
        var testBand = Fixture("valid", "detalhe");
        testBand["capabilities"]![0]!["detail"]!["tests"]![0]!["band"] = "unique";
        var entryPoint = Fixture("valid", "lista");
        entryPoint["capabilities"]![0]!["entryPoint"]!.AsObject().Remove("file");
        var otherSchema = Fixture("valid", "lista");
        otherSchema["schema"] = "ai.knowledge.capabilities.v2";

        foreach (var answer in new[] { basis, strength, testBand, entryPoint, otherSchema })
            Assert.Null(await Ask(Engine(answer)));
    }

    [Fact]
    public async Task Sem_indice_fora_do_ar_ou_sem_a_resposta_da_operacao_volta_nulo()
    {
        Assert.Null(await Ask(new FakeReachEngine { RawGraph = new JsonObject { ["capabilities"] = Fixture("valid", "lista") }, Indexed = false }));
        Assert.Null(await Ask(new FakeReachEngine { Fails = new HttpRequestException("fora do ar") }));
        Assert.Null(await Ask(new FakeReachEngine { RawGraph = new JsonObject() }));
    }

    [Fact]
    public async Task O_pedido_do_projeto_inteiro_sai_sem_caminhos_com_o_teto_padrao_a_vista()
    {
        var engine = Engine(Fixture("valid", "lista"));

        await Ask(engine);

        var graph = engine.Graph;
        Assert.Equal(["op", "capabilities"], graph.Select(item => item.Key));
        Assert.Equal("capabilities", graph["op"]!.GetValue<string>());
        Assert.Equal(CapabilityLimits.DefaultLimit, graph["capabilities"]!["limit"]!.GetValue<int>());
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("intelligence", "ai.knowledge.search.v1.schema.json"), engine.Requests.Single()));
    }

    [Theory]
    [InlineData("grafo-capacidades")]
    [InlineData("grafo-capacidades-de-uma-pasta")]
    public async Task O_pedido_da_lista_e_o_da_fixture_do_contrato_e_passa_no_schema(string name)
    {
        var fixture = (JsonObject)ContractFiles.ReadFixture(Path.Combine("intelligence", "valid"), $"ai.knowledge.search.v1--{name}.json")!;
        var wanted = fixture["graph"]!.AsObject();
        var engine = Engine(Fixture("valid", "lista"));

        await Ask(engine, wanted["paths"]?.AsArray().Select(node => node!.GetValue<string>()), wanted["capabilities"]?["limit"]?.GetValue<int>() ?? CapabilityLimits.DefaultLimit,
            wanted["root"]?.GetValue<string>());

        var sent = engine.Requests.Single();
        // O cliente sempre escreve o teto no pedido; a fixture da pasta o deixa no padrão do motor, que é o mesmo número.
        wanted["capabilities"] ??= new JsonObject { ["limit"] = CapabilityLimits.DefaultLimit };
        Assert.True(JsonNode.DeepEquals(wanted, sent["graph"]), "O graph do cliente difere do da fixture válida do contrato.");
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("intelligence", "ai.knowledge.search.v1.schema.json"), sent));
    }

    [Fact]
    public async Task O_pedido_de_uma_capacidade_e_o_da_fixture_do_contrato_e_passa_no_schema()
    {
        var fixture = (JsonObject)ContractFiles.ReadFixture(Path.Combine("intelligence", "valid"), "ai.knowledge.search.v1--grafo-capacidade-de-um-ponto-de-entrada.json")!;
        var wanted = fixture["graph"]!.AsObject();
        var engine = Engine(Fixture("valid", "detalhe"));

        await AskOne(engine, wanted["capabilities"]!["entryPoint"]!.GetValue<string>(), wanted["capabilities"]!["maxFiles"]!.GetValue<int>(), wanted["root"]!.GetValue<string>());

        var sent = engine.Requests.Single();
        Assert.True(JsonNode.DeepEquals(wanted, sent["graph"]), "O graph do cliente difere do da fixture válida do contrato.");
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("intelligence", "ai.knowledge.search.v1.schema.json"), sent));
    }

    [Fact]
    public async Task Os_tetos_fora_da_faixa_sao_ajustados()
    {
        var listed = Engine(Fixture("valid", "lista"));
        var one = Engine(Fixture("valid", "detalhe"));

        await Ask(listed, limit: 100_000);
        await AskOne(one, ReportsId(), maxFiles: 0);

        Assert.Equal(CapabilityLimits.MaxLimit, listed.Graph["capabilities"]!["limit"]!.GetValue<int>());
        Assert.Equal(1, one.Graph["capabilities"]!["maxFiles"]!.GetValue<int>());
    }

    [Theory]
    [InlineData("web/src/pages/OrdersPage.tsx")]
    [InlineData("entry_point:#ep:page /")]
    [InlineData("entry_point:web/src/app/routes.tsx#ep:")]
    [InlineData("entry_point:web/src/app/routes.tsx")]
    [InlineData("entry_point:web/src/app/routes.tsx#ep:page /\noutra")]
    public async Task Id_que_nao_e_de_ponto_de_entrada_e_erro_de_quem_chama_e_nada_vai_ao_motor(string id)
    {
        var engine = Engine(Fixture("valid", "detalhe"));

        await Assert.ThrowsAsync<ArgumentException>(() => AskOne(engine, id));

        Assert.Empty(engine.Requests);
    }

    [Fact]
    public async Task Caminho_fora_do_formato_e_erro_de_quem_chama() =>
        await Assert.ThrowsAsync<ArgumentException>(() => Ask(Engine(Fixture("valid", "lista")), ["../fora"]));

    [Fact]
    public void Os_tetos_do_cliente_sao_os_do_schema_do_pedido()
    {
        var options = JsonNode.Parse(File.ReadAllText(ContractFiles.Path_("schemas", "intelligence", "ai.knowledge.search.v1.schema.json")))!
            ["properties"]!["graph"]!["properties"]!["capabilities"]!["properties"]!;

        Assert.Equal(CapabilityLimits.MaxLimit, options["limit"]!["maximum"]!.GetValue<int>());
        Assert.Equal(CapabilityLimits.MaxFiles, options["maxFiles"]!["maximum"]!.GetValue<int>());
        Assert.Equal(CapabilityLimits.MaxIdLength, options["entryPoint"]!["maxLength"]!.GetValue<int>());
    }

    // Nenhuma resposta afirma chance nem quanto da migração está feito: os registros não têm onde guardar isso e as fixtures não trazem.
    [Fact]
    public void Nenhum_registro_da_capacidade_tem_campo_de_probabilidade_nem_percentual()
    {
        Type[] roots = [typeof(CapabilityMap), typeof(CapabilityKnowledge)];
        var seen = new HashSet<Type>();
        var pending = new Queue<Type>(roots);
        var fields = new List<(Type Owner, PropertyInfo Property)>();
        while (pending.TryDequeue(out var type))
        {
            if (!seen.Add(type) || type.Assembly != typeof(CapabilityMap).Assembly) continue;
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                fields.Add((type, property));
                foreach (var inner in Inner(property.PropertyType)) pending.Enqueue(inner);
            }
        }

        Assert.True(fields.Count > 40, "A varredura não achou os registros da capacidade.");
        Assert.DoesNotContain(fields, field => Forbidden().IsMatch(field.Property.Name));
        Assert.DoesNotContain(fields, field => Inner(field.Property.PropertyType).Any(type => type == typeof(double) || type == typeof(float) || type == typeof(decimal)));
    }

    [Theory]
    [InlineData("lista")]
    [InlineData("detalhe")]
    [InlineData("sem-indice")]
    public void Nenhuma_fixture_valida_traz_campo_de_probabilidade_nem_numero_fracionado(string name) =>
        Assert.Empty(Claims(Fixture("valid", name), "$"));

    [Fact]
    public void A_varredura_pega_o_campo_e_o_numero_fracionado()
    {
        Assert.Equal(["$.capabilities[0].migrationPercent"], Claims(Fixture("invalid", "com-percentual-de-migracao"), "$"));
        Assert.Equal(["$.capabilities[0].detail.members[1].probability"], Claims(Fixture("invalid", "com-probabilidade"), "$"));
        Assert.Equal(["$.share"], Claims(new JsonObject { ["share"] = 0.4 }, "$"));
    }

    private static IEnumerable<Type> Inner(Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying) return Inner(underlying);
        if (type.IsArray) return Inner(type.GetElementType()!);
        return type.IsGenericType ? type.GetGenericArguments().SelectMany(Inner) : [type];
    }

    private static List<string> Claims(JsonNode? node, string at) => node switch
    {
        JsonObject found => [.. found.SelectMany(item => (Forbidden().IsMatch(item.Key) ? new[] { $"{at}.{item.Key}" } : []).Concat(Forbidden().IsMatch(item.Key) ? [] : Claims(item.Value, $"{at}.{item.Key}")))],
        JsonArray items => [.. items.SelectMany((item, position) => Claims(item, $"{at}[{position}]"))],
        JsonValue value when value.GetValueKind() == System.Text.Json.JsonValueKind.Number && !value.TryGetValue<long>(out _) => [at],
        _ => []
    };
}
