using Mariliz.Application.Context;
using Mariliz.Application.Quality;
using Mariliz.Application.Tests.Support;
using static Mariliz.Application.Tests.Support.ReviewImpacts;

namespace Mariliz.Application.Tests;

// O juiz de dependências puro, sobre um impacto fornecido: nunca reprova, diz distância e força, e com só dependentes diretos fortes fala como falava.
public class DependencyImpactJudgeTests
{
    private static MapDependents Direct(bool cut, params (string Path, string Kind)[] items) =>
        new([.. items.Select(item => new MapNeighbor(item.Path, item.Kind, "in"))], cut);

    public static TheoryData<string> LegacyCases() => new()
    {
        "vazio", "um-dependente", "so-teste", "na-propria-alteracao", "muitos-de-dois-arquivos", "corte-sem-itens", "corte-com-itens", "arquivo-de-fora-do-diff", "dois-arquivos-um-dependente"
    };

    private static (string[] Changed, Dictionary<string, MapDependents> Map, HashSet<string> InChange) Case(string name) => name switch
    {
        "vazio" => (["a.cs"], new() { ["a.cs"] = Direct(false) }, ["a.cs"]),
        "um-dependente" => (["a.cs"], new() { ["a.cs"] = Direct(false, ("b.cs", "imports")) }, ["a.cs"]),
        "so-teste" => (["a.cs"], new() { ["a.cs"] = Direct(false, ("a.test.cs", "tests")) }, ["a.cs"]),
        "na-propria-alteracao" => (["a.cs", "b.cs"], new() { ["a.cs"] = Direct(false, ("b.cs", "uses")), ["b.cs"] = Direct(false) }, ["a.cs", "b.cs"]),
        "muitos-de-dois-arquivos" => (["a.cs", "b.cs"], new()
        {
            ["a.cs"] = Direct(false, ("x1.cs", "uses"), ("x2.cs", "imports"), ("x3.cs", "uses")),
            ["b.cs"] = Direct(false, ("x4.cs", "uses"), ("x5.cs", "tests"))
        }, ["a.cs", "b.cs"]),
        "corte-sem-itens" => (["a.cs"], new() { ["a.cs"] = Direct(true) }, ["a.cs"]),
        "corte-com-itens" => (["a.cs"], new() { ["a.cs"] = Direct(true, ("b.cs", "uses")) }, ["a.cs"]),
        "arquivo-de-fora-do-diff" => (["a.cs"], new() { ["a.cs"] = Direct(false, ("b.cs", "uses")), ["z.cs"] = Direct(true, ("y.cs", "uses")) }, ["a.cs"]),
        _ => (["a.cs", "b.cs"], new() { ["a.cs"] = Direct(false, ("c.cs", "uses")), ["b.cs"] = Direct(false, ("c.cs", "uses")) }, ["a.cs", "b.cs"])
    };

    [Theory]
    [MemberData(nameof(LegacyCases))]
    public void Com_so_dependentes_diretos_fortes_o_veredito_e_o_motivo_sao_os_de_sempre_e_o_fato_dos_testes_vem_depois(string name)
    {
        var (changed, map, inChange) = Case(name);

        var before = LegacyDependencyJudge.Judge(changed, map, inChange);
        var after = DependencyImpact.Judge(LegacyDependencyJudge.AsImpact(changed, map), changed, inChange);

        // A 6.9 acrescenta ao fim do motivo o fato dos testes e um critério: o que já era dito continua dito, palavra por palavra, e o veredito é o mesmo.
        Assert.Equal((before.Verdict, before.Deterministic), (after.Verdict, after.Deterministic));
        Assert.StartsWith(before.Reason, after.Reason, StringComparison.Ordinal);
        Assert.Equal(before.Criteria, after.Criteria.Take(before.Criteria.Count));
    }

    [Fact]
    public void Dependente_so_indireto_fora_da_alteracao_pede_conferencia_com_a_distancia_e_a_forca()
    {
        var impact = Report(["a.cs"], [Dependent("c.cs", "a.cs", 2, ImpactStrength.Probable, via: "b.cs")]);

        var judge = DependencyImpact.Judge(impact, ["a.cs"], new HashSet<string> { "a.cs", "b.cs" });

        Assert.Equal(ReviewVerdicts.ApprovedWithWarnings, judge.Verdict);
        Assert.Contains("1 arquivo(s) fora da alteração dependem de 1 arquivo(s) alterado(s) (c.cs)", judge.Reason, StringComparison.Ordinal);
        Assert.Contains("Por distância e força: 1 a 2 saltos (1 probable).", judge.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Dependente_direto_provavel_ou_possivel_tambem_diz_a_forca_e_continua_sendo_so_um_aviso()
    {
        var impact = Report(["a.cs"], [Dependent("b.cs", "a.cs", strength: ImpactStrength.Possible), Dependent("c.cs", "a.cs", strength: ImpactStrength.Probable)]);

        var judge = DependencyImpact.Judge(impact, ["a.cs"], new HashSet<string> { "a.cs" });

        Assert.Equal(ReviewVerdicts.ApprovedWithWarnings, judge.Verdict);
        Assert.Contains("(c.cs, b.cs)", judge.Reason, StringComparison.Ordinal);
        Assert.Contains("2 a 1 salto (1 probable, 1 possible)", judge.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Teste_e_arquivo_da_propria_alteracao_nao_contam_em_nenhuma_distancia()
    {
        var impact = Report(["a.cs"],
        [
            Dependent("a.test.cs", "a.cs", kind: MapKinds.Tests),
            Dependent("b.cs", "a.cs"),
            Dependent("c.cs", "a.cs", 2, via: "b.cs"),
            Dependent("c.test.cs", "a.cs", 2, kind: MapKinds.Tests, via: "b.cs")
        ]);

        var judge = DependencyImpact.Judge(impact, ["a.cs"], new HashSet<string> { "a.cs", "b.cs", "c.cs" });

        Assert.Equal(ReviewVerdicts.Approved, judge.Verdict);
    }

    [Fact]
    public void Os_tres_citados_sao_os_mais_perto_e_os_mais_firmes_e_o_resto_vira_contagem()
    {
        var impact = Report(["a.cs"],
        [
            Dependent("z-longe.cs", "a.cs", 2, via: "m.cs"),
            Dependent("y-fraco.cs", "a.cs", strength: ImpactStrength.Possible),
            Dependent("x-forte.cs", "a.cs"),
            Dependent("w-provavel.cs", "a.cs", strength: ImpactStrength.Probable),
            Dependent("v-longe-fraco.cs", "a.cs", 2, ImpactStrength.Possible, via: "m.cs")
        ]);

        var judge = DependencyImpact.Judge(impact, ["a.cs"], new HashSet<string> { "a.cs" });

        Assert.Contains("(x-forte.cs, w-provavel.cs, y-fraco.cs e mais 2)", judge.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void O_corte_dos_tetos_do_motor_e_dito_como_corte_do_mapa_e_o_do_indice_como_corte_do_indice()
    {
        var travel = Report(["a.cs"], [Dependent("b.cs", "a.cs")], new ReachCut([new ReachDepthCut(1, 30)], 0, 30));
        var index = Report(["a.cs"], [Dependent("b.cs", "a.cs")], spots: [Spot(BlindSpotKinds.DependentsCut, "mais", "a.cs")]);

        var fromTravel = DependencyImpact.Judge(travel, ["a.cs"], new HashSet<string> { "a.cs" });
        var fromIndex = DependencyImpact.Judge(index, ["a.cs"], new HashSet<string> { "a.cs" });

        Assert.Contains("; o mapa cortou a lista de algum deles", fromTravel.Reason, StringComparison.Ordinal);
        Assert.Contains("; o índice cortou a lista de algum deles", fromIndex.Reason, StringComparison.Ordinal);
        Assert.Contains("O mapa tem dependentes demais", DependencyImpact.Judge(Report(["a.cs"], [], new ReachCut([], 5, 5)), ["a.cs"], new HashSet<string> { "a.cs" }).Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Nenhuma_forma_de_impacto_reprova_nem_deixa_de_ser_deterministica()
    {
        foreach (var distance in new[] { 1, 2, 3 })
        foreach (var strength in ImpactStrength.All)
        foreach (var cut in new[] { new ReachCut([], 0, 0), new ReachCut([new ReachDepthCut(1, 9)], 0, 9) })
        foreach (var inside in new[] { true, false })
        {
            var item = Dependent("b.cs", "a.cs", distance, strength, via: distance > 1 ? Enumerable.Range(0, distance - 1).Select(n => $"m{n}.cs").ToArray() : []);
            var judge = DependencyImpact.Judge(Report(["a.cs"], [item], cut), ["a.cs"], inside ? new HashSet<string> { "a.cs", "b.cs" } : new HashSet<string> { "a.cs" });

            Assert.Contains(judge.Verdict, new[] { ReviewVerdicts.Approved, ReviewVerdicts.ApprovedWithWarnings });
            Assert.True(judge.Deterministic);
            Assert.Empty(judge.FindingIds);
        }
    }

    [Fact]
    public void Os_pontos_cegos_o_corte_o_velho_e_o_retido_saem_como_ressalvas_mesmo_sem_dependente()
    {
        var impact = Report(["a.cs"], [], new ReachCut([new ReachDepthCut(1, 4)], 0, 4),
            [Spot(BlindSpotKinds.Reflection, "reflexao", "csharp"), Spot(BlindSpotKinds.StaleMap, "velho", "a.cs"), Spot(BlindSpotKinds.StaleMap, "velho", "b.cs")], ["a.cs", "b.cs"], withheld: 2);

        var notes = DependencyImpact.Limitations(impact);

        Assert.StartsWith("O juiz de dependências lê o mapa do que foi indexado", notes[0], StringComparison.Ordinal);
        Assert.Contains(notes, text => text == "Pontos cegos do mapa neste diff: behavior, reflection (csharp), stale_map (2 arquivo(s)).");
        Assert.Contains(notes, text => text.Contains("viu 4 arquivo(s) a mais", StringComparison.Ordinal));
        Assert.Contains(notes, text => text.StartsWith("2 arquivo(s) do caminho mudaram depois da indexação", StringComparison.Ordinal));
        Assert.Contains(notes, text => text.StartsWith("2 arquivo(s) ligados pelo mapa não são citados", StringComparison.Ordinal));
        Assert.DoesNotContain(notes, text => text.Contains("approximation", StringComparison.Ordinal));
    }

    [Fact]
    public void Os_motivos_de_nao_rodar_sao_um_conjunto_fechado_de_tres_e_a_revisao_de_commit_nao_e_um_deles()
    {
        Assert.All(DependencyImpact.NotRunReasonsAll, reason => Assert.Equal(ReviewVerdicts.NotRun, DependencyImpact.NotRun(reason).Verdict));
        Assert.Equal(3, DependencyImpact.NotRunReasonsAll.Distinct().Count());
    }
}
