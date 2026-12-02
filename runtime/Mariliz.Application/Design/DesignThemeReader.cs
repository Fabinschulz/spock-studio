using System.Text.RegularExpressions;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Design;

/// <param name="Source">Arquivo (a partir da raiz do projeto de referência) de onde os tokens saíram.</param>
/// <param name="Base">Tokens do tema padrão (:root, html).</param>
/// <param name="Variants">Tokens por variante nomeada (por exemplo "light"), só o que ela muda.</param>
public sealed record DesignTheme(
    string Source,
    string? ColorScheme,
    IReadOnlyDictionary<string, string> Base,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Variants,
    IReadOnlyList<string> Fonts)
{
    public static readonly string[] BrandNames = ["brand", "primary", "accent"];

    // A cor de marca é a primeira cor literal de um token cujo nome diz marca, primário ou destaque.
    public string? Brand => Base.Where(token => BrandNames.Any(name => token.Key.Contains(name, StringComparison.OrdinalIgnoreCase)))
        .Select(token => DesignThemeReader.FirstColor(token.Value)).FirstOrDefault(color => color is not null);

    public string? Radius => Base.FirstOrDefault(token => token.Key.Contains("radius", StringComparison.OrdinalIgnoreCase)).Value;
}

// A identidade visual de um projeto de referência, lida só dos arquivos de estilo: variáveis CSS (--nome: valor) agrupadas por
// seletor. Nada é executado e nada é inventado: o que o projeto não declara não aparece.
public static partial class DesignThemeReader
{
    public const int MaxTokens = 160;
    private const int MaxFileBytes = 256 * 1024;
    private static readonly string[] StyleExtensions = [".css", ".scss", ".less"];
    private static readonly string[] PreferredNames = ["globals", "theme", "tokens", "variables", "index", "styles", "app", "main"];
    private static readonly string[] Ignored = ["node_modules", "/dist/", "/build/", "/.next/", "/coverage/"];

    public static DesignTheme? Read(IProjectFiles files)
    {
        var candidates = files.EnumerateFiles("", 6)
            .Select(path => path.Replace('\\', '/'))
            .Where(path => StyleExtensions.Any(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                           && !Ignored.Any(part => ("/" + path).Contains(part, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(Rank).ThenBy(path => path.Length).ThenBy(path => path, StringComparer.Ordinal);

        DesignTheme? best = null;
        foreach (var path in candidates)
        {
            var bytes = files.ReadBytes(path);
            if (bytes is null || bytes.Length > MaxFileBytes) continue;
            var theme = Parse(path, System.Text.Encoding.UTF8.GetString(bytes));
            // Um arquivo que declara a cor de marca é a fonte dos tokens; senão vale o que tem mais variáveis.
            if (theme.Brand is not null) return theme;
            if (theme.Base.Count > (best?.Base.Count ?? 0)) best = theme;
        }
        return best;
    }

    public static DesignTheme Parse(string path, string css)
    {
        var withoutComments = Comments().Replace(css, "");
        var baseTokens = new Dictionary<string, string>(StringComparer.Ordinal);
        var variants = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        string? scheme = null;
        var fonts = new List<string>();

        foreach (Match block in Blocks().Matches(withoutComments))
        {
            var selector = block.Groups["selector"].Value.Trim();
            var body = block.Groups["body"].Value;
            var tokens = Declarations().Matches(body).ToDictionary(match => match.Groups["name"].Value, match => match.Groups["value"].Value.Trim());
            var variant = VariantName(selector);
            if (variant is null && !IsRoot(selector)) continue;

            if (Scheme().Match(body) is { Success: true } schemeMatch && (variant is null || variant == "dark"))
                scheme ??= schemeMatch.Groups[1].Value.Trim();
            foreach (var token in tokens.Where(token => token.Key.Contains("font", StringComparison.OrdinalIgnoreCase)))
                if (!fonts.Contains(token.Value)) fonts.Add(token.Value);

            var target = variant is null ? baseTokens : variants.TryGetValue(variant, out var existing) ? existing : variants[variant] = new(StringComparer.Ordinal);
            foreach (var token in tokens)
                if (target.Count < MaxTokens) target[token.Key] = token.Value;
        }

        return new(path, scheme, baseTokens, variants.ToDictionary(item => item.Key, item => (IReadOnlyDictionary<string, string>)item.Value), fonts);
    }

    // Texto de um tema.css pronto para o projeto novo: o padrão em :root e cada variante no seletor [data-theme].
    public static string Css(DesignTheme theme)
    {
        var text = new System.Text.StringBuilder(":root {\n");
        if (theme.ColorScheme is not null) text.Append($"  color-scheme: {theme.ColorScheme};\n");
        foreach (var token in theme.Base) text.Append($"  {token.Key}: {token.Value};\n");
        text.Append("}\n");
        foreach (var variant in theme.Variants)
        {
            text.Append($"\n:root[data-theme='{variant.Key}'] {{\n");
            if (variant.Key.Equals("light", StringComparison.OrdinalIgnoreCase) || variant.Key.Equals("dark", StringComparison.OrdinalIgnoreCase))
                text.Append($"  color-scheme: {variant.Key.ToLowerInvariant()};\n");
            foreach (var token in variant.Value) text.Append($"  {token.Key}: {token.Value};\n");
            text.Append("}\n");
        }
        return text.ToString();
    }

    public static string? FirstColor(string value) => Color().Match(value) is { Success: true } match ? match.Value : null;

    private static int Rank(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path).TrimStart('_').ToLowerInvariant();
        var index = Array.IndexOf(PreferredNames, name);
        return index < 0 ? PreferredNames.Length : index;
    }

    private static bool IsRoot(string selector) =>
        selector.Split(',').Select(part => part.Trim()).Any(part => part is ":root" or "html" or "body" || part.StartsWith("html[", StringComparison.Ordinal) && VariantName(part) is null);

    // "html[data-theme='light']", ".light", ":root.light", "[data-theme=light]" -> "light"; o escuro é a base e não vira variante.
    private static string? VariantName(string selector)
    {
        if (Variant().Match(selector) is not { Success: true } match) return null;
        var name = (match.Groups["a"].Success ? match.Groups["a"].Value : match.Groups["b"].Value).ToLowerInvariant();
        return name is "dark" ? null : name;
    }

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comments();

    [GeneratedRegex(@"(?<selector>[^{}]+)\{(?<body>[^{}]*)\}")]
    private static partial Regex Blocks();

    [GeneratedRegex(@"(?<name>--[\w-]+)\s*:\s*(?<value>[^;{}]+);")]
    private static partial Regex Declarations();

    [GeneratedRegex(@"(?<![\w-])color-scheme\s*:\s*([^;]+);")]
    private static partial Regex Scheme();

    [GeneratedRegex(@"data-theme\s*=\s*['""]?(?<a>[\w-]+)|(?:^|[\s,])(?:html|:root|body)?\.(?<b>light|dark)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Variant();

    [GeneratedRegex(@"#[0-9a-fA-F]{3,8}\b|(?:rgba?|hsla?|oklch|oklab)\([^)]*\)")]
    private static partial Regex Color();
}
