using System.Text;

namespace Mariliz.Application.Design;

/// <summary>
/// O que o agente de código recebe sobre a interface: a regra do Harness (inglês, como as demais) e as restrições do brief da tarefa
/// (português). Os dois saem da mesma decisão de design system, para não divergirem; o juiz de interface cobra o mesmo que o texto pede.
/// </summary>
internal static class UiKitGuidance
{
    public const string RuleCodes = "QR-UI-001 to QR-UI-004 and QR-UI-011 to QR-UI-020";

    /// <summary>Onde o tema do produto mora no código: o único arquivo com cor escrita.</summary>
    public const string ThemeFile = "src/shared/ui/theme.ts";

    /// <summary>A pasta do modelo de página que toda tela usa.</summary>
    public const string PageModelFolder = "src/shared/ui/page";

    /// <summary>As notas da regra de padrões React: o que o agente faz na interface, conforme a decisão do projeto.</summary>
    /// <param name="decision">A decisão gravada em Da ideia ao projeto; nula quando o projeto não tem.</param>
    /// <param name="kitDetected">O pacote do kit está nas dependências do projeto.</param>
    /// <param name="projectExists">O projeto já tem código React (e não só uma stack planejada).</param>
    /// <param name="inventory">O que o kit instalado exporta; nulo quando o pacote não está instalado.</param>
    public static IReadOnlyList<string> RuleNotes(InterfaceDecision? decision, bool kitDetected, bool projectExists, UiKitInventory? inventory = null)
    {
        if (decision is { UsesKit: true } || decision is null && kitDetected) return [KitRule(decision, inventory)];
        if (decision is { Choice: DesignSystemChoices.Other }) return [OtherIdentityRule(decision)];
        if (decision is { Choice: DesignSystemChoices.None }) return [Common("No design system was chosen for this project (reason: " + (decision.Reason.Length == 0 ? "not recorded" : decision.Reason) + ")")];
        return projectExists ? [AvailableRule()] : [NewProjectRule()];
    }

    private static string KitRule(InterfaceDecision? decision, UiKitInventory? inventory)
    {
        var text = new StringBuilder();
        text.Append("## User interface: `@mariliz/ui-kit`\n\n");
        text.Append(decision is null
            ? "This project already depends on `@mariliz/ui-kit` (the Organization's design system: MUI 9 and Emotion, MIT, public on npm). Build UI with it.\n\n"
            : "The project's recorded design-system decision is `@mariliz/ui-kit` (the Organization's design system: MUI 9 and Emotion, MIT, public on npm). " +
              "Build UI with it; do not replace the decision with hand-made HTML and CSS.\n\n");
        text.Append("- Wrap the app once in `Provider`: it applies the theme and the MUI `CssBaseline`. Use `<Provider cssBaseline={false}>` only if the app already has its own reset.\n");
        text.Append("- With React Router (or another router), build the theme with `initializeTheme({ overrides })` and give `MuiLink` and `MuiButtonBase` a `LinkBehavior` ");
        text.Append("(a forwarded `RouterLink` with `to={href}`), then `<Provider theme={theme}>`. Use `@mariliz/ui-kit/next` only in Next.js.\n");
        text.Append("- Load the Lato font in the app (for example `@fontsource/lato`): the kit does not bundle it.\n");
        text.Append("- Use the kit's components instead of raw `<button>`, `<input>`, `<select>`, `<textarea>`, `<table>` and hand-styled `<a>`: `Button`, `TextFormField`, ");
        text.Append("`SelectFormField`, `CheckboxFormField`, `AutocompleteField`, `Link`, and the MUI `DataGrid` for tabular data. Before building a component, search the kit with `spock_search_project`; do not copy its code.\n");
        text.Append("- Forms use `FormProvider` with `resolver={zodResolver(schema)}` (`@hookform/resolvers/zod`) and the `zod` schema the project already has for the data; ");
        text.Append("error messages go in the field's helper text, which the kit ties to the input for screen readers.\n");
        text.Append("- Colors, spacing, typography and radius come from the theme (`sx`, `useTheme`): no hex colors or ad hoc CSS for what the theme covers. Light and dark themes both must work.\n");
        text.Append("- The kit does not provide routing, data fetching or anything it does not export: use the libraries the project already has and style them with the theme.\n\n");
        AppendInventory(text, inventory);
        AppendPieces(text);
        AppendTheme(text, decision?.Theme);
        AppendPageModel(text);
        AppendNavigation(text);
        AppendScreenCheck(text);
        text.Append(ExperienceRules.EnglishIcons).Append('\n');
        text.Append(Common(null));
        return text.ToString();
    }

    private static void AppendInventory(StringBuilder text, UiKitInventory? inventory)
    {
        text.Append("### Use what the kit already has\n\n");
        if (inventory is null)
            text.Append("Before building any component, read what the installed kit exports (`node_modules/@mariliz/ui-kit/dist/index.d.ts`). ");
        else
            text.Append($"The installed kit (version {inventory.Version}) exports: ").Append(string.Join(", ", inventory.Components)).Append(". ");
        text.Append("Do not rebuild any of them and do not import the same component from `@mui/material`. Navigation is the kit's `Menu` (collapsible, icons, submenu, logout), ");
        text.Append("not a hand-made MUI `List`; a confirmation or a short form is `Modal`, a side panel is `Drawer`, feedback is `ErrorState`, `EmptyState`, `LoadingState` or `Alert`. ");
        text.Append("The `Menu` paper is fixed and takes no width: offset the content by the width it reports in `drawerWidthMain` (before 0.11.4 that value differs from the paper: measure it there) ");
        text.Append("and keep its wrapper out of the layout flow (`position: 'absolute'`). Do not restyle its items, and do not put the `Menu` inside a `Drawer`: it brings its own.\n\n");
        text.Append("Tabs are the kit's `TabBar`, never the MUI `Tabs`: `<TabBar variant=\"scrollable\" aria-label=\"…\" pathname={location.pathname} tabs={[{ label, href }]}>` with one child per tab, in the same order ");
        text.Append("(only the child of the active tab is rendered). Always pass `variant=\"scrollable\"`: the kit's default (`standard`) hides what does not fit, so on a phone the last tabs cannot be reached. ");
        text.Append("Each tab is an address, so give each view its own route and, when the breadcrumb is built from `src/shared/layout/navigation.ts`, register its label in `pageLabels` there, or the breadcrumb shows the address. ");
        text.Append("`DataTable` already brings Portuguese pagination from the theme: ");
        text.Append("do not pass `labelRowsPerPage` or `localeText`, which replace the whole translation and bring the rest back in English.\n\n");
    }

    // O que o esqueleto já traz: sem dizer, cada tarefa escreve a própria tabela paginada, gaveta e confirmação, e o orçamento acaba antes das telas.
    private static void AppendPieces(StringBuilder text)
    {
        text.Append("### Use the pieces the project already has\n\n");
        text.Append("A project created by Spock ships these under `src/shared/`: when they exist, build every screen with them and never write a second version.\n\n");
        text.Append("- List: `useListParams(['search'])` (`ui/list/use-list-params`) keeps page, page size and filters in the URL; `ListTable` (`ui/list/list-table`) takes the `useQuery` result and handles server ");
        text.Append("pagination, loading, empty and error; `FilterBar` (`ui/list/filter-bar`) is the filter line, or a side panel with `drawer`.\n");
        text.Append("- Row actions: `actionsColumn` (`ui/page/columns`), one icon button per action. A text button inside a cell breaks in two lines on a phone.\n");
        text.Append("- Detail: `DetailDrawer` (`ui/detail/detail-drawer`). Confirmation: `ConfirmDialog` and `ActionBar` (`ui/confirm/`).\n");
        text.Append("- Codes: what the API returns as a code or enum is never written on screen: `codeLabel` (`labels/code-labels`), with the Portuguese label filled in for every code, also in filter and form options.\n");
        text.Append("- Required identifier (tenant, company): when `context/` exists, the header already switches it and `RequireContext` asks for it; calls read it with `getContextId()`. Do not build another selector.\n");
        text.Append("- The kit's `SelectField` and `SelectFormField` take their options from the `options` prop (`[{ label, value }]`): `MenuItem` children are ignored and the list opens empty.\n\n");
    }

    private static void AppendTheme(StringBuilder text, InterfaceTheme? theme)
    {
        text.Append("### Theme\n\n");
        text.Append($"- One theme file (`{ThemeFile}`) holds every color, radius and density, applied with `initializeTheme({{ mode, overrides }})`; screens use palette keys, never a hex or rgb value.\n");
        text.Append("- The palette covers every key the kit reads (`primary`, `secondary`, `neutral`, `brand`, `background`, `text`, `divider`, `action`, status colors), so no default color of the kit is left over.\n");
        text.Append("- Declare `color-scheme` (`MuiCssBaseline` styleOverrides on `html`), or scrollbars and native controls stay light in the dark theme.\n");
        text.Append("- A test asserts 4.5:1 contrast for the text pairs in both themes and that no other file declares a color.\n");
        text.Append("- The kit merges `overrides` into the theme it already built: pass `spacing` as the function (`createTheme({ spacing: N }).spacing`), never as a number, which erases `theme.spacing` and blanks the app.\n");
        text.Append("- Screen tests render inside the app provider (the real theme), not a bare `Provider`.\n\n");
        if (theme is null)
        {
            text.Append("The person has **not chosen** the theme yet. Do not invent colors, radius or density: keep the kit default in one theme file ");
            text.Append($"(`{ThemeFile}`) and ask the person to choose it in Da ideia ao projeto, step Arquitetura, showing the proposals. The review flags the gap (QR-UI-011).\n\n");
            return;
        }
        text.Append($"Chosen by the person: \"{theme.Name}\", mode `{theme.Mode}`, radius {theme.Radius}px, density `{theme.Density}` (controls {theme.ControlHeight}px high, spacing unit {theme.SpacingUnit}px). ");
        text.Append($"Primary {theme.Light.Primary} on light (background {theme.Light.Background}, paper {theme.Light.Paper}) and {theme.Dark.Primary} on dark ");
        text.Append($"(background {theme.Dark.Background}, paper {theme.Dark.Paper}). Do not change the choice without the person.\n\n");
    }

    private static void AppendPageModel(StringBuilder text)
    {
        text.Append("### Page model and proportion\n\n");
        text.Append($"- Build every screen from the page model in `{PageModelFolder}/` (create it once if the project does not have it): `PageContainer` (limits the content width), ");
        text.Append("`PageHeader` (the single `<h1>`, the active context and the page actions), `ControlRow` (fields and buttons) and `Section` (a titled surface with `<h2>`). Breadcrumb above the title.\n");
        text.Append("- Screens do not set their own `p`, `px`, `py`, `m`, `mb` or ad hoc `gap`: spacing comes from the page model, on the steps 1, 2, 3 and 4 of `theme.spacing`.\n");
        text.Append("- A global context switch (tenant, account, environment) lives only in the header, never repeated inside a screen.\n");
        text.Append("- Field and button have the same height; a single field and its button share one line and stack on a narrow screen; a field is at most 400px wide. ");
        text.Append("A filter or short select is not stretched across the page (`fullWidth={false}`).\n");
        text.Append("- Tables: width by column type (`flex` with `minWidth`, not fixed widths), text left and numbers right, long text wraps instead of being cut, no horizontal scroll at 1366px.\n");
        text.Append("- Rows take the height of their content (`getRowHeight={() => 'auto'}`, set once in the theme's `MuiDataGrid` defaultProps): with the kit's fixed row height, wrapped text is cut and overlaps the next row. ");
        text.Append("On a phone the table shows the column that identifies the record, at most one more short column and the actions (`columnVisibilityModel`), never more, or the actions end up off screen; every other field goes to the row's detail. ");
        text.Append("Without a row detail, show cards on a phone. Test the lists with texts as long as the API returns them.\n");
        text.Append("- Empty, loading and error use the kit's feedback components, never a loose line of text; an error says what to do next.\n");
        text.Append("- An optional setting (server address, base URL, host) says in `helperText` when to leave it empty and validates its format; a connection error names the address that was tried.\n\n");
    }

    private static void AppendNavigation(StringBuilder text)
    {
        text.Append("### Navigation, accessibility and usability\n\n");
        text.Append("- The side navigation is the kit's `Menu`; on a narrow screen a `Drawer` with a single header, no collapse button, lists the same destinations.\n");
        text.Append("- Menu items (logout included) have the same width, 40px high, 14px on one line, icons and section titles on one column, a discreet selected background on the active one ");
        text.Append("with `aria-current=\"page\"`; collapsed, 40x40 centered. The content starts where the menu ends.\n");
        text.Append("- Keyboard: visible focus (drawn inside menu items), a skip link to the content, and focus moves to the page `<h1>` after changing area.\n");
        text.Append("- An unknown address shows a not-found page inside the shell, never a blank screen.\n\n");
    }

    private static void AppendScreenCheck(StringBuilder text)
    {
        text.Append("### Check the screen before delivering\n\n");
        text.Append("Check each screen as soon as it is ready, before starting the next one, not once at the end: a session that runs out at the end delivers screens nobody measured. ");
        text.Append("Run it on the first screen as soon as it renders (`npm run check:visual -- part-of-the-name` opens only the matching screens): what it reports there, fix before repeating the pattern. ");
        text.Append("Tests, lint, build and review can all pass with a broken layout: jsdom does not draw. When the project has `npm run check:visual`, run it: it opens every screen on a phone, ");
        text.Append("an intermediate (1000px) and a desktop width, and fails on cut text or tabs, squeezed or overlapping elements, fields and buttons of different heights on one line and a lone dash; register new screens, dialogs and sample API responses in `scripts/visual-screens.mjs`; a sample response no screen asks for fails, so put the steps that pick the context (the tenant, for example) in `prepare`. ");
        text.Append("Without the script, run the app and open it at 1366x820 and 390x800, in the light and in the dark theme. ");
        text.Append("Measure, do not only look: heights of field and button on a line, widths, cut text, horizontal scroll, overlap, gap between menu and content, color of scrollbars and helper text. ");
        text.Append("Report what you measured. Keyboard and screen reader use not actually tried is a declared gap, never \"done\".\n\n");
    }

    private static string OtherIdentityRule(InterfaceDecision decision) =>
        $"## User interface: {decision.Identity}\n\nThe project's recorded design-system decision is another identity: {decision.Identity} (reason: {(decision.Reason.Length == 0 ? "not recorded" : decision.Reason)}). " +
        "Follow it consistently, and do not mix in a second component library or hand-roll what that identity already provides. " +
        "Do not add `@mariliz/ui-kit` without a new decision.\n\n" + Common(null);

    // Projeto novo, sem decisão: o desenho do projeto precisa decidir antes da interface.
    private static string NewProjectRule() =>
        "## User interface: decide the design system first\n\n" +
        "This new React project has no recorded design-system decision. The Organization default for React is `@mariliz/ui-kit` (MIT, public on npm, " +
        "compatible with Vite and with Next.js through `@mariliz/ui-kit/next`). Do not build screens in raw HTML and CSS while it is undecided: " +
        "ask the person to record the decision in Da ideia ao projeto (the kit, another identity, or none), then follow it.\n\n" + Common(null);

    // Projeto React que já existe sem o kit: o kit é oferecido por critérios objetivos, não imposto.
    private static string AvailableRule() =>
        "## User interface\n\nThis React project does not use `@mariliz/ui-kit`. The kit is available for new screens when the project: runs React 18 or 19, " +
        "uses Vite or Next.js, and has no other component library that owns the theme (two libraries owning the theme conflict). It does not cover routing, " +
        "data fetching or charts. Adopting it is a decision for the person (see the Organization catalog, section 4): do not mix it into screens without one.\n\n" + Common(null);

    // O que vale em qualquer decisão: estados, foco e rótulos. É o que o catálogo chama de REF-R10 e o que o juiz de interface cobra.
    private static string Common(string? prefix)
    {
        var text = new StringBuilder();
        if (prefix is not null) text.Append("## User interface\n\n").Append(prefix).Append(".\n\n");
        text.Append("### Every screen\n\n");
        text.Append("- Handle the loading, empty and error states explicitly (catalog pattern `REF-R10`): a skeleton or progress while loading, a message and a next step when empty, ");
        text.Append("the error text from the API layer with a way to retry. A button that submits is disabled and `aria-busy` while it works.\n");
        text.Append("- Accessibility: one `<h1>` per page and landmarks (`<main>`, `<nav>`); a label on every field; `aria-label` on icon-only buttons; never remove the visible focus; ");
        text.Append("everything works with the keyboard; errors are announced (`role=\"alert\"`); after navigation, move focus to the new page heading.\n");
        text.Append("- Ship a test per screen with Testing Library and an accessibility check (axe). The review flags missing ones (").Append(RuleCodes).Append(").\n\n");
        text.Append(ExperienceRules.EnglishSection).Append("- The review flags what is missing (").Append(ExperienceRules.RuleCodes).Append(").\n");
        return text.ToString();
    }

    /// <summary>As restrições do brief da tarefa (português): curtas, com o que o juiz de interface vai cobrar.</summary>
    public static IReadOnlyList<string> TaskConstraints(InterfaceDecision decision)
    {
        var lines = new List<string>();
        switch (decision.Choice)
        {
            case DesignSystemChoices.Kit:
                lines.Add("Interface: a decisão do projeto é o @mariliz/ui-kit (.spock/arquitetura/interface.json). Envolva o app no Provider (tema e CssBaseline), use os componentes do kit " +
                          "em vez de button, input, select e table crus, formulários com FormProvider e zod, fonte Lato e as rotas pelo LinkBehavior do README do kit.");
                lines.Add("Não reescreva o que o kit já exporta (confira em node_modules/@mariliz/ui-kit): o menu é o Menu do kit, não um List do MUI, e nada dele é importado do @mui/material.");
                lines.Add(decision.Theme is { } theme
                    ? $"Tema escolhido pela pessoa: {theme.Name} (raio {theme.Radius}px, densidade {theme.Density}). Cores só em {ThemeFile}, aplicadas com initializeTheme e overrides."
                    : "O tema ainda não foi escolhido pela pessoa: não invente cores; peça que escolha em Da ideia ao projeto, etapa Arquitetura.");
                lines.Add($"Telas pelo modelo de página ({PageModelFolder}: PageContainer, PageHeader, ControlRow e Section), sem espaçamento solto; erro e vazio pelos componentes do kit; " +
                          "campo opcional de endereço explica quando ficar vazio.");
                lines.Add("Campo e botão com a mesma altura, campo com até 400px; tabela com largura por tipo de coluna, sem corte nem rolagem horizontal em 1366px; menu com itens iguais, " +
                          "gaveta em tela estreita com um só cabeçalho, atalho para o conteúdo e foco no título ao trocar de área.");
                lines.Add("Tabela: linha com a altura do conteúdo (getRowHeight 'auto', nunca a altura fixa, que sobrepõe o texto que quebra); no celular ficam a coluna que identifica, no máximo mais uma curta e as ações " +
                          "(columnVisibilityModel), o resto no detalhe da linha; sem detalhe, cartões no celular.");
                lines.Add("Abas: o TabBar do kit sempre com variant=\"scrollable\" (sem isso, no celular as últimas ficam fora de alcance).");
                lines.Add("Peças prontas em src/shared, quando existirem, em vez de escrever outras: lista (useListParams, ListTable, FilterBar em ui/list), actionsColumn (ui/page/columns, botão de ícone: texto na célula quebra no celular), " +
                          "DetailDrawer (ui/detail), ConfirmDialog (ui/confirm), codeLabel (labels/code-labels: preencha o rótulo de cada código, nenhum código cru na tela) e o contexto obrigatório (context/, com getContextId()). " +
                          "No SelectField e no SelectFormField as opções vão na prop options: MenuItem filho é ignorado e a lista abre vazia.");
                lines.Add("Já na primeira tela pronta, e depois a cada tela, antes de começar a próxima (não só no fim), rode npm run check:visual (cada tela em celular, janela intermediária e computador; reprova corte, aperto, sobreposição, campo e botão de alturas diferentes e travessão no lugar de dado) e cadastre telas, janelas e " +
                          "respostas de exemplo novas em scripts/visual-screens.mjs (resposta que nenhuma tela pede reprova: os passos que escolhem o contexto, como o tenant, vão em prepare); sem o script, abra o app em 1366x820 e 390x800, no claro e no escuro, e meça. Diga o que conferiu. " +
                          "Teclado e leitor de tela não conferidos são lacuna declarada, não pronto.");
                break;
            case DesignSystemChoices.Other:
                lines.Add($"Interface: a decisão do projeto é outra identidade ({decision.Identity}). Siga-a e não misture outra biblioteca de componentes nem o @mariliz/ui-kit sem nova decisão.");
                break;
        }
        if (decision.Choice == DesignSystemChoices.Kit) lines.Add($"Ícones: {ExperienceRules.PortugueseIcons} (vocabulário em {ExperienceRules.IconsFile}).");
        lines.Add($"Experiência: {ExperienceRules.PortugueseLine} (QR-UI-024 a QR-UI-033).");
        if (decision.Choice != DesignSystemChoices.None || decision.AccessibilityRequired)
            lines.Add("Toda tela trata carregando, vazio e erro, tem rótulo em cada campo, foco visível, operação por teclado e um teste de acessibilidade" +
                      (decision.AccessibilityRequired ? " (a especificação tem requisito não funcional de acessibilidade)" : "") +
                      ". A revisão aponta o que faltar (QR-UI-001 a QR-UI-004 e QR-UI-011 a QR-UI-020).");
        return lines;
    }
}
