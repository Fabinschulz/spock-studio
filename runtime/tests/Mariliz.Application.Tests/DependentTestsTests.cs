using Mariliz.Application.Context;
using Mariliz.Application.Quality;
using Mariliz.Application.Tests.Support;
using static Mariliz.Application.Tests.Support.ReviewImpacts;

namespace Mariliz.Application.Tests;

// "Dependente sem teste direto" é fato do mapa (6.9, DD-PBI-13): a mesma regra para o juiz, o resumo gravado e o risco residual, e nunca muda o veredito.
public class DependentTestsTests
{
    private static HashSet<string> Change(params string[] paths) => new(paths, StringComparer.Ordinal);

    private static DependentTest State(ImpactReport impact, IReadOnlySet<string> inChange, string path) =>
        DependentTests.Classify(impact, DependentTests.Outside(impact, inChange)).Single(item => item.Dependent.Path == path);

    [Fact]
    public void O_teste_ligado_ao_dependente_um_salto_alem_dele_e_o_teste_direto_dele()
    {
        var impact = Report(["a.cs"],
        [
            Dependent("b.cs", "a.cs"),
            Dependent("b.test.cs", "a.cs", 2, kind: MapKinds.Tests, via: "b.cs"),
            Dependent("c.cs", "a.cs")
        ]);

        Assert.Equal(DependentTestStates.Direct, State(impact, Change("a.cs"), "b.cs").State);
        Assert.Equal(DependentTestStates.None, State(impact, Change("a.cs"), "c.cs").State);
    }

    [Fact]
    public void Teste_do_proprio_arquivo_alterado_nao_e_teste_do_dependente()
    {
        var impact = Report(["a.cs"], [Dependent("a.test.cs", "a.cs", kind: MapKinds.Tests), Dependent("b.cs", "a.cs")]);

        Assert.Equal(DependentTestStates.None, State(impact, Change("a.cs"), "b.cs").State);
    }

    [Fact]
    public void No_ultimo_salto_a_travessia_nao_chega_ao_teste_e_o_estado_e_nao_verificavel()
    {
        var impact = Report(["a.cs"], [Dependent("b.cs", "a.cs"), Dependent("c.cs", "a.cs", 2, via: "b.cs")], depth: 2);

        Assert.Equal(DependentTestStates.None, State(impact, Change("a.cs"), "b.cs").State);
        Assert.Equal(DependentTestStates.NotVerifiable, State(impact, Change("a.cs"), "c.cs").State);
    }

    [Fact]
    public void Dependente_dentro_da_alteracao_e_teste_nao_entram_na_lista()
    {
        var impact = Report(["a.cs"], [Dependent("b.cs", "a.cs"), Dependent("c.cs", "a.cs"), Dependent("c.test.cs", "a.cs", 2, kind: MapKinds.Tests, via: "c.cs")]);

        var outside = DependentTests.Outside(impact, Change("a.cs", "b.cs"));

        Assert.Equal(["c.cs"], outside.Select(item => item.Path));
    }

    [Fact]
    public void A_lista_vem_do_mais_perto_e_firme_ao_mais_longe_e_fraco_e_um_arquivo_conta_uma_vez()
    {
        var impact = Report(["a.cs", "z.cs"],
        [
            Dependent("long.cs", "a.cs", 2, via: "mid.cs"),
            Dependent("weak.cs", "a.cs", strength: ImpactStrength.Possible),
            Dependent("strong.cs", "a.cs"),
            Dependent("strong.cs", "z.cs")
        ]);

        var states = DependentTests.Classify(impact, DependentTests.Outside(impact, Change("a.cs", "z.cs")));

        Assert.Equal(["strong.cs", "weak.cs", "long.cs"], states.Select(item => item.Dependent.Path));
    }

    [Fact]
    public void O_resumo_traz_so_os_primeiros_e_conta_todos_os_sem_teste()
    {
        var items = Enumerable.Range(0, ReviewImpactSummary.MaxDependents + 5).Select(n => Dependent($"d{n:00}.cs", "a.cs")).ToList();
        var summary = ReviewImpactSummary.Of(Report(["a.cs"], items), Change("a.cs"));

        Assert.Equal(ReviewImpactSummary.MaxDependents, summary.Dependents.Count);
        Assert.Equal(ReviewImpactSummary.MaxDependents + 5, summary.Total);
        Assert.Equal(ReviewImpactSummary.MaxDependents + 5, summary.WithoutTest);
        Assert.Equal(ReviewImpactSummary.MaxWithoutTest, summary.WithoutTestPaths.Count);
    }

    [Fact]
    public void O_resumo_nao_lido_diz_o_motivo_e_nunca_vem_sem_ponto_cego()
    {
        var summary = ReviewImpactSummary.NotRead(ReviewImpactStates.Unavailable, DependencyImpact.NotRunReasons.MapUnavailable, 4);

        Assert.Equal((ReviewImpactStates.Unavailable, 4, 0), (summary.State, summary.Seeds, summary.Total));
        Assert.Equal(BlindSpotKinds.NotIndexed, Assert.Single(summary.BlindSpots).Kind);
        Assert.Equal(DependencyImpact.NotRunReasons.MapUnavailable, summary.Reason);
    }

    [Fact]
    public void O_texto_do_juiz_diz_quem_nao_tem_teste_o_que_nao_deu_para_conferir_e_o_corte()
    {
        var impact = Report(["a.cs"],
        [
            Dependent("b.cs", "a.cs"),
            Dependent("b.test.cs", "a.cs", 2, kind: MapKinds.Tests, via: "b.cs"),
            Dependent("c.cs", "a.cs"),
            Dependent("d.cs", "a.cs", 2, via: "c.cs")
        ], new ReachCut([new ReachDepthCut(1, 3)], 0, 3), depth: 2);

        var reason = DependencyImpact.Judge(impact, ["a.cs"], Change("a.cs")).Reason;

        Assert.Contains("Sem teste direto no mapa: c.cs (de 2 conferido(s)).", reason, StringComparison.Ordinal);
        Assert.Contains("1 no último salto (2) não foram conferidos", reason, StringComparison.Ordinal);
        Assert.Contains("A travessia foi cortada: um teste que não apareceu pode existir.", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Quando_todos_os_conferidos_tem_teste_o_juiz_diz_isso()
    {
        var impact = Report(["a.cs"], [Dependent("b.cs", "a.cs"), Dependent("b.test.cs", "a.cs", 2, kind: MapKinds.Tests, via: "b.cs")]);

        var reason = DependencyImpact.Judge(impact, ["a.cs"], Change("a.cs")).Reason;

        Assert.Contains("Os 1 dependente(s) conferido(s) têm teste direto no mapa.", reason, StringComparison.Ordinal);
    }

    // DD-PBI-13: o impacto informa e não reprova. Nenhuma combinação muda o veredito do juiz nem o do relatório por haver, ou não, teste ligado ao dependente.
    [Fact]
    public void O_veredito_e_o_mesmo_com_ou_sem_teste_em_todas_as_combinacoes_do_impacto()
    {
        var combos = 0;
        foreach (var distance in new[] { 1, 2 })
        foreach (var strength in ImpactStrength.All)
        foreach (var cut in new[] { new ReachCut([], 0, 0), new ReachCut([new ReachDepthCut(1, 9)], 0, 9) })
        foreach (var inside in new[] { true, false })
        foreach (var stale in new[] { null, (IReadOnlyList<string>)["b.cs"] })
        foreach (var spots in new[] { Array.Empty<ReachBlindSpot>(), [Spot(BlindSpotKinds.Reflection, "reflexao", "csharp")] })
        {
            var via = distance > 1 ? new[] { "m.cs" } : [];
            var production = Dependent("b.cs", "a.cs", distance, strength, via: via);
            var test = Dependent("b.test.cs", "a.cs", distance + 1, strength, MapKinds.Tests, via: [.. via, "b.cs"]);
            var without = Report(["a.cs"], [production], cut, spots, stale);
            var with = Report(["a.cs"], [production, test], cut, spots, stale);
            var inChange = inside ? Change("a.cs", "b.cs") : Change("a.cs");

            var before = DependencyImpact.Judge(without, ["a.cs"], inChange);
            var after = DependencyImpact.Judge(with, ["a.cs"], inChange);

            Assert.Equal(before.Verdict, after.Verdict);
            Assert.Equal(FinalVerdict(before), FinalVerdict(after));
            Assert.NotEqual(ReviewVerdicts.Rejected, after.Verdict);
            Assert.Empty(after.FindingIds);
            Assert.NotEmpty(ReviewImpactSummary.Of(with, inChange).BlindSpots);
            combos++;
        }
        Assert.Equal(2 * 3 * 2 * 2 * 2 * 2, combos);
    }

    // O veredito final dos juízes depende só do que cada um já decide; o juiz de dependências nunca é o que o derruba.
    private static string FinalVerdict(JudgeResult dependency)
    {
        var input = new JudgeInput([], 1, 1, false, [], null);
        var judges = ReviewJudges.Evaluate(input, new Dictionary<string, JudgeResult> { [JudgeIds.Dependency] = dependency });
        return judges[^1].Verdict;
    }
}
