using System.Text.Json.Nodes;
using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Context;
using Mariliz.Application.Registry;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// As regras de negócio aprovadas juntadas ao fecho de uma capacidade. O fecho é o da fixture de detalhe do contrato (a tela de relatórios do corpus):
// a página e a tabela de relatórios são exclusivas dela, a pasta de pedidos e o formatador são partilhados e o botão é do núcleo comum.
public class CapabilityKnowledgeServiceTests
{
    private const string Project = "p-aaaaaaaaaaaa";
    private static readonly DateTimeOffset Day = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    private static JsonObject Detail() => CapabilitiesClientTests.Fixture("valid", "detalhe");

    private static string ReportsId() => Detail()["capabilities"]![0]!["entryPoint"]!["id"]!.GetValue<string>();

    private static KnowledgeEntry Entry(string id, string kind, string state, int day, params string[] anchors) => new(
        id, Project, kind, $"Regra {id}", "Texto da regra.", state, ContextClassifications.Approved, [.. anchors.Select(path => new KnowledgeAnchor(path, null))],
        null, null, [], new KnowledgeOrigin("person", null, null), Day, Day, state == KnowledgeStates.Candidate ? null : Day.AddDays(day), null, false);

    private static KnowledgeEntry Rule(string id, int day, params string[] anchors) => Entry(id, KnowledgeKinds.BusinessRule, KnowledgeStates.Valid, day, anchors);

    private static Task<CapabilityKnowledge?> Read(FakeReachEngine engine, IKnowledgeStore registry, string? root = null) =>
        new CapabilityKnowledgeService(new ProjectStructureMap(engine, "C:/dados"), registry).ReadAsync(Project, ReportsId(), CancellationToken.None, root);

    [Fact]
    public async Task Junta_so_as_regras_de_negocio_aprovadas_que_ancoram_no_fecho()
    {
        var registry = new MemoryKnowledge(
            Rule("kn-tabela", 1, "web/src/features/reports/ReportTable.tsx"),
            Rule("kn-pedidos", 2, "web/src/features/orders"),
            Rule("kn-botao", 3, "web/src/shared/ui/Button.tsx"),
            Rule("kn-fora", 4, "web/src/pages/HomePage.tsx"),
            Entry("kn-candidata", KnowledgeKinds.BusinessRule, KnowledgeStates.Candidate, 5, "web/src/pages/ReportsPage.tsx"),
            Entry("kn-invalidada", KnowledgeKinds.BusinessRule, KnowledgeStates.Invalidated, 6, "web/src/pages/ReportsPage.tsx"),
            Entry("kn-superada", KnowledgeKinds.BusinessRule, KnowledgeStates.Superseded, 7, "web/src/pages/ReportsPage.tsx"),
            Entry("kn-padrao", KnowledgeKinds.Pattern, KnowledgeStates.Valid, 8, "web/src/pages/ReportsPage.tsx"));

        var found = await Read(CapabilitiesClientTests.Engine(Detail()), registry);

        Assert.NotNull(found);
        Assert.Equal(1, found.GraphRevision);
        Assert.Equal("/relatorios", found.Capability!.EntryPoint.Path);
        // A capacidade continua candidata: a regra é que foi aprovada.
        Assert.Equal(CapabilityStates.Candidate, found.Capability.State);
        Assert.Equal(["kn-tabela", "kn-pedidos", "kn-botao"], found.Rules.Select(rule => rule.Id));
        Assert.Equal([ClosureBands.Exclusive, ClosureBands.Shared, ClosureBands.Core], found.Rules.Select(rule => rule.Band));
        Assert.Equal(new CapabilityCut(0, CapabilityKnowledgeService.MaxRules), found.RulesCut);
        Assert.Equal(0, registry.Saves);
    }

    [Fact]
    public async Task Cada_regra_traz_as_ancoras_que_tocam_o_fecho_com_os_arquivos_e_a_faixa()
    {
        var registry = new MemoryKnowledge(
            Rule("kn-pedidos", 1, "web/src/features/orders"),
            Rule("kn-duas", 2, "web/src/shared/format.ts", "web/src/pages/HomePage.tsx", "web/src/features/reports"));

        var found = await Read(CapabilitiesClientTests.Engine(Detail()), registry);

        var folder = Assert.Single(found!.Rules.Single(rule => rule.Id == "kn-pedidos").Anchors);
        Assert.Equal(("web/src/features/orders", 3, ClosureBands.Shared), (folder.Path, folder.Files, folder.Band));
        Assert.Equal(
            ["web/src/features/orders/index.ts", "web/src/features/orders/OrderList.tsx", "web/src/features/orders/OrderSummary.tsx"], folder.Sample);
        var two = found.Rules.Single(rule => rule.Id == "kn-duas");
        // A âncora fora do fecho não entra; a regra vale pela faixa mais própria entre as que tocam.
        Assert.Equal(["web/src/shared/format.ts", "web/src/features/reports"], two.Anchors.Select(anchor => anchor.Path));
        Assert.Equal([ClosureBands.Shared, ClosureBands.Exclusive], two.Anchors.Select(anchor => anchor.Band));
        Assert.Equal((ClosureBands.Exclusive, "Regra kn-duas", Day.AddDays(2)), (two.Band, two.Title, two.DecidedAt));
        Assert.Equal(["kn-duas", "kn-pedidos"], found.Rules.Select(rule => rule.Id));
    }

    [Fact]
    public async Task Lista_vazia_de_regras_nunca_vem_sem_o_ponto_cego_e_os_do_mapa_continuam()
    {
        var found = await Read(CapabilitiesClientTests.Engine(Detail()), new MemoryKnowledge());

        Assert.Empty(found!.Rules);
        Assert.Contains(found.BlindSpots, spot => spot.Kind == CapabilityKnowledgeService.ApprovedRulesOnly);
        Assert.Contains(found.BlindSpots, spot => spot.Kind == "boundaries_not_read");
        Assert.Contains(found.BlindSpots, spot => spot.Kind == "file_closure");
        Assert.DoesNotContain(found.BlindSpots, spot => spot.Kind is CapabilityKnowledgeService.ClosureIncomplete or CapabilityKnowledgeService.RulesUnavailable);
        Assert.False(found.Stale.Checked);
    }

    [Fact]
    public async Task Pede_ao_mapa_o_fecho_inteiro_daquele_ponto_de_entrada()
    {
        var engine = CapabilitiesClientTests.Engine(Detail());

        await Read(engine, new MemoryKnowledge(), "C:/projetos/loja");

        var graph = engine.Graph;
        Assert.Equal(("capabilities", "C:/projetos/loja"), (graph["op"]!.GetValue<string>(), graph["root"]!.GetValue<string>()));
        Assert.Equal((ReportsId(), CapabilityLimits.MaxFiles), (graph["capabilities"]!["entryPoint"]!.GetValue<string>(), graph["capabilities"]!["maxFiles"]!.GetValue<int>()));
    }

    [Fact]
    public async Task Fecho_que_nao_veio_inteiro_e_dito_porque_regra_ancorada_no_que_faltou_nao_aparece()
    {
        var answer = Detail();
        answer["capabilities"]![0]!["closure"]!["cut"]!["omitted"] = 7;

        var found = await Read(CapabilitiesClientTests.Engine(answer), new MemoryKnowledge());

        var spot = found!.BlindSpots.Single(item => item.Kind == CapabilityKnowledgeService.ClosureIncomplete);
        Assert.Equal("web/src/pages/ReportsPage.tsx", spot.Where);
        Assert.Contains("7 arquivo(s)", spot.Detail);
    }

    [Fact]
    public async Task Registro_que_nao_abre_nao_derruba_a_capacidade_e_e_dito()
    {
        var found = await Read(CapabilitiesClientTests.Engine(Detail()), new BrokenKnowledge());

        Assert.NotNull(found!.Capability);
        Assert.Empty(found.Rules);
        Assert.Contains(found.BlindSpots, spot => spot.Kind == CapabilityKnowledgeService.RulesUnavailable);
    }

    [Fact]
    public async Task Ponto_de_entrada_que_o_indice_nao_tem_volta_sem_capacidade_com_o_ponto_cego_do_mapa()
    {
        var answer = CapabilitiesClientTests.Fixture("valid", "lista");
        answer["capabilities"] = new JsonArray();
        answer["blindSpots"]!.AsArray().Add(new JsonObject { ["kind"] = "entry_point_not_found", ["detail"] = "O índice não tem capacidade para este ponto de entrada.", ["where"] = ReportsId() });
        var registry = new MemoryKnowledge(Rule("kn-tabela", 1, "web/src/features/reports/ReportTable.tsx"));

        var found = await Read(CapabilitiesClientTests.Engine(answer), registry);

        Assert.NotNull(found);
        Assert.Null(found.Capability);
        Assert.Empty(found.Rules);
        Assert.Contains(found.BlindSpots, spot => spot.Kind == "entry_point_not_found");
        Assert.Equal(0, registry.Lists);
    }

    [Fact]
    public async Task Sem_mapa_volta_nulo_e_nao_le_o_registro()
    {
        var registry = new MemoryKnowledge();

        Assert.Null(await Read(new FakeReachEngine { Fails = new HttpRequestException("fora do ar") }, registry));
        Assert.Null(await Read(new FakeReachEngine { RawGraph = new JsonObject { ["capabilities"] = Detail() }, Indexed = false }, registry));
        Assert.Equal(0, registry.Lists);
    }

    [Fact]
    public async Task O_teto_de_regras_corta_dizendo_quanto()
    {
        var rules = Enumerable.Range(0, CapabilityKnowledgeService.MaxRules + 3).Select(at => Rule($"kn-{at:d4}", at, "web/src/shared/format.ts")).ToArray();

        var found = await Read(CapabilitiesClientTests.Engine(Detail()), new MemoryKnowledge(rules));

        Assert.Equal(CapabilityKnowledgeService.MaxRules, found!.Rules.Count);
        Assert.Equal(new CapabilityCut(3, CapabilityKnowledgeService.MaxRules), found.RulesCut);
        // Na mesma faixa, a decidida por último vem primeiro.
        Assert.Equal($"kn-{CapabilityKnowledgeService.MaxRules + 2:d4}", found.Rules[0].Id);
    }

    private sealed class MemoryKnowledge(params KnowledgeEntry[] entries) : IKnowledgeStore
    {
        public int Lists { get; private set; }
        public int Saves { get; private set; }

        public IReadOnlyList<KnowledgeEntry> List(string projectId)
        {
            Lists++;
            return [.. entries.Where(entry => entry.ProjectId == projectId)];
        }

        public KnowledgeEntry? Get(string projectId, string entryId) => entries.FirstOrDefault(entry => entry.ProjectId == projectId && entry.Id == entryId);

        public void Save(KnowledgeEntry entry) => Saves++;
    }

    private sealed class BrokenKnowledge : IKnowledgeStore
    {
        public IReadOnlyList<KnowledgeEntry> List(string projectId) => throw new IOException("falhou");
        public KnowledgeEntry? Get(string projectId, string entryId) => throw new IOException("falhou");
        public void Save(KnowledgeEntry entry) => throw new IOException("falhou");
    }
}
