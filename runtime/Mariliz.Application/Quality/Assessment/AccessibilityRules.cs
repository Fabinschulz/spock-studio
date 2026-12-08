using System.Text.RegularExpressions;

namespace Mariliz.Application.Quality.Assessment;

// As regras de acessibilidade que o plano pode pedir. São poucas e fechadas de propósito: cada uma é decidida pelo motor, sobre o
// retrato de acessibilidade da página (o mesmo que a execução já grava como evidência), sem modelo e sem script na página.
public static class A11yRules
{
    public const string ButtonName = "button-name";
    public const string LinkName = "link-name";
    public const string ImageAlt = "image-alt";
    public const string FieldName = "field-name";
    public const string HeadingName = "heading-name";
    public const string HeadingOrder = "heading-order";
    public const string MainLandmark = "landmark-main";
    public const string DialogName = "dialog-name";
    public const string DocumentTitle = "document-title";

    public static readonly IReadOnlyList<string> All =
        [ButtonName, LinkName, ImageAlt, FieldName, HeadingName, HeadingOrder, MainLandmark, DialogName, DocumentTitle];

    public static string Label(string rule) => rule switch
    {
        ButtonName => "botão com nome",
        LinkName => "link com nome",
        ImageAlt => "imagem com texto alternativo",
        FieldName => "campo com nome",
        HeadingName => "título com texto",
        HeadingOrder => "níveis de título em sequência",
        MainLandmark => "região principal (main)",
        DialogName => "diálogo com nome",
        DocumentTitle => "título da página",
        _ => rule
    };
}

public static class A11yStatuses
{
    // Havia elementos da regra e todos atendem.
    public const string Passed = "passed";
    public const string Violated = "violated";
    // Nenhum elemento da regra na página: não há o que conferir, e isso não é aprovação.
    public const string NotApplicable = "not_applicable";
}

/// <param name="Checked">Quantos elementos a regra olhou na página.</param>
/// <param name="Violations">Quantos deles não atendem. Os achados trazem só os primeiros.</param>
/// <param name="Findings">Cada achado em uma frase curta: o que é, e dentro de que região ou diálogo está.</param>
public sealed record A11yRuleResult(string Rule, string Status, int Checked, int Violations, IReadOnlyList<string> Findings);

/// <summary>
/// Decide as regras de acessibilidade sobre o retrato de acessibilidade da página (YAML do navegador). Função pura: a mesma página dá
/// sempre o mesmo resultado. Só vê o que o retrato mostra (papel, nome, nível de título); contraste, teclado, foco e idioma não estão
/// nele e ficam de fora.
/// </summary>
public static partial class AccessibilityRules
{
    public const int MaxFindings = 10;
    private const int MaxFinding = 140;

    private static readonly string[] FieldRoles = ["textbox", "combobox", "checkbox", "radio", "switch", "searchbox", "spinbutton", "slider", "listbox"];

    private sealed record Node(int Depth, string Role, string Name, int? Level);

    public static IReadOnlyList<A11yRuleResult> Evaluate(string snapshot, string? title, IReadOnlyCollection<string> rules)
    {
        var nodes = Parse(snapshot);
        var results = new List<A11yRuleResult>();
        foreach (var rule in A11yRules.All.Where(rules.Contains))
        {
            results.Add(rule switch
            {
                A11yRules.ButtonName => Named(rule, nodes, ["button"], "botão sem nome"),
                A11yRules.LinkName => Named(rule, nodes, ["link"], "link sem nome"),
                A11yRules.ImageAlt => Named(rule, nodes, ["img"], "imagem sem texto alternativo"),
                A11yRules.FieldName => Named(rule, nodes, FieldRoles, "campo sem nome"),
                A11yRules.HeadingName => Named(rule, nodes, ["heading"], "título vazio"),
                A11yRules.DialogName => Named(rule, nodes, ["dialog", "alertdialog"], "diálogo sem nome"),
                A11yRules.HeadingOrder => HeadingOrder(nodes),
                A11yRules.MainLandmark => Main(nodes),
                _ => Title(title)
            });
        }
        return results;
    }

    private static A11yRuleResult Named(string rule, List<Node> nodes, string[] roles, string what)
    {
        var scope = nodes.Select((node, index) => (node, index)).Where(item => roles.Contains(item.node.Role)).ToList();
        if (scope.Count == 0) return new A11yRuleResult(rule, A11yStatuses.NotApplicable, 0, 0, []);
        var missing = scope.Where(item => item.node.Name.Length == 0).ToList();
        return Result(rule, scope.Count, missing.Select(item => Finding(nodes, item.index, what)).ToList());
    }

    // O primeiro título pode ter o nível que quiser; depois, descer mais de um nível de uma vez deixa quem navega por títulos sem
    // saber que pulou uma seção. Subir de nível não tem limite.
    private static A11yRuleResult HeadingOrder(List<Node> nodes)
    {
        var headings = nodes.Select((node, index) => (node, index)).Where(item => item.node is { Role: "heading", Level: not null }).ToList();
        if (headings.Count == 0) return new A11yRuleResult(A11yRules.HeadingOrder, A11yStatuses.NotApplicable, 0, 0, []);
        var findings = new List<string>();
        for (var position = 1; position < headings.Count; position++)
        {
            var previous = headings[position - 1].node.Level!.Value;
            var current = headings[position].node.Level!.Value;
            if (current > previous + 1)
                findings.Add(Clip($"título de nível {current} logo depois de um de nível {previous}: {Quote(headings[position].node.Name)}"));
        }
        return Result(A11yRules.HeadingOrder, headings.Count, findings);
    }

    private static A11yRuleResult Main(List<Node> nodes)
    {
        var has = nodes.Any(node => node.Role == "main");
        return has
            ? new A11yRuleResult(A11yRules.MainLandmark, A11yStatuses.Passed, 1, 0, [])
            : new A11yRuleResult(A11yRules.MainLandmark, A11yStatuses.Violated, 1, 1, ["a página não tem região principal (main)"]);
    }

    private static A11yRuleResult Title(string? title) => string.IsNullOrWhiteSpace(title)
        ? new A11yRuleResult(A11yRules.DocumentTitle, A11yStatuses.Violated, 1, 1, ["a página não tem título"])
        : new A11yRuleResult(A11yRules.DocumentTitle, A11yStatuses.Passed, 1, 0, []);

    private static A11yRuleResult Result(string rule, int count, List<string> findings) => new(
        rule, findings.Count == 0 ? A11yStatuses.Passed : A11yStatuses.Violated, count, findings.Count, [.. findings.Take(MaxFindings)]);

    // "botão sem nome, dentro de form \"Entrar\"": o ancestral mais próximo que se pode nomear ajuda a achar o elemento na tela.
    private static string Finding(List<Node> nodes, int index, string what)
    {
        var depth = nodes[index].Depth;
        for (var at = index - 1; at >= 0; at--)
        {
            if (nodes[at].Depth >= depth) continue;
            depth = nodes[at].Depth;
            if (nodes[at].Name.Length > 0 || nodes[at].Role is "main" or "navigation" or "banner" or "contentinfo" or "form")
                return Clip($"{what}, dentro de {nodes[at].Role}{(nodes[at].Name.Length > 0 ? " " + Quote(nodes[at].Name) : "")}");
        }
        return Clip(what);
    }

    private static string Quote(string name) => name.Length == 0 ? "sem texto" : $"\"{name}\"";

    private static string Clip(string text) => text.Length <= MaxFinding ? text : text[..MaxFinding] + "...";

    private static List<Node> Parse(string snapshot)
    {
        var nodes = new List<Node>();
        foreach (var line in snapshot.Split('\n'))
        {
            var match = NodeLine().Match(line.TrimEnd('\r'));
            if (!match.Success) continue;
            var attributes = match.Groups["attrs"].Value;
            int? level = LevelAttr().Match(attributes) is { Success: true } found ? int.Parse(found.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : null;
            nodes.Add(new Node(match.Groups["indent"].Length / 2, match.Groups["role"].Value, Unescape(match.Groups["name"].Value).Trim(), level));
        }
        return nodes;
    }

    private static string Unescape(string name) => name.Replace("\\\"", "\"", StringComparison.Ordinal).Replace("\\\\", "\\", StringComparison.Ordinal);

    // "- button \"Salvar\" [disabled]", "- heading \"Painel\" [level=1]:", "- textbox: valor". Linhas de texto e de atributo (/url:) não casam.
    [GeneratedRegex(@"^(?<indent> *)- (?<role>[a-z]+)(?: ""(?<name>(?:[^""\\]|\\.)*)"")?(?<attrs>(?: \[[^\]]*\])*)(?::.*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex NodeLine();

    [GeneratedRegex(@"\[level=(\d{1,2})\]", RegexOptions.CultureInvariant)]
    private static partial Regex LevelAttr();
}
