using System.Text.RegularExpressions;
using Mariliz.Application.Design;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Quality;

/// <summary>
/// O juiz de interface: só roda quando o projeto tem uma decisão de design system (<see cref="InterfaceDecision"/>). Olha as linhas adicionadas em
/// telas React e devolve rascunhos com a evidência; não chama modelo nem lê fora do diff. Uma tela criada sem o kit, HTML cru de formulário, app sem
/// Provider e tela sem teste de acessibilidade são pontos para conferir, não defeitos provados: o motor vê padrões, não a tela renderizada.
/// </summary>
internal static partial class InterfaceDetectors
{
    private const int MaxRawPerFile = 5;

    /// <summary>
    /// <paramref name="decision"/> é o design system decidido e <paramref name="layout"/> o formato gravado: cada um liga o seu grupo de regras, e o juiz só aparece
    /// quando há ao menos um deles.
    /// </summary>
    public static IReadOnlyList<FindingDraft> Run(ChangeSet changes, InterfaceDecision? decision, InterfaceLayout? layout, IProjectFiles files, List<string> limitations)
    {
        var drafts = new List<FindingDraft>();
        if (decision is not null) DesignSystemRules(changes, decision, files, drafts);
        if (decision is { UsesKit: true }) UiQualityDetectors.Run(changes, decision, files, drafts, limitations);
        if (decision is not null) ExperienceDetectors.Run(changes, decision.UsesKit, files, drafts);
        if (layout is not null) LayoutDetectors.Run(changes, layout, drafts);
        if (layout?.Structure is { } structure)
        {
            StructureDetectors.Run(changes, structure, drafts);
            SourceLayoutDetectors.Run(changes, structure, files, drafts);
        }
        return drafts;
    }

    private static void DesignSystemRules(ChangeSet changes, InterfaceDecision decision, IProjectFiles files, List<FindingDraft> drafts)
    {
        var screens = changes.Files.Where(file => file.Analyzable && IsScreenFile(file.Path)).ToList();
        var created = screens.Where(file => file.Status is FileStatuses.Added or FileStatuses.Untracked && HasMarkup(file) && !IsEntry(file.Path)).ToList();

        if (decision.UsesKit)
        {
            foreach (var file in screens)
            {
                RawElements(file, drafts);
                if (IsEntry(file.Path)) MissingProvider(file, files, drafts);
            }
            foreach (var file in created.Where(file => !file.AddedLines.Any(line => KitImport().IsMatch(line.Text))))
                drafts.Add(new(ReviewRules.UiKitNotUsed, file.Path, null, file.Path, EvidenceRelations.ChangedFile, null,
                    $"A tela nova tem elementos HTML nativos e nenhuma importação de {DesignSystemChoices.KitPackage}: o design system decidido para o projeto não aparece nela.", "ui-kit-import"));
        }

        if ((decision.UsesKit || decision.AccessibilityRequired) && created.Count > 0 && !changes.Files.Any(AddsAccessibilityTest))
            drafts.Add(new(ReviewRules.UiWithoutAccessibilityTest, created[0].Path, null, created[0].Path, EvidenceRelations.ChangedFile, null,
                $"{(created.Count == 1 ? "A tela nova não tem" : $"As {created.Count} telas novas não têm")} teste de acessibilidade na alteração (axe, jest-axe ou vitest-axe)" +
                (decision.AccessibilityRequired ? ", e a especificação tem requisito não funcional de acessibilidade." : "."), "ui-accessibility-test"));
    }

    // Código de tela: componentes React fora de testes, histórias e declarações de tipo.
    public static bool IsScreenFile(string path)
    {
        var normalized = path.Replace('\\', '/');
        if (!normalized.EndsWith(".tsx", StringComparison.OrdinalIgnoreCase) && !normalized.EndsWith(".jsx", StringComparison.OrdinalIgnoreCase)) return false;
        return !FileClassifier.IsTestPath(normalized) && !normalized.Contains(".stories.", StringComparison.OrdinalIgnoreCase)
               && !normalized.Contains("/src/test/", StringComparison.OrdinalIgnoreCase) && !normalized.StartsWith("src/test/", StringComparison.OrdinalIgnoreCase);
    }

    // O ponto de entrada do app: é onde o Provider mora.
    internal static bool IsEntry(string path)
    {
        var normalized = path.Replace('\\', '/').ToLowerInvariant();
        return FileClassifier.Name(normalized) is "main.tsx" or "main.jsx" || normalized is "src/index.tsx" or "src/index.jsx" || normalized.EndsWith("/src/index.tsx", StringComparison.Ordinal)
               || normalized.EndsWith("/src/index.jsx", StringComparison.Ordinal);
    }

    internal static bool HasMarkup(ChangedFile file) => file.AddedLines.Any(line => Markup().IsMatch(line.Text) && !IsComment(line.Text));

    private static void RawElements(ChangedFile file, List<FindingDraft> drafts)
    {
        var found = 0;
        foreach (var line in file.AddedLines)
        {
            if (IsComment(line.Text)) continue;
            var match = RawElement().Match(ChangeDetectors.WithoutStringContents(line.Text));
            if (!match.Success) continue;
            drafts.Add(new(ReviewRules.RawHtmlElement, file.Path, line.NewNumber, ChangeDetectors.Excerpt(line.Text), EvidenceRelations.AddedLine, null,
                $"A linha usa <{match.Groups[1].Value}> cru; o design system decidido tem o componente equivalente.", "ui-raw-element"));
            if (++found == MaxRawPerFile) break;
        }
    }

    // Reescrever o render do app sem o Provider tira o tema de tudo: só vale quando a linha que monta a raiz foi escrita nesta alteração.
    // O Provider costuma morar num componente que a raiz importa (App, AppProvider): um nível de importação é seguido.
    private static void MissingProvider(ChangedFile file, IProjectFiles files, List<FindingDraft> drafts)
    {
        var added = file.AddedLines.ToList();
        var root = added.FirstOrDefault(line => RenderRoot().IsMatch(line.Text) && !IsComment(line.Text));
        if (root is null || added.Any(line => ProviderTag().IsMatch(line.Text)) || ImportsProvider(file.Path, files)) return;
        drafts.Add(new(ReviewRules.UiWithoutProvider, file.Path, root.NewNumber, ChangeDetectors.Excerpt(root.Text), EvidenceRelations.AddedLine, null,
            $"A alteração monta a raiz do app sem o Provider de {DesignSystemChoices.KitPackage}: sem ele não há tema nem CssBaseline.", "ui-provider"));
    }

    private static bool ImportsProvider(string path, IProjectFiles files)
    {
        var entry = path.Replace('\\', '/');
        if (files.ReadText(entry) is not { } content) return false;
        var folder = entry.LastIndexOf('/') is var slash and > 0 ? entry[..slash] : "";
        var source = entry.LastIndexOf("src/", StringComparison.Ordinal) is var at and >= 0 ? entry[..(at + 4)] : "src/";
        foreach (Match import in LocalImport().Matches(content))
        {
            var target = import.Groups[1].Value;
            var resolved = target.StartsWith("@/", StringComparison.Ordinal) ? source + target[2..] : Resolve(folder, target);
            string[] candidates = [resolved, resolved + ".tsx", resolved + ".jsx", resolved + "/index.tsx"];
            if (candidates.Select(files.ReadText).FirstOrDefault(text => text is not null) is { } module && ProviderTag().IsMatch(module)) return true;
        }
        return false;
    }

    private static string Resolve(string folder, string relative)
    {
        var parts = new List<string>(folder.Length == 0 ? [] : folder.Split('/'));
        foreach (var segment in relative.Split('/'))
        {
            if (segment == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
            else if (segment is not ("." or "")) parts.Add(segment);
        }
        return string.Join('/', parts);
    }

    private static bool AddsAccessibilityTest(ChangedFile file) =>
        file.Analyzable && FileClassifier.IsTestPath(file.Path) && file.AddedLines.Any(line => AccessibilityCheck().IsMatch(line.Text));

    internal static bool IsComment(string text)
    {
        var trimmed = text.TrimStart();
        return trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith('*') || trimmed.StartsWith("/*", StringComparison.Ordinal) || trimmed.StartsWith("{/*", StringComparison.Ordinal);
    }

    [GeneratedRegex(@"from\s+['""]@mariliz/ui-kit(/[\w-]+)?['""]")]
    private static partial Regex KitImport();

    [GeneratedRegex(@"<(button|input|select|textarea|table)[\s>/]")]
    private static partial Regex RawElement();

    // Elemento HTML nativo em JSX (<main>, <div>): é o que uma tela escreve quando não usa o kit. Tag de componente (<Routes>) e tipo genérico (useState<string>) não contam.
    [GeneratedRegex(@"(?<![\w$])<[a-z][a-z0-9]*[\s>/]")]
    private static partial Regex Markup();

    [GeneratedRegex(@"createRoot\s*\(|ReactDOM\.render\s*\(|hydrateRoot\s*\(")]
    private static partial Regex RenderRoot();

    [GeneratedRegex(@"<Provider[\s>]")]
    private static partial Regex ProviderTag();

    [GeneratedRegex(@"from\s+['""]((?:\.{1,2}|@)/[^'""]+)['""]")]
    private static partial Regex LocalImport();

    [GeneratedRegex(@"\baxe\b|axe-core|jest-axe|vitest-axe|toHaveNoViolations|a11y", RegexOptions.IgnoreCase)]
    private static partial Regex AccessibilityCheck();
}
