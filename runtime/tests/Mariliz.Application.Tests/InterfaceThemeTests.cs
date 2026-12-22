using System.Text.Json.Nodes;
using Mariliz.Application.Design;

namespace Mariliz.Application.Tests;

// O tema que a pessoa escolhe: toda proposta, com ou sem cor de marca, chega ao produto legível nos dois modos.
public sealed class InterfaceThemeTests
{
    public static TheoryData<string, string> Choices()
    {
        var data = new TheoryData<string, string>();
        foreach (var proposal in InterfaceThemes.Proposals)
            foreach (var brand in new[] { "", "#FFE600", "#000000", "#FFFFFF", "#0F6E6A", "#7C3AED" })
                data.Add(proposal.Id, brand);
        return data;
    }

    [Theory]
    [MemberData(nameof(Choices))]
    public void Os_pares_de_texto_do_produto_passam_de_4_5_nos_dois_modos(string proposal, string brand)
    {
        var theme = InterfaceTheme.From(new JsonObject { ["proposal"] = proposal, ["brand"] = brand })!;

        foreach (var (colors, dark) in new[] { (theme.Light, false), (theme.Dark, true) })
        {
            var t = ThemeTokens.From(colors, dark);
            (string Pair, string Text, string Surface)[] pairs =
            [
                ("texto no fundo", t.Text, t.Background), ("texto na superfície", t.Text, t.Paper), ("texto na seleção", t.Text, t.Selection),
                ("secundário no fundo", t.TextSecondary, t.Background), ("secundário na superfície", t.TextSecondary, t.Paper),
                ("botão", t.OnPrimary, t.Primary), ("botão com o cursor", t.OnPrimary, t.PrimaryStrong),
                ("erro", t.Error, t.Paper), ("aviso", t.Warning, t.Paper), ("sucesso", t.Success, t.Paper), ("informação", t.Info, t.Paper)
            ];
            Assert.All(pairs, pair => Assert.True(ThemeContrast.Ratio(pair.Text, pair.Surface) >= ThemeContrast.Minimum,
                $"{proposal} {brand} {(dark ? "escuro" : "claro")}: {pair.Pair} ({pair.Text} sobre {pair.Surface})"));
        }
    }

    [Theory]
    [InlineData("""{"proposal": "inexistente"}""")]
    [InlineData("""{"proposal": "kit", "mode": "sepia"}""")]
    [InlineData("""{"proposal": "kit", "density": "apertada"}""")]
    [InlineData("""{"proposal": "kit", "radius": 99}""")]
    [InlineData("""{"proposal": "kit", "brand": "red' }; process.exit() //"}""")]
    [InlineData("""{"proposal": "kit", "light": {"primary": "url(x)"}}""")]
    public void Valor_que_nao_pode_virar_codigo_e_recusado(string json) =>
        Assert.Null(InterfaceTheme.From((JsonObject)JsonNode.Parse(json)!));

    [Fact]
    public void So_a_marca_da_pessoa_conta_como_escolha_dela()
    {
        Assert.False(InterfaceTheme.From(new JsonObject { ["proposal"] = "neutro" })!.ChosenByPerson);
        Assert.False(InterfaceTheme.From(new JsonObject { ["proposal"] = "neutro", ["chosenBy"] = "modelo" })!.ChosenByPerson);
        Assert.True(InterfaceTheme.From(new JsonObject { ["proposal"] = "neutro", ["chosenBy"] = InterfaceTheme.PersonMarker })!.ChosenByPerson);
    }
}
