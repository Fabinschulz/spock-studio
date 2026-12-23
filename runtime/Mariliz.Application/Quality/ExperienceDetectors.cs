using System.Globalization;
using System.Text.RegularExpressions;
using Mariliz.Application.Design;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Quality;

/// <summary>
/// O juiz das melhorias de experiência (<see cref="ExperienceRules"/>): ícones fora do padrão, botão só com ícone sem nome, rota sem carregamento sob
/// demanda ou sem fronteira de erro, carregamento sem esqueleto, busca de dados em efeito, largura fixa que corta no celular, sessão encerrada sem
/// limpar o cache, paginação sem os dados anteriores e formulário sem esquema. São padrões de texto nas linhas adicionadas: cada achado é um ponto a conferir.
/// </summary>
internal static partial class ExperienceDetectors
{
    // Mais larga que a tela estreita de referência (390px): sem valor para ela, a página rola para o lado.
    private const int NarrowWidth = 390;
    private const int EffectWindow = 15;

    public static void Run(ChangeSet changes, bool usesKit, IProjectFiles files, List<FindingDraft> drafts)
    {
        // Numa revisão de commit a pasta de trabalho é de outra época: o que precisa do projeto inteiro fica de fora.
        var workingFiles = changes.Mode == ReviewModes.Commit ? null : files;
        foreach (var file in changes.Files.Where(file => file.Analyzable && InterfaceDetectors.IsScreenFile(file.Path)))
        {
            var lines = file.AddedLines.Where(line => !InterfaceDetectors.IsComment(line.Text)).ToList();
            if (lines.Count == 0) continue;
            var path = file.Path.Replace('\\', '/');
            var text = string.Join('\n', lines.Select(line => line.Text));
            if (usesKit)
            {
                ForeignIcons(file, lines, drafts);
                DecorativeIcon(file, lines, drafts);
            }
            UnnamedIconButton(file, lines, drafts);
            EagerRoute(file, text, lines, drafts);
            RoutesWithoutBoundary(file, path, lines, workingFiles, drafts);
            LoadingWithoutSkeleton(file, lines, drafts);
            FetchInEffect(file, lines, drafts);
            FixedWideElement(file, path, lines, drafts);
        }

        // Sessão, consulta e formulário moram também em arquivo sem JSX (service e hooks).
        foreach (var file in changes.Files.Where(file => file.Analyzable && IsSource(file.Path)))
        {
            var lines = file.AddedLines.Where(line => !InterfaceDetectors.IsComment(line.Text)).ToList();
            if (lines.Count == 0) continue;
            var path = file.Path.Replace('\\', '/');
            var content = workingFiles?.ReadText(path) ?? string.Join('\n', lines.Select(line => line.Text));
            SessionCacheKept(file, path, content, lines, workingFiles, drafts);
            PageWithoutPreviousData(file, content, lines, drafts);
            FormWithoutSchema(file, lines, drafts);
        }
    }

    private static bool IsSource(string path)
    {
        var normalized = path.Replace('\\', '/');
        return (InterfaceDetectors.IsScreenFile(normalized) || normalized.EndsWith(".ts", StringComparison.OrdinalIgnoreCase)) && !FileClassifier.IsTestPath(normalized)
               && !normalized.EndsWith(".d.ts", StringComparison.OrdinalIgnoreCase);
    }

    private static void SessionCacheKept(ChangedFile file, string path, string content, List<DiffLine> lines, IProjectFiles? files, List<FindingDraft> drafts)
    {
        if (files is null || lines.Find(line => SessionEnd().IsMatch(line.Text)) is not { } line || CacheCleanup().IsMatch(content)) return;
        var source = path.LastIndexOf("src/", StringComparison.Ordinal);
        var package = files.ReadText((source > 0 ? path[..source] : "") + "package.json");
        if (package?.Contains("@tanstack/react-query", StringComparison.Ordinal) != true) return;
        Add(drafts, ReviewRules.UiSessionCacheKept, file, line, "A sessão termina aqui e os dados guardados continuam no cache: quem entrar em seguida pode ver os da pessoa anterior. Chame clearSessionCache.", "ux-session-cache");
    }

    private static void PageWithoutPreviousData(ChangedFile file, string content, List<DiffLine> lines, List<FindingDraft> drafts)
    {
        if (KeepsPrevious().IsMatch(content)) return;
        for (var index = 0; index < lines.Count; index++)
        {
            if (!QueryCall().IsMatch(lines[index].Text)) continue;
            if (!PageParameter().IsMatch(string.Join('\n', lines.Skip(index).Take(6).Select(line => line.Text)))) continue;
            Add(drafts, ReviewRules.UiPageWithoutPreviousData, file, lines[index], "Consulta paginada sem os dados anteriores: a cada página a lista some e a tela pula. Passe placeholderData: keepPreviousData.", "ux-keep-previous");
            return;
        }
    }

    private static void FormWithoutSchema(ChangedFile file, List<DiffLine> lines, List<FindingDraft> drafts)
    {
        for (var index = 0; index < lines.Count; index++)
        {
            string call;
            // O tipo entre < > do componente genérico não é o fim da tag.
            if (lines[index].Text.Contains("<FormProvider", StringComparison.Ordinal))
                call = OpeningTag(lines.Select((line, at) => at == index ? line with { Text = GenericArgument().Replace(line.Text, "<FormProvider") } : line).ToList(), index);
            else if (FormHook().IsMatch(lines[index].Text)) call = string.Join('\n', lines.Skip(index).Take(8).Select(line => line.Text));
            else continue;
            if (Schema().IsMatch(call)) continue;
            Add(drafts, ReviewRules.UiFormWithoutSchema, file, lines[index], "Formulário sem esquema: a validação fica espalhada ou só no servidor. Valide por um schema (resolver) e mostre o erro no campo.", "ux-form-schema");
            return;
        }
    }

    private static void ForeignIcons(ChangedFile file, List<DiffLine> lines, List<FindingDraft> drafts)
    {
        if (lines.Find(line => ForeignIconImport().IsMatch(line.Text)) is not { } line) return;
        Add(drafts, ReviewRules.UiIconSet, file, line, "A tela importa ícones de outro conjunto; o projeto usa um só, o do @mariliz/ui-kit (o vocabulário está em " +
            $"{ExperienceRules.IconsFile}).", "ux-icon-set");
    }

    private static void DecorativeIcon(ChangedFile file, List<DiffLine> lines, List<FindingDraft> drafts)
    {
        if (lines.Find(line => IconInTitleOrLabel().IsMatch(line.Text)) is not { } line) return;
        Add(drafts, ReviewRules.UiIconSet, file, line, "Ícone enfeitando título ou rótulo de campo: ícone serve para ajudar a achar uma ação ou um destino, não para decorar.", "ux-icon-decorative");
    }

    private static void UnnamedIconButton(ChangedFile file, List<DiffLine> lines, List<FindingDraft> drafts)
    {
        for (var index = 0; index < lines.Count; index++)
        {
            if (!lines[index].Text.Contains("<IconButton", StringComparison.Ordinal)) continue;
            var element = OpeningTag(lines, index);
            if (AccessibleName().IsMatch(element)) continue;
            Add(drafts, ReviewRules.UiUnnamedIconButton, file, lines[index], "Botão só com ícone sem nome acessível: quem usa leitor de tela não sabe o que ele faz. Dê aria-label e uma dica (Tooltip).", "ux-icon-button-name");
            return;
        }
    }

    private static void EagerRoute(ChangedFile file, string text, List<DiffLine> lines, List<FindingDraft> drafts)
    {
        if (!text.Contains("<Route", StringComparison.Ordinal)) return;
        foreach (var line in lines)
        {
            if (ScreenImport().Match(line.Text) is not { Success: true } import) continue;
            var screen = import.Groups["names"].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault(name => Regex.IsMatch(text, $@"element=\{{\s*<{Regex.Escape(name)}[\s/>]"));
            if (screen is null) continue;
            Add(drafts, ReviewRules.UiEagerRoute, file, line, $"A tela {screen} é importada de uma vez para a rota: carregue com React.lazy e Suspense, para a primeira carga levar só a tela aberta.", "ux-route-lazy");
            return;
        }
    }

    private static void RoutesWithoutBoundary(ChangedFile file, string path, List<DiffLine> lines, IProjectFiles? files, List<FindingDraft> drafts)
    {
        if (files is null || lines.Find(line => line.Text.Contains("<Routes", StringComparison.Ordinal)) is not { } line) return;
        var source = path.LastIndexOf("src/", StringComparison.Ordinal);
        var root = source > 0 ? path[..source] : "";
        if (files.FileExists(root + ExperienceRules.ErrorBoundaryFile)) return;
        if (files.ReadText(path) is { } content && Boundary().IsMatch(content)) return;
        Add(drafts, ReviewRules.UiRouteWithoutBoundary, file, line, "Rotas sem fronteira de erro: uma exceção numa tela deixa a aplicação em branco. Envolva o conteúdo da rota numa fronteira com nova tentativa.", "ux-error-boundary");
    }

    private static void LoadingWithoutSkeleton(ChangedFile file, List<DiffLine> lines, List<FindingDraft> drafts)
    {
        // O indicador dentro do botão que está enviando é o certo: não há forma de página para desenhar.
        if (lines.Find(line => LooseLoading().IsMatch(line.Text) && !InButton().IsMatch(line.Text)) is not { } line) return;
        Add(drafts, ReviewRules.UiLoadingWithoutSkeleton, file, line, "Carregamento mostrado como indicador ou texto solto: quando a forma é conhecida, mostre o esqueleto (skeleton do kit ou do MUI); quando não é, o LoadingState com rótulo.", "ux-skeleton");
    }

    private static void FetchInEffect(ChangedFile file, List<DiffLine> lines, List<FindingDraft> drafts)
    {
        for (var index = 0; index < lines.Count; index++)
        {
            if (!lines[index].Text.Contains("useEffect(", StringComparison.Ordinal)) continue;
            var body = string.Join('\n', lines.Skip(index).Take(EffectWindow).Select(line => line.Text));
            var end = EffectEnd().Match(body);
            if (!DataFetch().IsMatch(end.Success ? body[..end.Index] : body)) continue;
            Add(drafts, ReviewRules.UiFetchInEffect, file, lines[index], "Dados do servidor buscados em useEffect: sem cache, sem cancelamento e sem estado de erro. Use uma consulta do TanStack Query no service da feature.", "ux-server-state");
            return;
        }
    }

    private static void FixedWideElement(ChangedFile file, string path, List<DiffLine> lines, List<FindingDraft> drafts)
    {
        if (("/" + path).EndsWith("/shared/ui/theme.tsx", StringComparison.Ordinal)) return;
        foreach (var line in lines)
        {
            if (!Styled().IsMatch(line.Text) || WideWidth().Match(line.Text) is not { Success: true } width) continue;
            if (int.Parse(width.Groups[1].Value, CultureInfo.InvariantCulture) <= NarrowWidth) continue;
            Add(drafts, ReviewRules.UiFixedWidth, file, line, $"Largura fixa de {width.Groups[1].Value}px: numa tela de {NarrowWidth}px a página rola para o lado. Dê o valor por breakpoint ({{ xs: '100%', md: {width.Groups[1].Value} }}) ou use maxWidth.", "ux-fixed-width");
            return;
        }
    }

    private static void Add(List<FindingDraft> drafts, string rule, ChangedFile file, DiffLine line, string message, string key) =>
        drafts.Add(new(rule, file.Path, line.NewNumber, ChangeDetectors.Excerpt(line.Text), EvidenceRelations.AddedLine, null, message, key));

    // A tag de abertura, mesmo quebrada em linhas: até o primeiro ">" que não seja de uma seta.
    private static string OpeningTag(List<DiffLine> lines, int start)
    {
        var text = lines[start].Text;
        for (var index = start + 1; index < lines.Count && index < start + 10 && !TagEnd().IsMatch(text); index++)
            text += "\n" + lines[index].Text;
        var end = TagEnd().Match(text);
        return end.Success ? text[..(end.Index + end.Length)] : text;
    }

    [GeneratedRegex(@"from\s+['""](@mui/icons-material|lucide-react|react-icons|@heroicons/|@phosphor-icons/|@tabler/icons|@fortawesome/)")]
    private static partial Regex ForeignIconImport();

    [GeneratedRegex(@"component=[""']h[1-6][""'][^\n]*<\w+Icon\b|<h[1-6][^>]*>[^\n]*<\w+Icon\b|\blabel=\{[^\n]*<\w+Icon\b")]
    private static partial Regex IconInTitleOrLabel();

    [GeneratedRegex(@"aria-label(ledby)?=|\btitle=|\{\.\.\.")]
    private static partial Regex AccessibleName();

    [GeneratedRegex(@"(?<![=-])>")]
    private static partial Regex TagEnd();

    [GeneratedRegex(@"^\s*import\s+(?:\{(?<names>[^}]+)\}|(?<names>[A-Z]\w*))\s*from\s*['""](?:@/|\.\.?/)(?:[^'""]*/)?(?:features|pages|screens)/")]
    private static partial Regex ScreenImport();

    [GeneratedRegex(@"ErrorBoundary|RouteBoundary|errorElement|componentDidCatch")]
    private static partial Regex Boundary();

    [GeneratedRegex(@"<CircularProgress\b|>\s*Carregando[^<{]*(\.\.\.|…)?\s*<|\?\s*['""]Carregando")]
    private static partial Regex LooseLoading();

    [GeneratedRegex(@"<(Loading)?(Icon)?Button\b|\b(start|end)Icon=")]
    private static partial Regex InButton();

    [GeneratedRegex(@"\n\s*\}\s*,\s*\[")]
    private static partial Regex EffectEnd();

    [GeneratedRegex(@"(?<![\w$.])(fetch|axios)(\.\w+)?\s*\(|\b(api|http|client)\.(get|post|put|patch|delete)\b|await\s+\w*(get|list|fetch|load|search)[A-Z]\w*\(")]
    private static partial Regex DataFetch();

    [GeneratedRegex(@"\b(sx|style)=|^\s*(min)?[wW]idth:")]
    private static partial Regex Styled();

    [GeneratedRegex(@"\bfunction\s+(logout|logOut|signOut|logoff)\b|\b(const|let)\s+(logout|logOut|signOut|logoff)\s*=|\bstatus(Code)?\s*[!=]==?\s*401\b")]
    private static partial Regex SessionEnd();

    [GeneratedRegex(@"clearSessionCache|clearApiKey\(|queryClient\.(clear|removeQueries|resetQueries)\b")]
    private static partial Regex CacheCleanup();

    [GeneratedRegex(@"\buseQuery\s*(<[^(]*>)?\(")]
    private static partial Regex QueryCall();

    [GeneratedRegex(@"\b(page|pageIndex|pageNumber)\b")]
    private static partial Regex PageParameter();

    [GeneratedRegex(@"placeholderData|keepPreviousData")]
    private static partial Regex KeepsPrevious();

    [GeneratedRegex(@"\buseForm\s*(<[^(]*>)?\(")]
    private static partial Regex FormHook();

    [GeneratedRegex(@"<FormProvider\s*<(?:[^<>]|<[^<>]*>)*>")]
    private static partial Regex GenericArgument();

    [GeneratedRegex(@"\bresolver\b|\{\s*\.\.\.")]
    private static partial Regex Schema();

    [GeneratedRegex(@"(?<![\w$-])(?:min)?[wW]idth:\s*['""]?(\d{3,4})(?:px)?['""]?(?![\d%\w])")]
    private static partial Regex WideWidth();
}
