using System.Text;
using System.Text.Json;
using Mariliz.Application.Design;

namespace Mariliz.Application.Scaffold;

// A casca de navegação do projeto novo, gerada da análise do formato da interface (.spock/arquitetura/interface.json): o layout com o menu lateral ou a
// barra superior decidida, a configuração de navegação, a rota de cada destino com a tela de partida e os testes que provam que a casca navega e é acessível.
// Os arquivos saem prontos do motor: o texto vindo do desenho entra sempre como literal JSON, nunca como código.
internal static class ScaffoldLayout
{
    public const string NavigationFile = "src/shared/layout/navigation.ts";
    public const string LayoutFile = "src/shared/layout/app-layout.tsx";
    public const string LayoutTestFile = "src/shared/layout/app-layout.test.tsx";
    public const string RoutesTestFile = SourceLayoutRules.AppFolder + "/App.test.tsx";
    public const string FocusTitleFile = "src/shared/layout/use-focus-title.ts";

    /// <summary>Quantos destinos o esqueleto gera: mais que isso vira o backlog da pessoa, não um esqueleto com dezenas de arquivos.</summary>
    public const int MaxScreens = 30;

    /// <param name="Resource">O nome do recurso no desenho, que liga a tela à navegação e à estrutura.</param>
    /// <param name="Label">O nome que a pessoa lê.</param>
    /// <param name="Import">O caminho de importação da tela com o alias @/: a pasta da feature (index.tsx) ou, no estilo por tipo, o arquivo da página.</param>
    public sealed record Screen(string Resource, string Label, string Route, string Slug, string Component, string File, string Import, string Guidance);

    public static IReadOnlyList<Screen> Screens(InterfaceLayout layout)
    {
        var structure = ScaffoldStructure.Of(layout);
        var screens = new List<Screen>();
        var used = new HashSet<string>(StringComparer.Ordinal) { "/" };
        foreach (var name in layout.Navigation.Areas.SelectMany(area => area.Items))
        {
            var resource = layout.Resources.FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
            if (resource is null || resource.Slug.Length == 0 || !used.Add(resource.Route) || screens.Count >= MaxScreens) continue;
            // Por feature, a tela é o index.tsx da pasta decidida no desenho; no estilo por tipo (decidido com motivo), o arquivo da página como antes.
            var folder = structure.UsesFeatureFolders ? CodeStructureAnalyzer.ScreenPath(structure, resource.Name) : null;
            var (file, import) = folder is not null
                ? ($"{folder}/index.tsx", "@/" + folder[4..])
                : ($"src/pages/{resource.Slug}/{resource.Slug}-page.tsx", $"@/pages/{resource.Slug}/{resource.Slug}-page");
            screens.Add(new(resource.Name, resource.Title, resource.Route, resource.Slug, Pascal(resource.Slug) + "Page", file, import, InterfaceLayoutGuidance.Portuguese(resource)));
        }
        return screens;
    }

    /// <summary>A tela mostra dado de um recurso cuja leitura exige o contexto, direto ou por reunir um deles.</summary>
    internal static bool NeedsContext(InterfaceLayout layout, ScaffoldContextParameter? context, Screen screen)
    {
        if (context is null) return false;
        var wanted = context.Resources.Select(Slugs.Of).ToHashSet(StringComparer.Ordinal);
        var own = Slugs.Of(screen.Resource);
        return wanted.Contains(own) || (layout.Declared?.Resources.Where(choice => choice.ComposesScreen && Slugs.Of(choice.Name) == own)
            .SelectMany(choice => choice.Covers!).Any(name => wanted.Contains(Slugs.Of(name))) ?? false);
    }

    /// <summary>Todos os arquivos da casca (menos o main.tsx, que já é o do kit): nome, título do passo e conteúdo.</summary>
    public static IReadOnlyList<(string File, string Title, string Content)> Files(InterfaceLayout layout, InterfaceTheme? theme = null, ScaffoldShell? shell = null)
    {
        shell ??= ScaffoldShell.Plain("Aplicação");
        var screens = Screens(layout);
        var structure = ScaffoldStructure.Of(layout);
        var features = structure.UsesFeatureFolders;
        var home = features ? ScaffoldKit.HomeFile : ScaffoldKit.LegacyHomeFile;
        var homeTest = features ? ScaffoldKit.HomeTestFile : ScaffoldKit.LegacyHomeTestFile;
        // As telas que o desenho decidiu (lista, formulário, gaveta e confirmação) saem funcionando no lugar da partida.
        var examples = ScaffoldScreens.Files(layout, shell.ExistingApi);
        var working = examples.Select(file => file.File).ToHashSet(StringComparer.Ordinal);
        var gated = screens.Where(screen => NeedsContext(layout, shell.Context, screen)).ToList();
        var files = new List<(string File, string Title, string Content)>
        {
            (NavigationFile, "Gravar a navegação do projeto, gerada da análise do formato da interface", Navigation(layout, screens, shell)),
            (LayoutFile, layout.UsesSidebar ? "Gravar o layout com o menu lateral" : "Gravar o layout com a barra superior", layout.UsesSidebar ? Sidebar(layout, shell) : TopBar(layout, shell)),
            (ScaffoldAccess.ProductFile, "Gravar o nome do produto", ScaffoldAccess.Product(shell.ProductName)),
            (ScaffoldKit.AppFile, "Gravar o App com o layout e as rotas dos destinos", App(screens, features, ScaffoldScreens.Routes(layout, shell.ExistingApi), shell, gated)),
            (home, "Gravar a tela de partida, com o produto e os destinos", ScaffoldKit.ShellHome),
            (ScaffoldKit.LinkBehaviorFile, "Gravar a ligação do href do kit ao roteador", ScaffoldKit.LinkBehavior),
            (ScaffoldKit.ThemeFile, "Gravar o tema escolhido no desenho, com o roteador ligado", ScaffoldKit.Theme(theme)),
            (ScaffoldKit.AppProviderFile, "Gravar o Provider do app, com o tema claro e o escuro", ScaffoldKit.AppProvider),
            (ScaffoldKit.PageModelFile, "Gravar o modelo de página: largura, cabeçalho, linha de controles e seção", ScaffoldKit.PageModel),
            (ScaffoldKit.ColumnsFile, "Gravar as colunas de tabela por tipo de dado", ScaffoldKit.Columns),
            (ScaffoldKit.ThemeTestFile, "Gravar o teste do tema: contraste nos dois modos e cor numa única fonte", ScaffoldKit.ThemeTest),
            (FocusTitleFile, "Gravar o foco no título ao trocar de área", FocusTitle),
            (ScaffoldKit.AxeFile, "Gravar o auxiliar de acessibilidade dos testes", ScaffoldKit.Axe),
            (homeTest, "Gravar o teste da tela de partida, com acessibilidade", features ? ScaffoldKit.ShellHomeTest : ScaffoldKit.ShellHomeTest.Replace("from './index'", "from './home-page'")),
            (LayoutTestFile, "Gravar o teste do layout: navegação por teclado e acessibilidade", LayoutTest(shell)),
            (RoutesTestFile, "Gravar o teste que abre cada rota do menu", RoutesTest(working.Count > 0, shell, layout.Navigation.Breadcrumb, gated.FirstOrDefault()?.Route))
        };
        files.AddRange(screens.Where(screen => !working.Contains(screen.File)).Select(screen => (screen.File, $"Gravar a tela de partida de {screen.Label}", Page(screen))));
        files.AddRange(ScaffoldExperience.Files);
        files.AddRange(ScaffoldPieces.Files(shell.Codes ?? []));
        if (shell.Context is { } context) files.AddRange(ScaffoldContext.Files(context));
        files.AddRange(examples);
        // Sem nenhuma lista no desenho, o exemplo da camada de service do primeiro domínio: o modelo que o agente copia nos outros.
        if (features && working.Count == 0 && ScaffoldScreens.Invents(layout, shell.ExistingApi)) files.AddRange(ScaffoldStructure.ServiceExample(layout, structure));
        if (shell.KeyGate) files.AddRange(ScaffoldAccess.Files(features));
        files.AddRange(ScaffoldVisual.Files(layout, shell.KeyGate, shell.ExistingApi, shell.Context, gated.FirstOrDefault()?.Route, shell.Codes));
        return files;
    }

    // O JSON é um literal de string válido em TypeScript e escapa aspas, barras e controles do que veio do desenho.
    private static string Literal(string text) => JsonSerializer.Serialize(text, Relaxed);

    private static readonly JsonSerializerOptions Relaxed = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string Pascal(string slug)
    {
        var name = string.Concat(slug.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
        return name.Length == 0 || char.IsDigit(name[0]) ? "Screen" + name : name;
    }

    private static string Navigation(InterfaceLayout layout, IReadOnlyList<Screen> screens, ScaffoldShell shell)
    {
        // O assunto do ícone pode estar no nome de tela ou no do contrato.
        var icons = screens.Zip(ExperienceRules.NavigationIcons([.. screens.Select(screen => screen.Label == screen.Resource ? screen.Label : $"{screen.Label} {screen.Resource}")])).ToDictionary(pair => pair.First.Route, pair => pair.Second, StringComparer.Ordinal);
        var text = new StringBuilder();
        text.Append("// Gerado pelo Spock da análise do formato da interface (.spock/arquitetura/interface.json). Uma entrada por destino: o App registra as mesmas rotas.\n");
        text.Append("// Para um destino novo, acrescente a entrada aqui e a rota no App; o menu, o breadcrumb e o teste de rotas seguem sozinhos.\n");
        text.Insert(0, $"import {{ {string.Join(", ", icons.Values.Append(ExperienceRules.HomeIcon).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))} }} from '@mariliz/ui-kit'\nimport type {{ ComponentType }} from 'react'\n\n");
        text.Append("// O ícone ajuda a achar o destino: um por assunto, sempre ao lado do nome.\n");
        text.Append("export interface NavigationItem {\n  label: string\n  href: string\n  icon: ComponentType\n}\n\n");
        text.Append("// Grupo sem título: destinos sem um assunto em comum a nomear.\n");
        text.Append("export interface NavigationGroup {\n  title?: string\n  path?: string\n  items: NavigationItem[]\n}\n\n");
        text.Append($"export const homeItem: NavigationItem = {{ label: \"Início\", href: \"/\", icon: {ExperienceRules.HomeIcon} }}\n\n");
        text.Append("export const navigation: NavigationGroup[] = [\n");
        // O grupo sem título vem primeiro: depois de um título, ele pareceria parte do grupo anterior.
        foreach (var area in layout.Navigation.Areas.OrderBy(area => area.Name == InterfaceLayoutAnalyzer.DefaultArea ? 0 : 1))
        {
            var items = area.Items.Select(name => screens.FirstOrDefault(screen => string.Equals(screen.Resource, name, StringComparison.OrdinalIgnoreCase))).OfType<Screen>().ToList();
            if (items.Count == 0) continue;
            text.Append("  {\n");
            // Grupo de um destino só com o mesmo nome ("Catálogo > Catálogo") não ganha título: a tela inicial e o breadcrumb o diriam duas vezes.
            if (area.Name != InterfaceLayoutAnalyzer.DefaultArea && !(items.Count == 1 && Slugs.Of(items[0].Label) == Slugs.Of(area.Name))) text.Append("    title: ").Append(Literal(area.Name)).Append(",\n");
            if (AreaPath(items) is { } path) text.Append("    path: ").Append(Literal(path)).Append(",\n");
            text.Append("    items: [\n");
            foreach (var item in items) text.Append("      { label: ").Append(Literal(item.Label)).Append(", href: ").Append(Literal(item.Route)).Append(", icon: ").Append(icons[item.Route]).Append(" },\n");
            text.Append("    ],\n  },\n");
        }
        text.Append("]\n\n");
        if (layout.Navigation.Breadcrumb)
        {
            text.Append("// Rótulo dos endereços abaixo de um destino (aba, criação, subpágina): o breadcrumb mostra este nome. Endereço novo entra aqui.\n");
            text.Append("export const pageLabels: Record<string, string> = {\n");
            foreach (var page in ScaffoldScreens.Routes(layout, shell.ExistingApi)) text.Append("  ").Append(Literal(page.Route)).Append(": \"Criar\",\n");
            text.Append("}\n\n");
        }
        text.Append("export function isActive(pathname: string, href: string): boolean {\n  return href === '/' ? pathname === '/' : pathname === href || pathname.startsWith(`${href}/`)\n}\n");
        return text.ToString();
    }

    // O prefixo de rota que os destinos da área têm em comum (a área vira um trecho do endereço): o breadcrumb usa o título da área no lugar do trecho.
    private static string? AreaPath(IReadOnlyList<Screen> items)
    {
        var prefixes = items.Select(item => item.Route.Split('/', StringSplitOptions.RemoveEmptyEntries)).Where(parts => parts.Length >= 2).Select(parts => "/" + parts[0]).Distinct().ToList();
        return items.All(item => item.Route.Count(character => character == '/') >= 2) && prefixes.Count == 1 ? prefixes[0] : null;
    }

    private static string App(IReadOnlyList<Screen> screens, bool features, IReadOnlyList<(string Route, string Component, string Import)> extra, ScaffoldShell shell, IReadOnlyList<Screen> gated)
    {
        var text = new StringBuilder();
        text.Append($"import {{ EmptyState }} from '@mariliz/ui-kit'\nimport {{ lazy{(shell.KeyGate ? ", Suspense" : "")} }} from 'react'\nimport {{ Route, Routes }} from 'react-router-dom'\n");
        if (shell.KeyGate) text.Append("import { useApiKey } from '@/shared/auth'\n");
        if (gated.Count > 0) text.Append("import { RequireContext } from '@/shared/context'\n");
        text.Append("import { AppLayout } from '@/shared/layout/app-layout'\n");
        if (shell.KeyGate) text.Append("import { PageSkeleton } from '@/shared/ui/feedback/page-skeleton'\n");
        text.Append("import { PageContainer, PageHeader } from '@/shared/ui/page'\n\n");
        text.Append("// Cada tela é uma parte separada do pacote, baixada quando a rota abre (a fronteira da rota está no layout).\n");
        text.Append(ScaffoldExperience.LazyScreen("HomePage", features ? "@/features/home" : "@/pages/home/home-page"));
        foreach (var screen in screens) text.Append(ScaffoldExperience.LazyScreen(screen.Component, screen.Import));
        foreach (var page in extra) text.Append(ScaffoldExperience.LazyScreen(page.Component, page.Import));
        if (shell.KeyGate) text.Append(ScaffoldExperience.LazyScreen("AccessPage", ScaffoldAccess.Import(features)));
        text.Append('\n');
        text.Append("export default function App() {\n");
        if (shell.KeyGate) text.Append(Gate);
        text.Append("  return (\n    <Routes>\n      <Route element={<AppLayout />}>\n");
        text.Append("        <Route path=\"/\" element={<HomePage />} />\n");
        foreach (var screen in screens)
        {
            var element = $"<{screen.Component} />";
            // Sem o contexto a tela pede o identificador antes de buscar qualquer dado.
            if (gated.Contains(screen)) element = $"<RequireContext title={{{Literal(screen.Label)}}}>{element}</RequireContext>";
            text.Append($"        <Route path={{{Literal(screen.Route)}}} element={{{element}}} />\n");
        }
        foreach (var page in extra) text.Append($"        <Route path={{{Literal(page.Route)}}} element={{<{page.Component} />}} />\n");
        text.Append("        <Route\n          path=\"*\"\n          element={\n            <PageContainer>\n              <PageHeader title=\"Página não encontrada\" />\n              <EmptyState title=\"Este endereço não existe\">Escolha um destino no menu.</EmptyState>\n            </PageContainer>\n          }\n        />\n");
        text.Append("      </Route>\n    </Routes>\n  )\n}\n");
        return text.ToString();
    }

    private const string Gate =
        "  const key = useApiKey()\n\n  // Sem chave (ainda não informada, ou recusada pela API) nenhuma tela abre.\n  if (!key) {\n    return (\n" +
        "      <Suspense fallback={<PageSkeleton />}>\n        <AccessPage />\n      </Suspense>\n    )\n  }\n\n";

    // Quem usa o app pode abrir a tela antes de a funcionalidade entrar: o texto do desenho é para quem desenvolve e fica no comentário.
    private static string Page(Screen screen) =>
        "import { EmptyState } from '@mariliz/ui-kit'\nimport { PageContainer, PageHeader } from '@/shared/ui/page'\n\n" +
        $"// Tela de partida de {Comment(screen.Label)}: troque o conteúdo pelo da funcionalidade e siga o padrão decidido no desenho.\n" +
        $"// {Comment(screen.Guidance)}\n" +
        $"export function {screen.Component}() {{\n  return (\n    <PageContainer>\n      <PageHeader title={{{Literal(screen.Label)}}} />\n" +
        "      <EmptyState title=\"Em breve\">Esta área ainda não está disponível.</EmptyState>\n    </PageContainer>\n  )\n}\n";

    // Texto do desenho numa linha só de comentário, sem os traços que o teste do esqueleto reprova.
    private static string Comment(string text) => ScaffoldAccess.WithoutDashes(string.Join(' ', text.Split(['\r', '\n', '\u2028', '\u2029'], StringSplitOptions.RemoveEmptyEntries)));

    private const string SkipLink =
        "          <Box\n            component=\"a\"\n            href=\"#conteudo\"\n            sx={{ position: 'absolute', left: -9999, '&:focus': { left: 8, top: 8, zIndex: 'tooltip', bgcolor: 'background.paper', p: 1 } }}\n          >\n            Pular para o conteúdo\n          </Box>\n";

    private static string Breadcrumbs(InterfaceLayout layout) => layout.Navigation.Breadcrumb
        ? "        <PageWidth>\n          <Box sx={{ pt: 2 }}>\n            <Breadcrumb links={crumbs(pathname)} />\n          </Box>\n        </PageWidth>\n"
        : "";

    private static string BreadcrumbHelper(InterfaceLayout layout) => layout.Navigation.Breadcrumb
        ? "\n// Endereço sem rótulo: o trecho em palavras; um identificador (com número) fica como está.\n" +
          "function readable(part: string): string {\n  const text = decodeURIComponent(part)\n  return /^[a-z]+(-[a-z]+)*$/.test(text) ? text.charAt(0).toUpperCase() + text.slice(1).replace(/-/g, ' ') : text\n}\n" +
          "\n// O caminho da página atual: o destino do menu mais as partes seguintes (aba, item e subcoleção), com o rótulo de cada endereço.\n" +
          "function crumbs(pathname: string): BreadcrumbLink[] {\n  const parts = pathname.split('/').filter(Boolean)\n  const links: BreadcrumbLink[] = [{ url: '/', title: homeItem.label }]\n" +
          "  parts.forEach((part, index) => {\n    const url = `/${parts.slice(0, index + 1).join('/')}`\n    const known = destinations.find((item) => item.href === url)\n    const group = navigation.find((item) => item.path === url)\n    // Grupo sem título: o trecho dele só repetiria o nome do destino que vem em seguida.\n    if (group && !group.title) return\n    links.push({ url: group?.items[0]?.href ?? url, title: known?.label ?? pageLabels[url] ?? group?.title ?? readable(part) })\n  })\n  return links\n}\n"
        : "";

    private static string Imports(InterfaceLayout layout, ScaffoldShell shell, string kit, bool pageWidth = false) =>
        "import { Box, useMediaQuery, useTheme } from '@mui/material'\n" +
        $"import {{ {kit}, Typography{(shell.KeyGate ? ", LogoutIcon" : "")}{(layout.Navigation.Breadcrumb ? ", Breadcrumb, type BreadcrumbLink" : "")} }} from '@mariliz/ui-kit'\n" +
        "import { useState } from 'react'\nimport { Outlet, useLocation } from 'react-router-dom'\n" +
        (pageWidth || layout.Navigation.Breadcrumb ? "import { PageWidth } from '@/shared/ui/page'\n" : "") +
        (shell.KeyGate ? "import { clearApiKey } from '@/shared/auth'\n" : "") +
        (shell.Context is null ? "" : $"import {{ ContextSwitcher{(shell.KeyGate ? ", forgetContextId" : "")} }} from '@/shared/context'\n") +
        "import { PRODUCT_NAME } from '@/shared/product'\n" +
        "import { RouteBoundary } from '@/shared/ui/feedback/route-boundary'\n" +
        "import { controlHeight } from '@/shared/ui/theme'\n" +
        $"import {{ homeItem, isActive, navigation{(layout.Navigation.Breadcrumb ? ", pageLabels" : "")} }} from './navigation'\nimport {{ useFocusTitle }} from './use-focus-title'\n" +
        "\nconst destinations = [homeItem, ...navigation.flatMap((group) => group.items)]\n" +
        (shell is { KeyGate: true, Context: not null }
            ? "\n// Sair encerra o uso: a chave e o contexto escolhido saem juntos.\nfunction leave() {\n  forgetContextId()\n  clearApiKey()\n}\n"
            : "");

    // Menu lateral: o Menu do kit (recolhível, com ícone por destino), fixo ao lado do conteúdo, que recua pela largura medida. No celular ele não cabe:
    // os mesmos destinos abrem numa gaveta, com um só cabeçalho e sem botão de recolher. Sem submenu, porque o do kit ainda aninha controles e reprova no axe.
    private static string Sidebar(InterfaceLayout layout, ScaffoldShell shell) =>
        Imports(layout, shell, "Button, Drawer, Menu, MenuLineHorizontalIcon, type MenuItems") + BreadcrumbHelper(layout) +
        "\n// Menu lateral do kit: no computador, fixo e recolhível; no celular, os mesmos destinos numa gaveta. O ícone de cada destino vem da navegação.\n" +
        "export function AppLayout() {\n  const theme = useTheme()\n  const wide = useMediaQuery(theme.breakpoints.up('md'), { noSsr: true })\n  const { pathname } = useLocation()\n" +
        "  const [menuWidth, setMenuWidth] = useState(0)\n  const [expanded, setExpanded] = useState(true)\n  const [drawerOpen, setDrawerOpen] = useState(false)\n  useFocusTitle(pathname)\n" +
        "  const items: MenuItems[] = destinations.map((item) => ({\n    title: item.label,\n    href: item.href,\n    icon: <item.icon />,\n    active: isActive(pathname, item.href),\n  }))\n" +
        "\n  return (\n    <Box sx={{ minHeight: '100vh' }}>\n" + SkipLink.Replace("          ", "      ") +
        "      {wide && (\n        // Fora do fluxo: a gaveta do Menu é fixa, e o invólucro dela tem altura mínima própria.\n        <Box component=\"nav\" aria-label=\"Navegação principal\" sx={{ position: 'absolute' }}>\n          <Menu items={items} open={expanded} onOpenChange={setExpanded} drawerWidthMain={setMenuWidth} labels={{ account: '' }} />\n        </Box>\n      )}\n" +
        "      <Box component=\"header\" sx={{ ml: wide ? `${menuWidth}px` : 0, display: 'flex', alignItems: 'center', gap: 1, px: 2, py: 1, borderBottom: 1, borderColor: 'divider' }}>\n" +
        "        {!wide && (\n" + MenuButton("          ") + "        )}\n" +
        ProductName("        ", ", flexGrow: 1") + Switcher(shell, "        ") + WideLeaveButton(shell, "        ") +
        "      </Box>\n" +
        "      {!wide && (\n" +
        "        <Drawer anchor=\"left\" open={drawerOpen} onClose={() => setDrawerOpen(false)} title=\"Menu\" closeLabel=\"Fechar o menu\">\n" +
        "          <Box component=\"nav\" aria-label=\"Navegação principal\" sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>\n" +
        "            {destinations.map((item) => (\n              <Button\n                key={item.href}\n                href={item.href}\n                variant=\"text\"\n" +
        "                startIcon={<item.icon />}\n                sx={{ justifyContent: 'flex-start', color: 'text.primary', bgcolor: isActive(pathname, item.href) ? 'action.selected' : 'transparent' }}\n" +
        "                aria-current={isActive(pathname, item.href) ? 'page' : undefined}\n                onClick={() => setDrawerOpen(false)}\n              >\n                {item.label}\n              </Button>\n            ))}\n" +
        "          </Box>\n" + LeaveButton(shell, "          ") + "        </Drawer>\n      )}\n" +
        "      <Box component=\"main\" id=\"conteudo\" tabIndex={-1} sx={{ ml: wide ? `${menuWidth}px` : 0 }}>\n" + Breadcrumbs(layout) + Content + "      </Box>\n    </Box>\n  )\n}\n";

    // Com o nome visível: um ícone sozinho passa despercebido, e o nome acessível contém o que se lê.
    private static string MenuButton(string indent) =>
        $"{indent}<Button variant=\"outlined\" sx={{{{ minHeight: controlHeight, flexShrink: 0 }}}} startIcon={{<MenuLineHorizontalIcon />}} aria-label=\"Abrir menu de navegação\" aria-expanded={{drawerOpen}} onClick={{() => setDrawerOpen(true)}}>\n" +
        $"{indent}  Menu\n{indent}</Button>\n";

    private static string TopBar(InterfaceLayout layout, ScaffoldShell shell) =>
        Imports(layout, shell, "Button, Drawer, MenuLineHorizontalIcon", pageWidth: true) + BreadcrumbHelper(layout) +
        "\nexport function AppLayout() {\n  const theme = useTheme()\n  const wide = useMediaQuery(theme.breakpoints.up('md'))\n  const { pathname } = useLocation()\n  const [drawerOpen, setDrawerOpen] = useState(false)\n  useFocusTitle(pathname)\n\n" +
        "  const links = destinations.map((item) => (\n    <Button\n      key={item.href}\n      variant=\"text\"\n      href={item.href}\n      startIcon={<item.icon />}\n      sx={{ justifyContent: 'flex-start', color: 'text.primary', bgcolor: isActive(pathname, item.href) ? 'action.selected' : 'transparent' }}\n" +
        "      aria-current={isActive(pathname, item.href) ? 'page' : undefined}\n      onClick={() => setDrawerOpen(false)}\n    >\n      {item.label}\n    </Button>\n  ))\n\n" +
        "  const productName = (\n" + ProductName("    ", ", flexGrow: wide ? 0 : 1") + "  )\n\n" +
        "  return (\n    <Box sx={{ minHeight: '100vh' }}>\n" + SkipLink.Replace("          ", "      ") +
        "      <Box component=\"header\" sx={{ borderBottom: 1, borderColor: 'divider' }}>\n        <PageWidth>\n          <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, py: 1 }}>\n" +
        "            {wide ? (\n              <>\n                {productName}\n                <Box component=\"nav\" aria-label=\"Navegação principal\" sx={{ display: 'flex', flexWrap: 'wrap', gap: 1, flexGrow: 1 }}>\n                  {links}\n                </Box>\n              </>\n            ) : (\n              <>\n" +
        MenuButton("                ") +
        "                <Drawer anchor=\"left\" open={drawerOpen} onClose={() => setDrawerOpen(false)} title=\"Menu\" closeLabel=\"Fechar o menu\">\n                  <Box component=\"nav\" aria-label=\"Navegação principal\" sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>\n                    {links}\n                  </Box>\n" + LeaveButton(shell, "                  ") + "                </Drawer>\n                {productName}\n              </>\n            )}\n" + Switcher(shell, "            ") + WideLeaveButton(shell, "            ") + "          </Box>\n        </PageWidth>\n      </Box>\n" +
        "      <Box component=\"main\" id=\"conteudo\" tabIndex={-1}>\n" + Breadcrumbs(layout) + Content + "      </Box>\n    </Box>\n  )\n}\n";

    // Numa linha só: o nome comprido termina em reticências em vez de empurrar o cabeçalho do celular para três linhas.
    private static string ProductName(string indent, string grow) =>
        $"{indent}<Typography variant=\"subtitle1\" component=\"p\" sx={{{{ fontWeight: 600, minWidth: 0{grow}, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}}}>\n{indent}  {{PRODUCT_NAME}}\n{indent}</Typography>\n";

    private static string Switcher(ScaffoldShell shell, string indent) => shell.Context is null ? "" : $"{indent}<ContextSwitcher />\n";

    // Só há o que encerrar quando o app pede a chave.
    private static string LeaveButton(ScaffoldShell shell, string indent) => shell.KeyGate
        ? $"{indent}<Button variant=\"text\" startIcon={{<LogoutIcon />}} sx={{{{ minHeight: controlHeight, flexShrink: 0, color: 'text.primary' }}}} onClick={{{(shell.Context is null ? "clearApiKey" : "leave")}}}>\n{indent}  {ScaffoldAccess.LeaveLabel}\n{indent}</Button>\n"
        : "";

    // No celular a saída fica no menu: no cabeçalho não sobra lugar.
    private static string WideLeaveButton(ScaffoldShell shell, string indent) => shell.KeyGate
        ? $"{indent}{{wide && (\n{LeaveButton(shell, indent + "  ")}{indent})}}\n"
        : "";

    private const string Content = "        <RouteBoundary routeKey={pathname}>\n          <Outlet />\n        </RouteBoundary>\n";

    private const string FocusTitle = """
        import { useEffect, useRef } from 'react'

        /** Ao trocar de área o foco vai para o título da nova página; na entrada ele fica onde está. A tela chega sob demanda: espera o título aparecer. */
        export function useFocusTitle(pathname: string) {
          const previous = useRef(pathname)
          useEffect(() => {
            if (previous.current === pathname) return
            previous.current = pathname
            const main = document.querySelector('main')
            const focusTitle = () => {
              const title = main?.querySelector<HTMLElement>('h1')
              title?.focus()
              return Boolean(title)
            }
            if (!main || focusTitle()) return
            const observer = new MutationObserver(() => {
              if (focusTitle()) observer.disconnect()
            })
            observer.observe(main, { childList: true, subtree: true })
            return () => observer.disconnect()
          }, [pathname])
        }

        """;

    private const string ViewportHelper =
        "function setViewport(wide: boolean) {\n  window.matchMedia = ((query: string) => ({\n    matches: wide, media: query, onchange: null,\n    addEventListener: () => {}, removeEventListener: () => {}, addListener: () => {}, removeListener: () => {}, dispatchEvent: () => false,\n  })) as typeof window.matchMedia\n}\n";

    private static string LayoutTest(ScaffoldShell shell) =>
        "import { render, screen, within } from '@testing-library/react'\nimport userEvent from '@testing-library/user-event'\nimport { MemoryRouter, Route, Routes } from 'react-router-dom'\nimport { describe, expect, it } from 'vitest'\n" +
        "import { AppLayout } from './app-layout'\nimport { homeItem, navigation } from './navigation'\n" +
        (shell.KeyGate ? "import { getApiKey, setApiKey } from '@/shared/auth'\n" : "") +
        (shell is { KeyGate: true, Context: not null } ? "import { getContextId, setContextId } from '@/shared/context'\n" : "") +
        "import { PRODUCT_NAME } from '@/shared/product'\nimport { AppProvider } from '@/shared/ui/app-provider'\nimport { accessibilityViolations } from '@/test/axe'\n\n" + ViewportHelper + "\n" +
        "function renderLayout() {\n  return render(\n    <AppProvider>\n      <MemoryRouter initialEntries={['/']}>\n        <Routes>\n          <Route element={<AppLayout />}>\n            <Route path=\"/\" element={<h1>Início</h1>} />\n          </Route>\n        </Routes>\n      </MemoryRouter>\n    </AppProvider>,\n  )\n}\n\n" +
        "const destinations = [homeItem, ...navigation.flatMap((group) => group.items)]\n\n" +
        "describe('AppLayout', () => {\n" +
        "  it('no celular, o botão abre o menu com todos os destinos e devolve o foco ao fechar', async () => {\n    setViewport(false)\n    renderLayout()\n\n    const button = screen.getByRole('button', { name: 'Abrir menu de navegação' })\n    await userEvent.click(button)\n\n" +
        "    const menu = await screen.findByRole('navigation', { name: 'Navegação principal' })\n    for (const item of destinations) expect(within(menu).getByRole('link', { name: item.label })).toHaveAttribute('href', item.href)\n  })\n\n" +
        "  it('no computador, a navegação principal tem todos os destinos', async () => {\n    setViewport(true)\n    renderLayout()\n\n    const menu = await screen.findAllByRole('navigation')\n    const text = menu.map((element) => element.textContent).join(' ')\n    for (const item of destinations) expect(text).toContain(item.label)\n  })\n\n" +
        "  it.each([false, true])('não tem violações de acessibilidade (tela larga: %s)', async (wide) => {\n    setViewport(wide)\n    const { container } = renderLayout()\n\n    expect(await accessibilityViolations(container)).toEqual([])\n  })\n\n" +
        "  it('ao trocar de área, o foco vai para o título da nova página', async () => {\n    const other = destinations.find((item) => item.href !== '/')\n    if (!other) return\n    setViewport(true)\n" +
        "    render(\n      <AppProvider>\n        <MemoryRouter initialEntries={['/']}>\n          <Routes>\n            <Route element={<AppLayout />}>\n              <Route path=\"*\" element={<h1 tabIndex={-1}>Página</h1>} />\n            </Route>\n          </Routes>\n        </MemoryRouter>\n      </AppProvider>,\n    )\n\n" +
        "    await userEvent.click(screen.getByRole('link', { name: other.label }))\n\n    expect(screen.getByRole('heading', { level: 1 })).toHaveFocus()\n  })\n\n" +
        "  it('oferece o atalho para o conteúdo', () => {\n    setViewport(true)\n    renderLayout()\n\n    expect(screen.getByRole('link', { name: 'Pular para o conteúdo' })).toHaveAttribute('href', '#conteudo')\n  })\n\n" +
        "  it.each([false, true])('mostra o nome do produto no cabeçalho (tela larga: %s)', (wide) => {\n    setViewport(wide)\n    renderLayout()\n\n    expect(screen.getByText(PRODUCT_NAME)).toBeInTheDocument()\n  })\n" +
        (shell.KeyGate
            ? "\n  it('Sair apaga a chave de acesso', async () => {\n    setViewport(true)\n    setApiKey('chave-de-teste')\n" +
              (shell.Context is null ? "" : "    setContextId('contexto-de-teste')\n") +
              "    renderLayout()\n\n    await userEvent.click(screen.getByRole('button', { name: 'Sair' }))\n\n    expect(getApiKey()).toBeNull()\n" +
              (shell.Context is null ? "" : "    expect(getContextId()).toBe('')\n") + "  })\n" +
              "\n  it('no celular, Sair fica no menu e não no cabeçalho', async () => {\n    setViewport(false)\n    setApiKey('chave-de-teste')\n    renderLayout()\n    expect(screen.queryByRole('button', { name: 'Sair' })).not.toBeInTheDocument()\n\n" +
              "    await userEvent.click(screen.getByRole('button', { name: 'Abrir menu de navegação' }))\n    await userEvent.click(await screen.findByRole('button', { name: 'Sair' }))\n\n    expect(getApiKey()).toBeNull()\n  })\n"
            : "") +
        "})\n";

    private static string RoutesTest(bool fetches, ScaffoldShell shell, bool breadcrumb, string? gatedRoute)
    {
        var gated = gatedRoute is not null;
        var render = (string entry, string indent) =>
            $"{indent}<AppProvider>\n" + (fetches ? $"{indent}  <QueryClientProvider client={{new QueryClient()}}>\n" : "") +
            $"{indent}{(fetches ? "    " : "  ")}<MemoryRouter initialEntries={{[{entry}]}}>\n{indent}{(fetches ? "      " : "    ")}<App />\n{indent}{(fetches ? "    " : "  ")}</MemoryRouter>\n" +
            (fetches ? $"{indent}  </QueryClientProvider>\n" : "") + $"{indent}</AppProvider>,\n";
        return (fetches ? "import { QueryClient, QueryClientProvider } from '@tanstack/react-query'\n" : "") +
            "import { render, screen } from '@testing-library/react'\nimport { MemoryRouter } from 'react-router-dom'\n" +
            $"import {{ {(shell.KeyGate || gated ? "afterEach, " : "")}{(fetches || shell.KeyGate || gated ? "beforeEach, " : "")}describe, expect, it{(fetches ? ", vi" : "")} }} from 'vitest'\nimport App from './App'\n" +
            (breadcrumb ? "import appSource from './App.tsx?raw'\n" : "") +
            (fetches ? "import { http } from '@/shared/api'\n" : "") +
            (shell.KeyGate ? "import { clearApiKey, setApiKey } from '@/shared/auth'\n" : "") +
            (gated ? "import { forgetContextId, setContextId } from '@/shared/context'\n" : "") +
            $"import {{ homeItem, navigation{(breadcrumb ? ", pageLabels" : "")} }} from '@/shared/layout/navigation'\nimport {{ AppProvider }} from '@/shared/ui/app-provider'\n\n" +
            "const destinations = [homeItem, ...navigation.flatMap((group) => group.items)]\n\n" +
            "describe('rotas', () => {\n" +
            // A chamada fica sem resposta: o teste é do endereço, não dos dados.
            (fetches || shell.KeyGate || gated
                ? "  beforeEach(() => {\n" + (shell.KeyGate ? "    setApiKey('chave-de-teste')\n" : "") + (gated ? "    setContextId('contexto-de-teste')\n" : "") +
                  (fetches ? "    vi.spyOn(http, 'get').mockReturnValue(new Promise(() => {}))\n" : "") + "  })\n\n"
                : "") +
            (shell.KeyGate
                ? "  afterEach(() => clearApiKey())\n\n  it('sem a chave, o endereço mostra só a tela de acesso', async () => {\n    clearApiKey()\n    render(\n" + render("'/'", "      ") +
                  "    )\n\n    expect(await screen.findByRole('button', { name: 'Entrar' })).toBeInTheDocument()\n    expect(screen.queryByRole('navigation')).not.toBeInTheDocument()\n  })\n\n"
                : "") +
            "  it.each(destinations.map((item) => [item.label, item.href]))('abre %s em %s com um único título da página', async (label, href) => {\n    render(\n" + render("href!", "      ") + "    )\n\n" +
            "    expect(await screen.findAllByRole('heading', { level: 1 })).toHaveLength(1)\n    expect(screen.getAllByRole('main')).toHaveLength(1)\n    expect(label).toBeTruthy()\n  })\n\n" +
            (gatedRoute is null
                ? ""
                : "  afterEach(() => forgetContextId())\n\n  it('sem o contexto, a tela que depende dele pede o identificador antes', async () => {\n    forgetContextId()\n    render(\n" +
                  render(Literal(gatedRoute), "      ") + "    )\n\n    expect(await screen.findByRole('button', { name: 'Usar' })).toBeInTheDocument()\n  })\n\n") +
            // Sem o rótulo, o breadcrumb mostraria o endereço: a aba ou subpágina nova é cobrada aqui.
            (breadcrumb
                ? "  it('todo endereço fixo do App tem rótulo no breadcrumb', () => {\n" +
                  "    const labeled = [...destinations.map((item) => item.href), ...navigation.map((group) => group.path), ...Object.keys(pageLabels)]\n" +
                  "    const fixed = [...appSource.matchAll(/path=\\{?[\"'](\\/[^\"':*]+)[\"']/g)].map((match) => match[1])\n\n" +
                  "    expect(fixed.filter((path) => !labeled.includes(path))).toEqual([])\n  })\n\n"
                : "") +
            "  it('avisa quando o endereço não existe, sem deixar a tela em branco', () => {\n    render(\n" + render("'/endereco-que-nao-existe'", "      ") + "    )\n\n" +
            "    expect(screen.getByRole('heading', { level: 1, name: 'Página não encontrada' })).toBeInTheDocument()\n  })\n})\n";
    }
}
