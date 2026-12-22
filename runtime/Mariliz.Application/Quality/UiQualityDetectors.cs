using System.Globalization;
using System.Text.RegularExpressions;
using Mariliz.Application.Design;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Quality;

/// <summary>
/// A qualidade visual e de uso que o motor consegue ver no diff quando o design system é o kit: tema decidido e aplicado, nada do kit
/// reescrito, proporção, espaçamento, estados e campos que se explicam. São padrões de texto, não a tela desenhada: cada achado é um ponto
/// a conferir. O inventário vem do kit instalado, para a lista não envelhecer.
/// </summary>
internal static partial class UiQualityDetectors
{
    // Acima disto de propriedades de espaçamento numa tela, o respiro está sendo decidido tela a tela.
    private const int LooseSpacingLimit = 4;
    private const int RowWindow = 12;
    // Largura útil ao lado do menu numa tela de 1366px: colunas fixas acima disto obrigam a rolar para o lado.
    private const int TableWidthBudget = 1100;

    // Peças de layout e o menu suspenso do MUI: o kit pode até exportar o mesmo nome, mas usá-las do MUI não é reescrever o kit.
    private static readonly HashSet<string> MuiPrimitives = new(StringComparer.Ordinal) { "Box", "Stack", "Grid", "Typography", "Container", "Paper", "Divider", "Menu", "MenuItem" };

    // O mesmo papel com outro nome no kit.
    private static readonly Dictionary<string, string> KitNames = new(StringComparer.Ordinal)
    {
        ["Dialog"] = "Modal", ["Breadcrumbs"] = "Breadcrumb", ["Select"] = "SelectField", ["Tabs"] = "TabBar", ["Tab"] = "TabItem"
    };

    public static void Run(ChangeSet changes, InterfaceDecision decision, IProjectFiles files, List<FindingDraft> drafts, List<string> limitations)
    {
        var screens = changes.Files.Where(file => file.Analyzable && InterfaceDetectors.IsScreenFile(file.Path)).ToList();
        var theme = decision.Theme is { ChosenByPerson: true } chosen ? chosen : null;
        // Numa revisão de commit a pasta de trabalho é de outra época: o que precisa do arquivo inteiro fica de fora.
        var workingFiles = changes.Mode == ReviewModes.Commit ? null : files;

        var markup = screens.FirstOrDefault(InterfaceDetectors.HasMarkup);
        if (theme is null && markup is not null)
            drafts.Add(new(ReviewRules.UiThemeNotChosen, markup.Path, null, markup.Path, EvidenceRelations.ChangedFile, null,
                "As telas mudaram e o desenho não tem um tema escolhido pela pessoa (designSystem.theme em interface.json): o app sai com as cores do padrão do kit.", "ui-theme-choice"));
        if (theme is not null) ThemeNotApplied(changes, theme, workingFiles, drafts);

        var inventory = screens.Count > 0 ? UiKitInventory.Read(files, screens.Select(file => file.Path)) : null;
        foreach (var file in screens)
        {
            var lines = file.AddedLines.Where(line => !InterfaceDetectors.IsComment(line.Text)).ToList();
            var code = new Chunk(lines);
            var path = file.Path.Replace('\\', '/');
            LooseColor(file, path, lines, drafts);
            KitReimplemented(file, code, lines, inventory, drafts, limitations);
            MenuInDrawer(file, code, drafts);
            Proportion(file, path, lines, drafts);
            LoneField(file, code, lines, drafts);
            Table(file, code, lines, drafts);
            WithoutSkipLink(file, path, lines, workingFiles, drafts);
            UnboundedContent(file, path, lines, workingFiles, drafts);
            LooseSpacing(file, path, lines, drafts);
            LooseFeedback(file, code, inventory, drafts);
            UnexplainedAddress(file, lines, drafts);
        }
    }

    private static void ThemeNotApplied(ChangeSet changes, InterfaceTheme theme, IProjectFiles? files, List<FindingDraft> drafts)
    {
        foreach (var file in changes.Files.Where(file => file.Analyzable && !FileClassifier.IsTestPath(file.Path)))
        {
            var bare = file.AddedLines.FirstOrDefault(line => !InterfaceDetectors.IsComment(line.Text) && (BareProvider().IsMatch(line.Text) || DefaultThemeImport().IsMatch(line.Text)));
            if (bare is not null)
            {
                drafts.Add(new(ReviewRules.UiThemeNotApplied, file.Path, bare.NewNumber, ChangeDetectors.Excerpt(bare.Text), EvidenceRelations.AddedLine, null,
                    $"A pessoa escolheu o tema \"{theme.Name}\", mas a linha usa o tema padrão do kit (Provider sem theme, ou os temas light e dark do pacote).", "ui-theme-default"));
                continue;
            }
            var created = file.AddedLines.FirstOrDefault(line => line.Text.Contains("initializeTheme(", StringComparison.Ordinal) && !InterfaceDetectors.IsComment(line.Text));
            if (created is null || files?.ReadText(file.Path.Replace('\\', '/')) is not { } content) continue;
            if (!content.Contains(theme.Light.Primary, StringComparison.OrdinalIgnoreCase))
                drafts.Add(new(ReviewRules.UiThemeNotApplied, file.Path, created.NewNumber, ChangeDetectors.Excerpt(created.Text), EvidenceRelations.AddedLine, null,
                    $"O arquivo monta o tema sem a cor de marca escolhida ({theme.Light.Primary}) do tema \"{theme.Name}\".", "ui-theme-color"));
            else if (theme.Mode != ThemeModes.Light && !ColorScheme().IsMatch(content))
                drafts.Add(new(ReviewRules.UiThemeNotApplied, file.Path, created.NewNumber, ChangeDetectors.Excerpt(created.Text), EvidenceRelations.AddedLine, null,
                    "O tema tem modo escuro e não declara color-scheme: barra de rolagem e controles nativos ficam claros sobre o fundo escuro.", "ui-color-scheme"));
        }
    }

    private static void LooseColor(ChangedFile file, string path, List<DiffLine> lines, List<FindingDraft> drafts)
    {
        var name = FileClassifier.Name(path);
        if (ArtworkName().IsMatch(name) || ("/" + path).Contains("/icons/", StringComparison.OrdinalIgnoreCase) || ("/" + path).Contains("/theme/", StringComparison.OrdinalIgnoreCase)) return;
        var line = lines.FirstOrDefault(line => ColorLiteral().IsMatch(line.Text));
        if (line is not null)
            drafts.Add(new(ReviewRules.UiLooseColor, file.Path, line.NewNumber, ChangeDetectors.Excerpt(line.Text), EvidenceRelations.AddedLine, null,
                $"A tela escreve a cor direto no código; a cor vem do tema (sx com a paleta ou useTheme), que mora em {UiKitGuidance.ThemeFile}.", "ui-loose-color"));
    }

    private static void KitReimplemented(ChangedFile file, Chunk code, List<DiffLine> lines, UiKitInventory? inventory, List<FindingDraft> drafts, List<string> limitations)
    {
        var imports = new List<(string Name, int Index)>();
        foreach (Match match in MuiNamedImport().Matches(code.Text))
            foreach (var part in match.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (!part.StartsWith("type ", StringComparison.Ordinal))
                    imports.Add((part.Split(' ', 2)[0], match.Index));
        imports.AddRange(MuiDefaultImport().Matches(code.Text).Select(match => (match.Groups[1].Value, match.Index)));
        var menu = lines.FirstOrDefault(line => line.Text.Contains("<ListItemButton", StringComparison.Ordinal));
        var navigates = menu is not null && lines.Any(line => Navigates().IsMatch(line.Text));
        if (imports.Count == 0 && !navigates) return;
        if (inventory is null)
        {
            limitations.Add($"O {DesignSystemChoices.KitPackage} não está instalado: não deu para conferir se a tela reescreve um componente que o kit já tem (QR-UI-014).");
            return;
        }

        var repeated = imports
            .Where(item => !MuiPrimitives.Contains(item.Name))
            .Select(item => (item.Name, Kit: KitNames.GetValueOrDefault(item.Name, item.Name), item.Index))
            .Where(item => inventory.Has(item.Kit))
            .ToList();
        if (repeated.Count > 0)
        {
            var line = code.LineAt(repeated[0].Index);
            var list = string.Join(", ", repeated.Select(item => item.Name == item.Kit ? item.Name : $"{item.Name} (no kit: {item.Kit})").Distinct(StringComparer.Ordinal));
            drafts.Add(new(ReviewRules.UiKitReimplemented, file.Path, line.NewNumber, ChangeDetectors.Excerpt(line.Text), EvidenceRelations.AddedLine, null,
                $"Importa do @mui/material o que o kit instalado (versão {inventory.Version}) já exporta: {list}.", "ui-kit-duplicate"));
        }
        if (navigates && inventory.Has("Menu"))
            drafts.Add(new(ReviewRules.UiKitReimplemented, file.Path, menu!.NewNumber, ChangeDetectors.Excerpt(menu.Text), EvidenceRelations.AddedLine, null,
                "Menu de navegação montado à mão com a lista do MUI, mas o kit instalado exporta o Menu (recolhível, com ícones, submenu e saída).", "ui-handmade-menu"));
    }

    private static void MenuInDrawer(ChangedFile file, Chunk code, List<FindingDraft> drafts)
    {
        if (!KitMenuImport().IsMatch(code.Text) || DrawerWithMenu().Match(code.Text) is not { Success: true } match) return;
        var line = code.LineAt(match.Index);
        drafts.Add(new(ReviewRules.UiKitReimplemented, file.Path, line.NewNumber, ChangeDetectors.Excerpt(line.Text), EvidenceRelations.AddedLine, null,
            "O Menu do kit dentro de um Drawer: ele já traz a própria gaveta e sobrepõe o cabeçalho, com um botão de recolher sem efeito. Em tela estreita, liste os destinos na gaveta.", "ui-menu-in-drawer"));
    }

    // Um formulário de um campo só: fora do ControlRow ele se estica na largura inteira e o botão cai para a linha de baixo.
    private static void LoneField(ChangedFile file, Chunk code, List<DiffLine> lines, List<FindingDraft> drafts)
    {
        if (!FormElement().IsMatch(code.Text) || !code.Text.Contains("type=\"submit\"", StringComparison.Ordinal) || NarrowContainer().IsMatch(code.Text)) return;
        var fields = lines.Where(line => InputElement().IsMatch(line.Text)).Take(2).ToList();
        if (fields.Count != 1) return;
        drafts.Add(new(ReviewRules.UiUnevenProportion, file.Path, fields[0].NewNumber, ChangeDetectors.Excerpt(fields[0].Text), EvidenceRelations.AddedLine, null,
            "Formulário de um campo sem ControlRow nem largura máxima: o campo se estica na tela inteira e o botão vai para a linha de baixo.", "ui-lone-field"));
    }

    private static void Table(ChangedFile file, Chunk code, List<DiffLine> lines, List<FindingDraft> drafts)
    {
        if (!code.Text.Contains("headerName", StringComparison.Ordinal)) return;
        var cut = lines.FirstOrDefault(line => Truncation().IsMatch(line.Text));
        if (cut is not null)
        {
            drafts.Add(new(ReviewRules.UiUnevenProportion, file.Path, cut.NewNumber, ChangeDetectors.Excerpt(cut.Text), EvidenceRelations.AddedLine, null,
                "Tabela que corta o texto com reticências: a pessoa não lê o conteúdo. Deixe quebrar linha e dê mais espaço à coluna (flex).", "ui-table-cut"));
            return;
        }
        // Largura em sx ou style é de outra peça da tela, não de coluna.
        var widths = lines.Where(line => !Styled().IsMatch(line.Text)).SelectMany(line => FixedWidth().Matches(line.Text).Select(match => (Line: line, Width: int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)))).ToList();
        var total = widths.Sum(item => item.Width);
        if (total <= TableWidthBudget) return;
        drafts.Add(new(ReviewRules.UiUnevenProportion, file.Path, widths[0].Line.NewNumber, ChangeDetectors.Excerpt(widths[0].Line.Text), EvidenceRelations.AddedLine, null,
            $"Colunas de largura fixa somam {total}px: em tela de 1366px a tabela rola para o lado. Use flex com minWidth.", "ui-table-width"));
    }

    private static void WithoutSkipLink(ChangedFile file, string path, List<DiffLine> lines, IProjectFiles? files, List<FindingDraft> drafts)
    {
        if (!ShellName().IsMatch(path) && !InterfaceDetectors.IsEntry(path)) return;
        var main = lines.FirstOrDefault(line => MainElement().IsMatch(line.Text));
        if (main is null) return;
        var content = files?.ReadText(path) ?? string.Join('\n', lines.Select(line => line.Text));
        if (!NavigationElement().IsMatch(content) || SkipLink().IsMatch(content)) return;
        drafts.Add(new(ReviewRules.UiShellWithoutSkipLink, file.Path, main.NewNumber, ChangeDetectors.Excerpt(main.Text), EvidenceRelations.AddedLine, null,
            "A casca tem navegação e conteúdo principal sem um atalho para pular o menu: quem usa teclado atravessa todos os itens a cada tela.", "ui-skip-link"));
    }

    private static void Proportion(ChangedFile file, string path, List<DiffLine> lines, List<FindingDraft> drafts)
    {
        if (!lines.Any(line => line.Text.Contains("<ControlRow", StringComparison.Ordinal)))
        {
            var row = UnevenRow(lines);
            if (row is not null)
                drafts.Add(new(ReviewRules.UiUnevenProportion, file.Path, row.NewNumber, ChangeDetectors.Excerpt(row.Text), EvidenceRelations.AddedLine, null,
                    "Campo e botão dividem a linha sem o ControlRow do modelo de página: o campo do kit tem 56px de altura e o botão não, e os dois saem desalinhados.", "ui-control-row"));
        }
        var filtering = FilterName().IsMatch(path) || lines.Any(line => FilterName().IsMatch(line.Text));
        if (!filtering) return;
        for (var index = 0; index < lines.Count; index++)
        {
            if (!KitSelect().IsMatch(lines[index].Text) || Element(lines, index).Contains("fullWidth={false}", StringComparison.Ordinal)) continue;
            drafts.Add(new(ReviewRules.UiUnevenProportion, file.Path, lines[index].NewNumber, ChangeDetectors.Excerpt(lines[index].Text), EvidenceRelations.AddedLine, null,
                "Seleção de filtro sem fullWidth={false}: ela se estica pela largura inteira da tela.", "ui-stretched-filter"));
            return;
        }
    }

    // Um campo e um botão próximos, dentro de um contêiner em linha aberto logo acima.
    private static DiffLine? UnevenRow(List<DiffLine> lines)
    {
        foreach (var field in lines.Where(line => InputElement().IsMatch(line.Text)))
        {
            var button = lines.Find(line => line.Text.Contains("<Button", StringComparison.Ordinal) && Math.Abs(Number(line) - Number(field)) <= RowWindow);
            if (button is null) continue;
            var first = Math.Min(Number(field), Number(button));
            if (lines.Any(line => Number(line) <= first && Number(line) >= first - 4 && RowContainer().IsMatch(line.Text))) return field;
        }
        return null;
    }

    private static int Number(DiffLine line) => line.NewNumber ?? 0;

    private static void UnboundedContent(ChangedFile file, string path, List<DiffLine> lines, IProjectFiles? files, List<FindingDraft> drafts)
    {
        if (!ShellName().IsMatch(path) && !InterfaceDetectors.IsEntry(path)) return;
        var main = lines.FirstOrDefault(line => MainElement().IsMatch(line.Text));
        if (main is null) return;
        var content = files?.ReadText(path) ?? string.Join('\n', lines.Select(line => line.Text));
        if (WidthLimit().IsMatch(content)) return;
        var source = path.LastIndexOf("src/", StringComparison.Ordinal);
        var root = source > 0 ? path[..source] : "";
        if (files is not null && files.DirectoryExists(root + UiKitGuidance.PageModelFolder)) return;
        drafts.Add(new(ReviewRules.UiUnboundedContent, file.Path, main.NewNumber, ChangeDetectors.Excerpt(main.Text), EvidenceRelations.AddedLine, null,
            "O conteúdo principal não tem largura máxima e o projeto não tem o modelo de página: em tela larga tudo se estica de ponta a ponta.", "ui-content-width"));
    }

    private static void LooseSpacing(ChangedFile file, string path, List<DiffLine> lines, List<FindingDraft> drafts)
    {
        var rooted = "/" + path;
        if (rooted.Contains("/shared/", StringComparison.OrdinalIgnoreCase) || rooted.Contains("/layout/", StringComparison.OrdinalIgnoreCase)) return;
        var declared = lines.SelectMany(line => Spacing().Matches(line.Text).Select(match => (Line: line, Value: match.Groups[1].Value.Trim('\'', '"')))).ToList();
        if (declared.Count == 0) return;
        var offScale = declared.FirstOrDefault(item => item.Value is not ("0" or "1" or "2" or "3" or "4"));
        if (offScale.Line is null && declared.Count < LooseSpacingLimit) return;
        var first = offScale.Line ?? declared[0].Line;
        drafts.Add(new(ReviewRules.UiLooseSpacing, file.Path, first.NewNumber, ChangeDetectors.Excerpt(first.Text), EvidenceRelations.AddedLine, null,
            $"A tela define o próprio espaçamento ({declared.Count} valor(es){(offScale.Line is null ? "" : ", com valor fora da escala 1 a 4")}); o respiro vem do modelo de página.", "ui-loose-spacing"));
    }

    private static void LooseFeedback(ChangedFile file, Chunk code, UiKitInventory? inventory, List<FindingDraft> drafts)
    {
        if (inventory is not null && !inventory.Has("ErrorState")) return;
        var match = ErrorText().Match(code.Text);
        var empty = false;
        if (!match.Success)
        {
            match = EmptyText().Match(code.Text);
            empty = true;
        }
        if (!match.Success) return;
        var line = code.LineAt(match.Index);
        drafts.Add(new(ReviewRules.UiLooseFeedback, file.Path, line.NewNumber, ChangeDetectors.Excerpt(line.Text), EvidenceRelations.AddedLine, null,
            $"{(empty ? "Resultado vazio" : "Erro")} mostrado como texto solto; use {(empty ? "EmptyState" : "ErrorState ou Alert")} do kit, com o próximo passo.", "ui-loose-feedback"));
    }

    private static void UnexplainedAddress(ChangedFile file, List<DiffLine> lines, List<FindingDraft> drafts)
    {
        for (var index = 0; index < lines.Count; index++)
        {
            if (!InputElement().IsMatch(lines[index].Text)) continue;
            var element = Element(lines, index);
            if (!AddressField().IsMatch(element) || element.Contains("helperText", StringComparison.Ordinal) || RequiredProp().IsMatch(element)) continue;
            drafts.Add(new(ReviewRules.UiUnexplainedAddress, file.Path, lines[index].NewNumber, ChangeDetectors.Excerpt(lines[index].Text), EvidenceRelations.AddedLine, null,
                "Campo opcional de endereço sem helperText: a pessoa não sabe quando deixá-lo vazio nem o formato, e um valor errado só aparece como falha de conexão.", "ui-optional-address"));
            return;
        }
    }

    // O elemento JSX que começa na linha, mesmo quebrado em várias: até o fechamento da tag, sem confundir com a seta de uma função.
    private static string Element(List<DiffLine> lines, int start)
    {
        var text = lines[start].Text;
        for (var index = start + 1; index < lines.Count && index < start + 15 && !ElementEnd().IsMatch(text); index++)
            text += "\n" + lines[index].Text;
        var end = ElementEnd().Match(text);
        return end.Success ? text[..(end.Index + end.Length)] : text;
    }

    // As linhas adicionadas juntas, para padrões que o formatador quebra em várias, sem perder o número de cada uma.
    private sealed class Chunk(List<DiffLine> lines)
    {
        public string Text { get; } = string.Join('\n', lines.Select(line => line.Text));

        public DiffLine LineAt(int index) => lines[Text.AsSpan(0, index).Count('\n')];
    }

    [GeneratedRegex(@"colorScheme|color-scheme|enableColorScheme")]
    private static partial Regex ColorScheme();

    [GeneratedRegex(@"import\s*\{[^}]*(?<![\w$])Menu(?![\w$])[^}]*\}\s*from\s*['""]@mariliz/ui-kit['""]")]
    private static partial Regex KitMenuImport();

    [GeneratedRegex(@"<Drawer\b(?:(?!</Drawer>)[\s\S])*?<Menu[\s/>]")]
    private static partial Regex DrawerWithMenu();

    [GeneratedRegex(@"<(FormProvider|form)\b|component=""form""")]
    private static partial Regex FormElement();

    [GeneratedRegex(@"<(ControlRow|Modal|Drawer)\b|maxWidth|max-width")]
    private static partial Regex NarrowContainer();

    [GeneratedRegex(@"textOverflow:\s*['""]ellipsis['""]|<Typography\b[^>]*\bnoWrap\b")]
    private static partial Regex Truncation();

    [GeneratedRegex(@"(?<![\w$])width:\s*(\d{2,4})(?![\d%])")]
    private static partial Regex FixedWidth();

    [GeneratedRegex(@"\b(sx|style)=")]
    private static partial Regex Styled();

    [GeneratedRegex(@"href=\{?\s*[""'`]#|SkipLink|skip-link")]
    private static partial Regex SkipLink();

    [GeneratedRegex(@"<(Menu|SideMenu|Sidebar)[\s/>]|component=[""']nav[""']|<nav[\s>]")]
    private static partial Regex NavigationElement();

    [GeneratedRegex(@"<Provider\s*(cssBaseline(=\{\w+\})?\s*)?>")]
    private static partial Regex BareProvider();

    [GeneratedRegex(@"import\s*\{[^}]*(?<![\w$])(light|dark)(?![\w$])[^}]*\}\s*from\s*['""]@mariliz/ui-kit['""]")]
    private static partial Regex DefaultThemeImport();

    [GeneratedRegex(@"(?<![\w-])(color|bgcolor|background(Color)?|border(Color|Top|Bottom|Left|Right)?|boxShadow|fill|stroke|outline(Color)?)\s*[:=]\s*\{?\s*['""`][^'""`]*(#(?:[0-9a-fA-F]{8}|[0-9a-fA-F]{6}|[0-9a-fA-F]{3})\b|rgba?\(|hsla?\()")]
    private static partial Regex ColorLiteral();

    [GeneratedRegex(@"icon|logo|illustration|ilustra", RegexOptions.IgnoreCase)]
    private static partial Regex ArtworkName();

    [GeneratedRegex(@"import\s*\{([^}]*)\}\s*from\s*['""]@mui/material['""]")]
    private static partial Regex MuiNamedImport();

    [GeneratedRegex(@"import\s+([A-Z]\w*)\s+from\s*['""]@mui/material/\w+['""]")]
    private static partial Regex MuiDefaultImport();

    [GeneratedRegex(@"\b(href|to)=|component=\{\w*Link\}|\bnavigate\(")]
    private static partial Regex Navigates();

    [GeneratedRegex(@"filter|filtro", RegexOptions.IgnoreCase)]
    private static partial Regex FilterName();

    [GeneratedRegex(@"<(SelectField|SelectFormField)\b")]
    private static partial Regex KitSelect();

    [GeneratedRegex(@"<(TextField|TextFormField|TextInput|SelectField|SelectFormField|Select|Autocomplete|AutocompleteField)\b")]
    private static partial Regex InputElement();

    [GeneratedRegex(@"display:\s*['""](inline-)?flex['""](?!.*column)|direction=""row""|flexDirection:\s*['""]row['""]|direction=\{\{[^}]*['""]row['""]|<Stack\s[^>]*\brow\b")]
    private static partial Regex RowContainer();

    [GeneratedRegex(@"layout|shell|(^|/)app\.(t|j)sx$", RegexOptions.IgnoreCase)]
    private static partial Regex ShellName();

    [GeneratedRegex(@"component=[""']main[""']|<main[\s>]")]
    private static partial Regex MainElement();

    [GeneratedRegex(@"maxWidth|<Container\b|PageWidth|PageContainer|max-width")]
    private static partial Regex WidthLimit();

    [GeneratedRegex(@"(?<![\w$.-])(?:p|px|py|pt|pb|pl|pr|m|mx|my|mt|mb|ml|mr|gap|rowGap|columnGap|padding|margin|(?:padding|margin)(?:Top|Bottom|Left|Right))\s*:\s*(-?\d+(?:\.\d+)?|['""]-?\d+(?:\.\d+)?(?:px|rem|em)?(?:\s+-?\d+(?:\.\d+)?(?:px|rem|em)?)*['""])")]
    private static partial Regex Spacing();

    [GeneratedRegex(@"<Typography\b[^<>]*\bcolor=\{?[""']error(\.main)?[""']|\b\w*(?:[eE]rror|[eE]rro)\w*(?:\.message)?\s*(?:&&|\?)\s*\(?\s*<(?:Typography|p|span|div)\b")]
    private static partial Regex ErrorText();

    [GeneratedRegex(@"(?:\.length\s*(?:===?\s*0|<\s*1)|![\w.?]+\.length\b)\s*(?:&&|\?)\s*\(?\s*<(?:Typography|p|span|div)\b")]
    private static partial Regex EmptyText();

    [GeneratedRegex(@"(?:\b(?:name|id|label)=\{?\s*[""'`][^""'`]*|\bregister\(\s*[""']\w*)(?:url|uri\b|servidor|server|host|endpoint)", RegexOptions.IgnoreCase)]
    private static partial Regex AddressField();

    [GeneratedRegex(@"(?<![\w$.])required(?!=\{false\})(?![\w$])")]
    private static partial Regex RequiredProp();

    [GeneratedRegex(@"/>|(?<![=-])>\s*(\n|$)")]
    private static partial Regex ElementEnd();
}
