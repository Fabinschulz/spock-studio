using Mariliz.Application.Context;
using Mariliz.Application.Quality;
using Mariliz.Application.Tests.Support;
using static Mariliz.Application.Tests.Support.ReviewImpacts;

namespace Mariliz.Application.Tests;

// A seção <callers> do prompt da revisão por modelo, pura sobre um impacto fornecido: teto declarado, ordem do corte, pontos cegos sempre, segredo redigido.
public class ReviewImpactSectionTests
{
    private static readonly IReadOnlySet<string> InChange = new HashSet<string> { "src/frete.js" };

    private static string Render(ImpactReport? impact, IReadOnlySet<string>? inChange = null) => ReviewImpactSection.Render(impact, inChange ?? InChange);

    [Fact]
    public void Sem_impacto_ou_sem_dependente_fora_do_diff_a_secao_nao_entra_no_prompt()
    {
        Assert.Equal("", Render(null));
        Assert.Equal("", Render(Report(["src/frete.js"], [])));
        Assert.Equal("", Render(Report(["src/frete.js"], [Dependent("src/frete.js", "src/frete.js")])));
    }

    [Fact]
    public void A_secao_diz_as_sementes_a_distancia_a_forca_o_caminho_e_as_linhas_de_quem_depende()
    {
        var impact = Report(["src/frete.js"],
        [
            Dependent("src/pedido.js", "src/frete.js", line: "import { calcular } from './frete';"),
            Dependent("src/relatorio.js", "src/frete.js", 2, ImpactStrength.Probable, MapKinds.Imports, "import { total } from './pedido';", "src/pedido.js")
        ]);

        var section = Render(impact);

        Assert.Contains("até 2 saltos; a força do caminho vai entre parênteses", section, StringComparison.Ordinal);
        Assert.Contains("Arquivos alterados: src/frete.js", section, StringComparison.Ordinal);
        Assert.Contains("- src/pedido.js [uses] (strong)\n    L7: import { calcular } from './frete';", section, StringComparison.Ordinal);
        Assert.Contains("- src/relatorio.js [imports] (probable, 2 saltos) via src/pedido.js", section, StringComparison.Ordinal);
        Assert.Contains("nunca uma lista completa", section, StringComparison.Ordinal);
        Assert.Contains("Aponte só linhas adicionadas do diff", section, StringComparison.Ordinal);
    }

    [Fact]
    public void Os_pontos_cegos_e_o_corte_da_travessia_saem_sempre_e_a_frase_de_aproximacao_nao_se_repete()
    {
        var impact = Report(["src/frete.js"], [Dependent("src/pedido.js", "src/frete.js")], new ReachCut([new ReachDepthCut(1, 12)], 0, 12),
            [Spot(BlindSpotKinds.Reflection, "Chamada por reflexão não é vista.", "csharp"), Spot(BlindSpotKinds.StaleMap, "O arquivo mudou depois da indexação.", "src/pedido.js")]);

        var section = Render(impact);

        Assert.Contains("## Pontos cegos", section, StringComparison.Ordinal);
        Assert.Contains("- [csharp] Chamada por reflexão não é vista.", section, StringComparison.Ordinal);
        Assert.Contains("O arquivo mudou depois da indexação. Arquivos: src/pedido.js.", section, StringComparison.Ordinal);
        Assert.Contains("[A travessia viu 12 arquivo(s) a mais", section, StringComparison.Ordinal);
        Assert.DoesNotContain(Approximation, section, StringComparison.Ordinal);
    }

    [Fact]
    public void O_teto_declarado_corta_o_mais_distante_e_o_mais_fraco_primeiro_e_mantem_os_pontos_cegos()
    {
        var near = Enumerable.Range(0, 10).Select(n => Dependent($"src/perto/a{n:00}.js", $"src/s{n}.js", line: new string('x', 100)));
        var far = Enumerable.Range(0, 40).Select(n => Dependent($"src/longe/b{n:00}.js", $"src/s{n % 8}.js", 2, ImpactStrength.Possible, line: new string('y', 100), via: "src/meio.js"));
        var seeds = Enumerable.Range(0, 10).Select(n => $"src/s{n}.js").ToArray();

        var section = Render(Report(seeds, [.. near, .. far], spots: [Spot(BlindSpotKinds.Reflection, "reflexão", "csharp")]), new HashSet<string>(seeds));

        Assert.True(section.Length <= ReviewImpactSection.MaxChars, $"{section.Length} passou de {ReviewImpactSection.MaxChars}");
        Assert.Contains("src/perto/a09.js", section, StringComparison.Ordinal);
        Assert.Contains("a mais não aparecem; saem primeiro os mais distantes e de caminho mais fraco)", section, StringComparison.Ordinal);
        Assert.Contains("## Pontos cegos", section, StringComparison.Ordinal);
        // O que foi cortado é sempre um sufixo da ordem do impacto: nenhum distante aparece depois de faltar um mais perto.
        var present = Enumerable.Range(0, 40).Select(n => section.Contains($"src/longe/b{n:00}.js", StringComparison.Ordinal)).ToList();
        Assert.Equal(present.OrderByDescending(item => item), present);
        Assert.Contains(false, present);
    }

    [Fact]
    public void Um_arquivo_alterado_usado_pelo_projeto_inteiro_nao_ocupa_o_lugar_dos_outros()
    {
        var hub = Enumerable.Range(0, 30).Select(n => Dependent($"src/hub/u{n:00}.js", "src/hub.js"));
        var other = Dependent("src/raro/unico.js", "src/raro.js");

        var section = Render(Report(["src/hub.js", "src/raro.js"], [.. hub, other]), new HashSet<string> { "src/hub.js", "src/raro.js" });

        Assert.Equal(ReviewImpactSection.MaxPerSeed, Enumerable.Range(0, 30).Count(n => section.Contains($"src/hub/u{n:00}.js", StringComparison.Ordinal)));
        Assert.Contains("src/raro/unico.js", section, StringComparison.Ordinal);
    }

    [Fact]
    public void O_texto_de_quem_depende_passa_pela_redacao_de_segredo_do_diff()
    {
        var token = "ghp_" + new string('k', 36);

        var section = Render(Report(["src/frete.js"], [Dependent("src/pedido.js", "src/frete.js", line: $"const chave = \"{token}\"; // frete")]));

        Assert.DoesNotContain(token, section, StringComparison.Ordinal);
        Assert.Contains("src/pedido.js", section, StringComparison.Ordinal);
    }

    [Fact]
    public void O_que_a_propria_alteracao_mexe_nao_se_repete_na_secao()
    {
        var impact = Report(["src/frete.js", "src/pedido.js"], [Dependent("src/pedido.js", "src/frete.js"), Dependent("src/relatorio.js", "src/frete.js")]);

        var section = Render(impact, new HashSet<string> { "src/frete.js", "src/pedido.js" });

        Assert.DoesNotContain("- src/pedido.js", section, StringComparison.Ordinal);
        Assert.Contains("- src/relatorio.js", section, StringComparison.Ordinal);
    }
}
