using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Mariliz.Application.Design;

public static class ThemeModes
{
    public const string System = "system";
    public const string Light = "light";
    public const string Dark = "dark";
    public static readonly IReadOnlyList<string> All = [System, Light, Dark];
}

public static class ThemeDensities
{
    public const string Comfortable = "comfortable";
    public const string Compact = "compact";
    public static readonly IReadOnlyList<string> All = [Comfortable, Compact];
}

/// <param name="Primary">A cor de marca no modo.</param>
/// <param name="PrimaryContrast">O texto escrito sobre ela.</param>
/// <param name="Background">O neutro do fundo da página.</param>
/// <param name="Paper">O neutro de cartões, menu e janelas.</param>
public sealed record ThemeColors(string Primary, string PrimaryContrast, string Background, string Paper)
{
    public JsonObject ToJson() => new()
    {
        ["primary"] = Primary, ["primaryContrast"] = PrimaryContrast, ["background"] = Background, ["paper"] = Paper
    };
}

public sealed record ThemeProposal(string Id, string Name, string Summary, int Radius, string Density, ThemeColors Light, ThemeColors Dark);

/// <summary>
/// O tema do produto, decidido pela pessoa no desenho e gravado em <c>designSystem.theme</c> do <c>interface.json</c>. Quem escolhe é a pessoa:
/// o que o modelo ou o agente escrever aqui é descartado. Os valores entram em código gerado, por isso só passam cores <c>#RRGGBB</c> e opções conhecidas.
/// </summary>
public sealed partial record InterfaceTheme(string Proposal, string Name, string Mode, int Radius, string Density, ThemeColors Light, ThemeColors Dark,
    string? Brand = null, bool ChosenByPerson = false)
{
    /// <summary>O valor de "chosenBy" que a tela grava quando a pessoa escolhe.</summary>
    public const string PersonMarker = "pessoa";

    private const int MaxRadius = 24;

    /// <summary>A altura única de campo e botão na mesma linha. São as duas alturas que os campos do kit sabem ter.</summary>
    public int ControlHeight => Density == ThemeDensities.Compact ? 40 : 56;

    public int SpacingUnit => Density == ThemeDensities.Compact ? 6 : 8;

    public JsonObject ToJson() => new()
    {
        ["proposal"] = Proposal,
        ["name"] = Name,
        ["mode"] = Mode,
        ["density"] = Density,
        ["radius"] = Radius,
        ["brand"] = Brand,
        ["light"] = Light.ToJson(),
        ["dark"] = Dark.ToJson(),
        ["chosenBy"] = ChosenByPerson ? PersonMarker : null
    };

    /// <summary>Nulo quando falta o objeto, a proposta é desconhecida ou algum valor não é aceito.</summary>
    public static InterfaceTheme? From(JsonObject? node)
    {
        if (node is null || InterfaceThemes.Find(Text(node, "proposal")) is not { } proposal) return null;

        var mode = Text(node, "mode") is { Length: > 0 } written ? written : ThemeModes.System;
        var density = Text(node, "density") is { Length: > 0 } chosen ? chosen : proposal.Density;
        var radius = node["radius"] is null ? proposal.Radius : node["radius"] is JsonValue value && value.TryGetValue<int>(out var pixels) ? pixels : -1;
        var brand = Text(node, "brand");
        if (!ThemeModes.All.Contains(mode) || !ThemeDensities.All.Contains(density) || radius is < 0 or > MaxRadius) return null;
        if (brand.Length > 0 && !ThemeContrast.IsColor(brand)) return null;

        var light = proposal.Light;
        var dark = proposal.Dark;
        if (brand.Length > 0)
        {
            light = ThemeContrast.WithBrand(light, brand, darkMode: false);
            dark = ThemeContrast.WithBrand(dark, brand, darkMode: true);
        }
        if (Colors(node["light"], light) is not { } finalLight || Colors(node["dark"], dark) is not { } finalDark) return null;

        return new(proposal.Id, proposal.Name, mode, radius, density, finalLight, finalDark, brand.Length > 0 ? brand.ToUpperInvariant() : null,
            Text(node, "chosenBy") == PersonMarker);
    }

    // O arquivo gravado traz as cores por extenso: quem as ajustou à mão é respeitado; o que faltar vem da proposta.
    private static ThemeColors? Colors(JsonNode? node, ThemeColors fallback)
    {
        if (node is not JsonObject colors) return fallback;
        string Pick(string key, string current) => Text(colors, key) is { Length: > 0 } color ? color : current;
        var result = new ThemeColors(Pick("primary", fallback.Primary), Pick("primaryContrast", fallback.PrimaryContrast),
            Pick("background", fallback.Background), Pick("paper", fallback.Paper));
        return new[] { result.Primary, result.PrimaryContrast, result.Background, result.Paper }.All(ThemeContrast.IsColor) ? result : null;
    }

    private static string Text(JsonObject node, string key) => node[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text.Trim() : "";
}

/// <summary>As propostas que o Spock oferece. Todas passam o contraste WCAG AA da cor de marca nos dois modos (há teste que confere).</summary>
public static class InterfaceThemes
{
    public static readonly IReadOnlyList<ThemeProposal> Proposals =
    [
        new("kit", "Azul do design system", "O padrão do kit: azul, fundo branco no claro e azul profundo no escuro. Cantos pouco arredondados e campos folgados.",
            4, ThemeDensities.Comfortable,
            new("#0762ED", "#FFFFFF", "#FFFFFF", "#FFFFFF"), new("#5A8FF5", "#0B1224", "#0B1224", "#111B33")),
        new("neutro", "Grafite neutro", "Preto e cinzas, sem cor de marca, no claro e no escuro. Cantos discretos e densidade compacta, para painel de operação.",
            8, ThemeDensities.Compact,
            new("#1C1C1E", "#FFFFFF", "#F5F5F7", "#FFFFFF"), new("#F4F4F5", "#111113", "#0C0C0D", "#151517")),
        new("petroleo", "Petróleo e cinza frio", "Verde-azulado sóbrio sobre cinzas frios. Cantos médios e campos folgados, para uso prolongado.",
            8, ThemeDensities.Comfortable,
            new("#0F6E6A", "#FFFFFF", "#F4F7F8", "#FFFFFF"), new("#4FC1B8", "#0E1516", "#0E1516", "#172123")),
        new("grafite", "Índigo e grafite", "Índigo sobre grafite neutro. Cantos discretos e densidade compacta, para telas com muita tabela.",
            6, ThemeDensities.Compact,
            new("#4338CA", "#FFFFFF", "#F5F5F7", "#FFFFFF"), new("#A5A1F7", "#111114", "#111114", "#1B1B21")),
        new("terracota", "Terracota e areia", "Cor quente sobre tons de areia. Cantos mais arredondados e campos folgados, para produto voltado ao público.",
            12, ThemeDensities.Comfortable,
            new("#9A3B12", "#FFFFFF", "#FAF6F0", "#FFFFFF"), new("#F2A67A", "#17120F", "#17120F", "#231C17"))
    ];

    public static ThemeProposal? Find(string id) => Proposals.FirstOrDefault(proposal => proposal.Id == id);

    public static JsonArray ProposalsJson() => new([.. Proposals.Select(proposal => (JsonNode)new JsonObject
    {
        ["id"] = proposal.Id, ["name"] = proposal.Name, ["summary"] = proposal.Summary, ["radius"] = proposal.Radius, ["density"] = proposal.Density,
        ["light"] = proposal.Light.ToJson(), ["dark"] = proposal.Dark.ToJson()
    })]);
}

/// <summary>
/// Tudo o que a paleta do produto precisa e a proposta não traz (texto, borda, seleção, estados), derivado das quatro cores de um modo.
/// Há teste que confere o contraste de cada proposta nos dois modos.
/// </summary>
public sealed record ThemeTokens(string Primary, string PrimaryStrong, string OnPrimary, string Background, string Paper, string Text,
    string TextSecondary, string TextDisabled, string Border, string Selection, string Error, string Warning, string Success, string Info, string OnStatus)
{
    private const string White = "#FFFFFF";
    private const string Black = "#000000";

    public static ThemeTokens From(ThemeColors colors, bool darkMode)
    {
        var text = darkMode ? "#EDEDEF" : "#1C1C1E";
        var secondary = darkMode ? "#A6A6AE" : "#55555C";
        // O tom de hover se afasta do texto escrito sobre a cor, para o contraste só aumentar.
        var away = ThemeContrast.Ratio(colors.PrimaryContrast, Black) > ThemeContrast.Ratio(colors.PrimaryContrast, White) ? Black : White;
        return new(colors.Primary, ThemeContrast.Mix(colors.Primary, away, 0.15), colors.PrimaryContrast, colors.Background, colors.Paper, text,
            secondary, ThemeContrast.Mix(secondary, colors.Paper, 0.45), ThemeContrast.Mix(text, colors.Paper, 0.88),
            ThemeContrast.Mix(colors.Primary, colors.Paper, 0.9),
            darkMode ? "#F87171" : "#B91C1C", darkMode ? "#FBBF24" : "#92400E", darkMode ? "#4ADE80" : "#166534",
            darkMode ? "#7DD3FC" : "#075985", darkMode ? "#111113" : White);
    }
}

public static partial class ThemeContrast
{
    /// <summary>A razão mínima da WCAG AA para texto comum.</summary>
    public const double Minimum = 4.5;

    private const string White = "#FFFFFF";
    private const string Black = "#000000";

    public static bool IsColor(string text) => HexColor().IsMatch(text);

    public static double Ratio(string first, string second)
    {
        var (a, b) = (Luminance(first), Luminance(second));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    /// <summary>Mistura <paramref name="color"/> com <paramref name="other"/>; 0 devolve a cor, 1 devolve a outra.</summary>
    public static string Mix(string color, string other, double amount)
    {
        var from = Channels(color);
        var to = Channels(other);
        return "#" + string.Concat(from.Select((channel, index) => ((int)Math.Round(channel + (to[index] - channel) * amount)).ToString("X2", CultureInfo.InvariantCulture)));
    }

    // A cor da marca é ajustada até ser legível sobre os neutros do modo: escurece no claro e clareia no escuro, mantendo o tom.
    public static ThemeColors WithBrand(ThemeColors neutrals, string brand, bool darkMode)
    {
        var target = darkMode ? White : Black;
        var primary = brand.ToUpperInvariant();
        for (var step = 1; step <= 20 && !Legible(primary, neutrals); step++) primary = Mix(brand, target, step / 20d);
        var contrast = darkMode && Ratio(neutrals.Background, primary) >= Minimum ? neutrals.Background
            : Ratio(White, primary) >= Ratio(Black, primary) ? White : Black;
        return neutrals with { Primary = primary, PrimaryContrast = contrast };
    }

    private static bool Legible(string color, ThemeColors neutrals) => Ratio(color, neutrals.Paper) >= Minimum && Ratio(color, neutrals.Background) >= Minimum;

    private static double Luminance(string color)
    {
        var linear = Channels(color).Select(channel =>
        {
            var value = channel / 255d;
            return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }).ToArray();
        return 0.2126 * linear[0] + 0.7152 * linear[1] + 0.0722 * linear[2];
    }

    private static int[] Channels(string color) =>
        [.. new[] { 1, 3, 5 }.Select(start => int.Parse(color.AsSpan(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture))];

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex HexColor();
}
