using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Context;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// Os pontos de entrada que alcançam um arquivo, pelo cliente do mapa. As fixtures do contrato são a resposta de verdade do runtime (o teste do Python as compara com o
// que a operação escreve): o que o cliente lê aqui é o que o Python manda.
public partial class EntryReachClientTests
{
    private const string Project = "p-aaaaaaaaaaaa";
    private const string Button = "web/src/shared/ui/Button.tsx";
    private const string Reports = "web/src/pages/ReportsPage.tsx";
    private const string Orders = "web/src/features/orders/index.ts";
    private const string Routes = "web/src/app/routes.tsx";

    internal static JsonObject Fixture(string kind, string name) =>
        (JsonObject)ContractFiles.ReadFixture(Path.Combine("intelligence", kind), $"ai.knowledge.entryreach.v1--{name}.json")!;

    private static FakeReachEngine Engine(JsonObject answer) => new() { RawGraph = new JsonObject { ["entryReach"] = answer } };

    private static Task<EntryReachMap?> Ask(FakeReachEngine engine, IEnumerable<string>? files = null, int limit = EntryReachLimits.DefaultLimit, string? root = null) =>
        new ProjectStructureMap(engine, "C:/dados").EntryReachAsync(Project, files ?? [Button], CancellationToken.None, limit, root);

    // Nome de campo que afirmaria chance, nota ou quanto da migração está feito.
    [GeneratedRegex("probabil|likel|percent|pct|score|ratio|migrat|progress|coverage", RegexOptions.IgnoreCase)]
    private static partial Regex Forbidden();

    [Fact]
    public async Task Le_a_fixture_do_contrato_o_nucleo_resumido_o_proprio_o_partilhado_cortado_e_quem_so_declara()
    {
        var map = await Ask(Engine(Fixture("valid", "nucleo-proprio-e-partilhado")));

        Assert.NotNull(map);
        Assert.Equal((1, 5, 5), (map.GraphRevision, map.Population, map.CoreAt));
        Assert.Equal(new EntryReachCounts(6, 3, 3, 1, 1), map.Counts);
        Assert.Equal(new CapabilityCut(6, 2), map.Cut);
        var files = map.Files.ToDictionary(file => file.File);

        Assert.Equal((5, ClosureBands.Core, true, 0, new CapabilityCut(5, 2)), (files[Button].ReachedBy, files[Button].Band, files[Button].Summarized, files[Button].EntryPoints.Count, files[Button].Cut));
        Assert.Equal((1, ClosureBands.Exclusive, false), (files[Reports].ReachedBy, files[Reports].Band, files[Reports].Summarized));
        Assert.Equal(new EntryReachHit("capability:entry_point:web/src/app/routes.tsx#ep:page {paths.reports}", 0, ImpactStrength.Strong), Assert.Single(files[Reports].EntryPoints));
        Assert.Equal((3, ClosureBands.Shared, 2, new CapabilityCut(1, 2)), (files[Orders].ReachedBy, files[Orders].Band, files[Orders].EntryPoints.Count, files[Orders].Cut));
        Assert.Equal((5, 0, (string?)null), (files[Routes].Declares, files[Routes].ReachedBy, files[Routes].Band));
        Assert.Equal(MapFileStates.NotIndexed, files["web/src/nao-existe.ts"].State);
        Assert.NotEmpty(map.Limitations);
    }

    [Fact]
    public async Task Cada_ponto_de_entrada_listado_vem_com_a_capacidade_candidata_dele_sem_o_detalhe_do_fecho()
    {
        var map = await Ask(Engine(Fixture("valid", "nucleo-proprio-e-partilhado")));

        var cited = map!.Files.SelectMany(file => file.EntryPoints.Select(hit => hit.Capability)).ToHashSet();
        Assert.Equal(cited, map.Capabilities.Select(item => item.Id).ToHashSet());
        Assert.All(map.Capabilities, item => Assert.Equal((CapabilityStates.Candidate, (CapabilityDetail?)null, "capability:" + item.EntryPoint.Id), (item.State, item.Detail, item.Id)));
        var reports = map.Capabilities.Single(item => item.Origin.File == Reports);
        Assert.Equal((Routes, EntryPointKinds.Page, CapabilityOriginBasis.Module), (reports.EntryPoint.File, reports.EntryPoint.Kind, reports.Origin.Basis));
    }

    [Fact]
    public async Task Nucleo_comum_que_cabe_no_teto_vem_listado_e_continua_dito_como_nucleo()
    {
        var map = await Ask(Engine(Fixture("valid", "nucleo-dentro-do-teto")));

        var button = Assert.Single(map!.Files);
        Assert.Equal((ClosureBands.Core, false, 5, 5, 0), (button.Band, button.Summarized, button.ReachedBy, button.EntryPoints.Count, button.Cut.Omitted));
        Assert.Contains(map.BlindSpots, spot => spot.Kind == "common_core");
    }

    [Fact]
    public async Task O_ponto_cego_do_fecho_por_arquivo_e_o_do_indice_de_pasta_vem_em_toda_resposta()
    {
        foreach (var name in new[] { "nucleo-proprio-e-partilhado", "nucleo-dentro-do-teto" })
        {
            var map = await Ask(Engine(Fixture("valid", name)));

            Assert.Contains(map!.BlindSpots, spot => spot.Kind == "file_closure");
            Assert.Contains(map.BlindSpots, spot => spot.Kind == "reexport_inflation");
        }
        var mixed = await Ask(Engine(Fixture("valid", "nucleo-proprio-e-partilhado")));
        Assert.Contains(mixed!.BlindSpots, spot => spot.Kind == "common_core");
        Assert.Contains(mixed.BlindSpots, spot => spot.Kind == "unreached_files");
    }

    [Fact]
    public async Task Sem_indice_a_resposta_diz_que_nada_foi_lido_e_nao_que_ninguem_alcanca()
    {
        var map = await Ask(Engine(Fixture("valid", "sem-indice")));

        Assert.NotNull(map);
        Assert.Equal((null, 0), (map.GraphRevision, map.Population));
        Assert.Equal(MapFileStates.NotIndexed, Assert.Single(map.Files).State);
        Assert.Contains(map.BlindSpots, spot => spot.Kind == BlindSpotKinds.NotIndexed);
    }

    [Theory]
    [InlineData("sem-ponto-cego")]
    [InlineData("capacidade-aprovada")]
    [InlineData("capacidade-com-detalhe")]
    [InlineData("faixa-fora-do-vocabulario")]
    [InlineData("resumido-com-lista")]
    [InlineData("alcancado-sem-faixa")]
    public async Task Resposta_que_o_contrato_recusa_nao_vira_resposta(string name) =>
        Assert.Null(await Ask(Engine(Fixture("invalid", name))));

    [Theory]
    [InlineData("schema")]
    [InlineData("graphRevision")]
    [InlineData("population")]
    [InlineData("coreAt")]
    [InlineData("files")]
    [InlineData("capabilities")]
    [InlineData("counts")]
    [InlineData("cut")]
    [InlineData("blindSpots")]
    [InlineData("stale")]
    [InlineData("limitations")]
    public async Task Campo_do_contrato_faltando_recusa_a_resposta_toda(string field)
    {
        var answer = Fixture("valid", "nucleo-proprio-e-partilhado");
        answer.Remove(field);

        Assert.Null(await Ask(Engine(answer)));
    }

    [Theory]
    [InlineData("file")]
    [InlineData("state")]
    [InlineData("declares")]
    [InlineData("reachedBy")]
    [InlineData("band")]
    [InlineData("summarized")]
    [InlineData("entryPoints")]
    [InlineData("cut")]
    public async Task Arquivo_sem_um_campo_recusa_a_resposta_toda(string field)
    {
        var answer = Fixture("valid", "nucleo-proprio-e-partilhado");
        answer["files"]![1]!.AsObject().Remove(field);

        Assert.Null(await Ask(Engine(answer)));
    }

    [Fact]
    public async Task Resposta_que_se_contradiz_ou_sai_do_vocabulario_e_recusada_inteira()
    {
        var strength = Fixture("valid", "nucleo-proprio-e-partilhado");
        strength["files"]![1]!["entryPoints"]![0]!["strength"] = "certain";
        var state = Fixture("valid", "nucleo-proprio-e-partilhado");
        state["files"]![0]!["state"] = "guessed";
        var unknownCapability = Fixture("valid", "nucleo-proprio-e-partilhado");
        unknownCapability["files"]![1]!["entryPoints"]![0]!["capability"] = "capability:entry_point:outro";
        var count = Fixture("valid", "nucleo-proprio-e-partilhado");
        count["files"]![2]!["reachedBy"] = 9;
        var bandWithoutReach = Fixture("valid", "nucleo-proprio-e-partilhado");
        bandWithoutReach["files"]![3]!["band"] = "shared";
        var otherSchema = Fixture("valid", "nucleo-proprio-e-partilhado");
        otherSchema["schema"] = "ai.knowledge.entryreach.v2";

        foreach (var answer in new[] { strength, state, unknownCapability, count, bandWithoutReach, otherSchema })
            Assert.Null(await Ask(Engine(answer)));
    }

    [Fact]
    public async Task Sem_indice_no_motor_fora_do_ar_ou_sem_a_resposta_da_operacao_volta_nulo()
    {
        Assert.Null(await Ask(new FakeReachEngine { RawGraph = new JsonObject { ["entryReach"] = Fixture("valid", "nucleo-dentro-do-teto") }, Indexed = false }));
        Assert.Null(await Ask(new FakeReachEngine { Fails = new HttpRequestException("fora do ar") }));
        Assert.Null(await Ask(new FakeReachEngine { RawGraph = new JsonObject() }));
    }

    [Fact]
    public async Task O_pedido_leva_os_arquivos_o_teto_e_a_pasta_do_projeto()
    {
        var engine = Engine(Fixture("valid", "nucleo-dentro-do-teto"));

        await Ask(engine, [Button, Reports, Button], limit: 500, root: "C:/projeto");

        var graph = engine.Graph;
        Assert.Equal("entryReach", graph["op"]!.GetValue<string>());
        Assert.Equal([Button, Reports], graph["paths"]!.AsArray().Select(item => item!.GetValue<string>()));
        Assert.Equal(EntryReachLimits.MaxLimit, graph["entryReach"]!["limit"]!.GetValue<int>());
        Assert.Equal("C:/projeto", graph["root"]!.GetValue<string>());
    }

    [Fact]
    public async Task Sem_arquivo_nao_pergunta_e_caminho_fora_do_formato_e_erro_de_quem_chama()
    {
        var engine = Engine(Fixture("valid", "nucleo-dentro-do-teto"));

        Assert.Null(await Ask(engine, []));
        Assert.Empty(engine.Requests);
        await Assert.ThrowsAsync<ArgumentException>(() => Ask(engine, ["../fora.ts"]));
    }

    [Fact]
    public void Nenhum_registro_do_alcance_por_ponto_de_entrada_tem_campo_de_probabilidade_nota_ou_percentual()
    {
        var pending = new Queue<Type>([typeof(EntryReachMap), typeof(ImpactEntryPoints)]);
        var seen = new HashSet<Type>();
        var fields = new List<PropertyInfo>();
        while (pending.TryDequeue(out var type))
        {
            if (!seen.Add(type) || type.Assembly != typeof(EntryReachMap).Assembly) continue;
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                fields.Add(property);
                foreach (var inner in Inner(property.PropertyType)) pending.Enqueue(inner);
            }
        }

        Assert.True(fields.Count > 40, "A varredura não achou os registros do alcance.");
        Assert.DoesNotContain(fields, field => Forbidden().IsMatch(field.Name));
        Assert.DoesNotContain(fields, field => Inner(field.PropertyType).Any(type => type == typeof(double) || type == typeof(float) || type == typeof(decimal)));
    }

    // O leitor é tipado: o campo a mais que o contrato recusa (uma probabilidade, um percentual de migração) não tem para onde ir e não chega a quem lê.
    [Theory]
    [InlineData("com-probabilidade")]
    [InlineData("com-percentual-de-migracao")]
    public void A_fixture_que_o_contrato_recusa_por_afirmar_chance_ou_percentual_tem_o_campo_que_a_varredura_pega(string name) =>
        Assert.NotEmpty(Claims(Fixture("invalid", name), "$"));

    [Theory]
    [InlineData("nucleo-proprio-e-partilhado")]
    [InlineData("nucleo-dentro-do-teto")]
    [InlineData("sem-indice")]
    public void Nenhuma_fixture_valida_traz_campo_de_probabilidade_nem_numero_fracionado(string name) =>
        Assert.Empty(Claims(Fixture("valid", name), "$"));

    private static IEnumerable<Type> Inner(Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying) return Inner(underlying);
        if (type.IsArray) return Inner(type.GetElementType()!);
        return type.IsGenericType ? type.GetGenericArguments().SelectMany(Inner) : [type];
    }

    internal static List<string> Claims(JsonNode? node, string at) => node switch
    {
        JsonObject found => [.. found.SelectMany(item => Forbidden().IsMatch(item.Key) ? [$"{at}.{item.Key}"] : Claims(item.Value, $"{at}.{item.Key}"))],
        JsonArray items => [.. items.SelectMany((item, position) => Claims(item, $"{at}[{position}]"))],
        JsonValue value when value.GetValueKind() == System.Text.Json.JsonValueKind.Number && !value.TryGetValue<long>(out _) => [at],
        _ => []
    };
}
