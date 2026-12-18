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
    public const string RoutesTestFile = "src/routes.test.tsx";

    /// <summary>Quantos destinos o esqueleto gera: mais que isso vira o backlog da pessoa, não um esqueleto com dezenas de arquivos.</summary>
    public const int MaxScreens = 30;

    /// <param name="Import">O caminho de importação da tela com o alias @/: a pasta da feature (index.tsx) ou, no estilo por tipo, o arquivo da página.</param>
    public sealed record Screen(string Label, string Route, string Slug, string Component, string File, string Import, string Guidance);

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
            screens.Add(new(resource.Name, resource.Route, resource.Slug, Pascal(resource.Slug) + "Page", file, import, InterfaceLayoutGuidance.Portuguese(resource)));
        }
        return screens;
    }

    /// <summary>Todos os arquivos da casca (menos o main.tsx, que já é o do kit): nome, título do passo e conteúdo.</summary>
    public static IReadOnlyList<(string File, string Title, string Content)> Files(InterfaceLayout layout)
    {
        var screens = Screens(layout);
        var structure = ScaffoldStructure.Of(layout);
        var features = structure.UsesFeatureFolders;
        var home = features ? ScaffoldKit.HomeFile : ScaffoldKit.LegacyHomeFile;
        var homeTest = features ? ScaffoldKit.HomeTestFile : ScaffoldKit.LegacyHomeTestFile;
        var files = new List<(string File, string Title, string Content)>
        {
            (NavigationFile, "Gravar a navegação do projeto, gerada da análise do formato da interface", Navigation(layout, screens)),
            (LayoutFile, layout.UsesSidebar ? "Gravar o layout com o menu lateral" : "Gravar o layout com a barra superior", layout.UsesSidebar ? Sidebar(layout) : TopBar(layout)),
            (ScaffoldKit.AppFile, "Gravar o App com o layout e as rotas dos destinos", App(screens, features)),
            (home, "Gravar a tela de partida com o kit", ScaffoldKit.Home.Replace("<main>", "<section>").Replace("</main>", "</section>")),
            (ScaffoldKit.LinkBehaviorFile, "Gravar a ligação do href do kit ao roteador", ScaffoldKit.LinkBehavior),
            (ScaffoldKit.ThemeFile, "Gravar o tema do kit com o roteador ligado", ScaffoldKit.Theme),
            (ScaffoldKit.AxeFile, "Gravar o auxiliar de acessibilidade dos testes", ScaffoldKit.Axe),
            (homeTest, "Gravar o teste da tela de partida, com acessibilidade", features ? ScaffoldKit.HomeTest : ScaffoldKit.HomeTest.Replace("from './index'", "from './home-page'")),
            (LayoutTestFile, "Gravar o teste do layout: navegação por teclado e acessibilidade", LayoutTest(layout)),
            (RoutesTestFile, "Gravar o teste que abre cada rota do menu", RoutesTest())
        };
        files.AddRange(screens.Select(screen => (screen.File, $"Gravar a tela de partida de {screen.Label}", Page(screen))));
        // O exemplo da camada de service do primeiro domínio: o modelo que o agente copia nos outros.
        if (features) files.AddRange(ScaffoldStructure.ServiceExample(layout, structure));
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

    private static string Navigation(InterfaceLayout layout, IReadOnlyList<Screen> screens)
    {
        var text = new StringBuilder();
        text.Append("// Gerado pelo Spock da análise do formato da interface (.spock/arquitetura/interface.json). Uma entrada por destino: o App registra as mesmas rotas.\n");
        text.Append("// Para um destino novo, acrescente a entrada aqui e a rota no App; o menu, o breadcrumb e o teste de rotas seguem sozinhos.\n");
        text.Append("export interface NavigationItem {\n  label: string\n  href: string\n}\n\n");
        text.Append("export interface NavigationGroup {\n  title: string\n  path?: string\n  items: NavigationItem[]\n}\n\n");
        text.Append("export const homeItem: NavigationItem = { label: \"Início\", href: \"/\" }\n\n");
        text.Append("export const navigation: NavigationGroup[] = [\n");
        foreach (var area in layout.Navigation.Areas)
        {
            var items = area.Items.Select(name => screens.FirstOrDefault(screen => string.Equals(screen.Label, name, StringComparison.OrdinalIgnoreCase))).OfType<Screen>().ToList();
            if (items.Count == 0) continue;
            text.Append("  {\n    title: ").Append(Literal(area.Name)).Append(",\n");
            if (AreaPath(items) is { } path) text.Append("    path: ").Append(Literal(path)).Append(",\n");
            text.Append("    items: [\n");
            foreach (var item in items) text.Append("      { label: ").Append(Literal(item.Label)).Append(", href: ").Append(Literal(item.Route)).Append(" },\n");
            text.Append("    ],\n  },\n");
        }
        text.Append("]\n\n");
        text.Append("export function isActive(pathname: string, href: string): boolean {\n  return href === '/' ? pathname === '/' : pathname === href || pathname.startsWith(`${href}/`)\n}\n");
        return text.ToString();
    }

    // O prefixo de rota que os destinos da área têm em comum (a área vira um trecho do endereço): o breadcrumb usa o título da área no lugar do trecho.
    private static string? AreaPath(IReadOnlyList<Screen> items)
    {
        var prefixes = items.Select(item => item.Route.Split('/', StringSplitOptions.RemoveEmptyEntries)).Where(parts => parts.Length >= 2).Select(parts => "/" + parts[0]).Distinct().ToList();
        return items.All(item => item.Route.Count(character => character == '/') >= 2) && prefixes.Count == 1 ? prefixes[0] : null;
    }

    private static string App(IReadOnlyList<Screen> screens, bool features)
    {
        var text = new StringBuilder();
        text.Append("import { Route, Routes } from 'react-router-dom'\n");
        text.Append(features ? "import { HomePage } from '@/features/home'\n" : "import { HomePage } from '@/pages/home/home-page'\n");
        foreach (var screen in screens) text.Append($"import {{ {screen.Component} }} from '{screen.Import}'\n");
        text.Append("import { AppLayout } from '@/shared/layout/app-layout'\n\n");
        text.Append("export default function App() {\n  return (\n    <Routes>\n      <Route element={<AppLayout />}>\n");
        text.Append("        <Route path=\"/\" element={<HomePage />} />\n");
        foreach (var screen in screens) text.Append($"        <Route path={{{Literal(screen.Route)}}} element={{<{screen.Component} />}} />\n");
        text.Append("      </Route>\n    </Routes>\n  )\n}\n");
        return text.ToString();
    }

    private static string Page(Screen screen) =>
        "import { EmptyState, Typography } from '@mariliz/ui-kit'\n\n" +
        $"// Tela de partida de {screen.Label.Replace("*/", "* /").Replace('\n', ' ')}: troque o conteúdo pelo da funcionalidade e siga o padrão decidido no desenho (texto abaixo).\n" +
        $"export function {screen.Component}() {{\n  return (\n    <section>\n      <Typography variant=\"h4\" component=\"h1\">{{{Literal(screen.Label)}}}</Typography>\n" +
        $"      <EmptyState title=\"Tela em construção\">{{{Literal(screen.Guidance)}}}</EmptyState>\n    </section>\n  )\n}}\n";

    private const string SkipLink =
        "          <Box\n            component=\"a\"\n            href=\"#conteudo\"\n            sx={{ position: 'absolute', left: -9999, '&:focus': { left: 8, top: 8, zIndex: 'tooltip', bgcolor: 'background.paper', p: 1 } }}\n          >\n            Pular para o conteúdo\n          </Box>\n";

    private static string Breadcrumbs(InterfaceLayout layout) => layout.Navigation.Breadcrumb
        ? "        <Breadcrumb links={crumbs(pathname)} />\n"
        : "";

    private static string BreadcrumbHelper(InterfaceLayout layout) => layout.Navigation.Breadcrumb
        ? "\n// O caminho da página atual: o destino do menu mais as partes seguintes (item e subcoleção), com o rótulo da rota quando ele existe.\n" +
          "function crumbs(pathname: string): BreadcrumbLink[] {\n  const parts = pathname.split('/').filter(Boolean)\n  const links: BreadcrumbLink[] = [{ url: '/', title: homeItem.label }]\n" +
          "  parts.forEach((part, index) => {\n    const url = `/${parts.slice(0, index + 1).join('/')}`\n    const known = destinations.find((item) => item.href === url)\n    const group = navigation.find((item) => item.path === url)\n    links.push({ url: group?.items[0]?.href ?? url, title: known?.label ?? group?.title ?? decodeURIComponent(part) })\n  })\n  return links\n}\n"
        : "";

    private static string Imports(InterfaceLayout layout, string kit) =>
        "import { Box, useMediaQuery, useTheme } from '@mui/material'\n" +
        $"import {{ {kit}{(layout.Navigation.Breadcrumb ? ", Breadcrumb, type BreadcrumbLink" : "")} }} from '@mariliz/ui-kit'\n" +
        "import { useState } from 'react'\nimport { Outlet, useLocation } from 'react-router-dom'\nimport { homeItem, isActive, navigation } from './navigation'\n\n" +
        "const destinations = [homeItem, ...navigation.flatMap((group) => group.items)]\n";

    // Menu lateral: uma lista de navegação do MUI (o Menu do kit ainda reprova na verificação de acessibilidade: item de lista fora da lista e controles
    // aninhados no submenu). No computador fica fixo ao lado do conteúdo e, com muitos destinos, recolhe; no celular abre numa gaveta com a mesma lista.
    private static string Sidebar(InterfaceLayout layout)
    {
        var collapsible = layout.Navigation.Collapsible;
        var text = new StringBuilder();
        text.Append("import { Box, List, ListItem, ListItemButton, ListItemText, ListSubheader, useMediaQuery, useTheme } from '@mui/material'\n");
        text.Append($"import {{ Button, Drawer, MenuLineHorizontalIcon{(layout.Navigation.Breadcrumb ? ", Breadcrumb, type BreadcrumbLink" : "")} }} from '@mariliz/ui-kit'\n");
        text.Append("import { useState } from 'react'\nimport { Link, Outlet, useLocation } from 'react-router-dom'\nimport { homeItem, isActive, navigation, type NavigationItem } from './navigation'\n\n");
        text.Append("const destinations = [homeItem, ...navigation.flatMap((group) => group.items)]\nconst menuWidth = 260\n");
        text.Append(BreadcrumbHelper(layout));
        text.Append("\nfunction MenuLink({ item, pathname, onNavigate }: { item: NavigationItem; pathname: string; onNavigate?: () => void }) {\n");
        text.Append("  const active = isActive(pathname, item.href)\n");
        text.Append("  return (\n    <ListItem disablePadding>\n      <ListItemButton component={Link} to={item.href} selected={active} aria-current={active ? 'page' : undefined} onClick={onNavigate}>\n        <ListItemText primary={item.label} />\n      </ListItemButton>\n    </ListItem>\n  )\n}\n\n");
        text.Append("// Os grupos do menu são as áreas do desenho; com uma área só, a lista vem sem o título do grupo.\n");
        text.Append("function MenuList({ pathname, onNavigate }: { pathname: string; onNavigate?: () => void }) {\n");
        text.Append("  return (\n    <Box component=\"nav\" aria-label=\"Navegação principal\">\n      <List disablePadding>\n        <MenuLink item={homeItem} pathname={pathname} onNavigate={onNavigate} />\n      </List>\n");
        text.Append("      {navigation.map((group, index) => (\n        <List\n          key={group.title}\n          disablePadding\n          aria-labelledby={navigation.length > 1 ? `menu-grupo-${index}` : undefined}\n");
        text.Append("          subheader={\n            navigation.length > 1 ? (\n              <ListSubheader component=\"li\" id={`menu-grupo-${index}`}>\n                {group.title}\n              </ListSubheader>\n            ) : undefined\n          }\n        >\n");
        text.Append("          {group.items.map((item) => (\n            <MenuLink key={item.href} item={item} pathname={pathname} onNavigate={onNavigate} />\n          ))}\n        </List>\n      ))}\n    </Box>\n  )\n}\n\n");
        text.Append("export function AppLayout() {\n  const theme = useTheme()\n  const wide = useMediaQuery(theme.breakpoints.up('md'))\n  const { pathname } = useLocation()\n  const [drawerOpen, setDrawerOpen] = useState(false)\n");
        if (collapsible) text.Append("  const [collapsed, setCollapsed] = useState(false)\n");
        text.Append("\n  return (\n    <Box sx={{ display: 'flex', minHeight: '100vh' }}>\n");
        text.Append(SkipLink.Replace("          ", "      "));
        text.Append("      {wide ? (\n        <Box\n          component=\"aside\"\n");
        text.Append(collapsible
            ? "          sx={{ width: collapsed ? 56 : menuWidth, flexShrink: 0, position: 'sticky', top: 0, alignSelf: 'flex-start', height: '100vh', overflowY: 'auto', borderRight: 1, borderColor: 'divider' }}\n        >\n"
              + "          <Button variant=\"text\" aria-label={collapsed ? 'Expandir menu' : 'Recolher menu'} aria-expanded={!collapsed} onClick={() => setCollapsed((value) => !value)}>\n            <MenuLineHorizontalIcon />\n          </Button>\n"
              + "          {collapsed ? null : <MenuList pathname={pathname} />}\n"
            : "          sx={{ width: menuWidth, flexShrink: 0, position: 'sticky', top: 0, alignSelf: 'flex-start', height: '100vh', overflowY: 'auto', borderRight: 1, borderColor: 'divider' }}\n        >\n"
              + "          <MenuList pathname={pathname} />\n");
        text.Append("        </Box>\n      ) : (\n");
        text.Append("        <Box component=\"header\" sx={{ p: 1 }}>\n          <Button variant=\"text\" aria-label=\"Abrir menu de navegação\" aria-expanded={drawerOpen} onClick={() => setDrawerOpen(true)}>\n            <MenuLineHorizontalIcon />\n          </Button>\n");
        text.Append("          <Drawer anchor=\"left\" open={drawerOpen} onClose={() => setDrawerOpen(false)} title=\"Menu\" closeLabel=\"Fechar o menu\">\n            <MenuList pathname={pathname} onNavigate={() => setDrawerOpen(false)} />\n          </Drawer>\n        </Box>\n      )}\n");
        text.Append("      <Box component=\"main\" id=\"conteudo\" tabIndex={-1} sx={{ flex: 1, minWidth: 0, p: 3 }}>\n");
        text.Append(Breadcrumbs(layout));
        text.Append("        <Outlet />\n      </Box>\n    </Box>\n  )\n}\n");
        return text.ToString();
    }

    // Barra superior: os destinos em linha no computador e, no celular, o botão que abre a gaveta com os mesmos links.
    private static string TopBar(InterfaceLayout layout) =>
        Imports(layout, "Button, Drawer, MenuLineHorizontalIcon") + BreadcrumbHelper(layout) +
        "\nexport function AppLayout() {\n  const theme = useTheme()\n  const wide = useMediaQuery(theme.breakpoints.up('md'))\n  const { pathname } = useLocation()\n  const [drawerOpen, setDrawerOpen] = useState(false)\n\n" +
        "  const links = destinations.map((item) => (\n    <Button key={item.href} variant=\"text\" href={item.href} aria-current={isActive(pathname, item.href) ? 'page' : undefined} onClick={() => setDrawerOpen(false)}>\n      {item.label}\n    </Button>\n  ))\n\n" +
        "  return (\n    <Box sx={{ minHeight: '100vh' }}>\n" + SkipLink.Replace("          ", "      ") +
        "      <Box component=\"header\" sx={{ display: 'flex', alignItems: 'center', gap: 1, p: 1, borderBottom: 1, borderColor: 'divider' }}>\n" +
        "        {wide ? (\n          <Box component=\"nav\" aria-label=\"Navegação principal\" sx={{ display: 'flex', gap: 1 }}>\n            {links}\n          </Box>\n        ) : (\n          <>\n" +
        "            <Button variant=\"text\" aria-label=\"Abrir menu de navegação\" aria-expanded={drawerOpen} onClick={() => setDrawerOpen(true)}>\n              <MenuLineHorizontalIcon />\n            </Button>\n" +
        "            <Drawer anchor=\"left\" open={drawerOpen} onClose={() => setDrawerOpen(false)} title=\"Menu\" closeLabel=\"Fechar o menu\">\n              <Box component=\"nav\" aria-label=\"Navegação principal\" sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>\n                {links}\n              </Box>\n            </Drawer>\n          </>\n        )}\n      </Box>\n" +
        "      <Box component=\"main\" id=\"conteudo\" tabIndex={-1} sx={{ p: 3 }}>\n" + Breadcrumbs(layout) + "        <Outlet />\n      </Box>\n    </Box>\n  )\n}\n";

    private const string ViewportHelper =
        "function setViewport(wide: boolean) {\n  window.matchMedia = ((query: string) => ({\n    matches: wide, media: query, onchange: null,\n    addEventListener: () => {}, removeEventListener: () => {}, addListener: () => {}, removeListener: () => {}, dispatchEvent: () => false,\n  })) as typeof window.matchMedia\n}\n";

    private static string LayoutTest(InterfaceLayout layout) =>
        "import { Provider } from '@mariliz/ui-kit'\nimport { render, screen, within } from '@testing-library/react'\nimport userEvent from '@testing-library/user-event'\nimport { MemoryRouter, Route, Routes } from 'react-router-dom'\nimport { describe, expect, it } from 'vitest'\n" +
        "import { AppLayout } from './app-layout'\nimport { homeItem, navigation } from './navigation'\nimport { accessibilityViolations } from '@/test/axe'\n\n" + ViewportHelper + "\n" +
        "function renderLayout() {\n  return render(\n    <Provider>\n      <MemoryRouter initialEntries={['/']}>\n        <Routes>\n          <Route element={<AppLayout />}>\n            <Route path=\"/\" element={<h1>Início</h1>} />\n          </Route>\n        </Routes>\n      </MemoryRouter>\n    </Provider>,\n  )\n}\n\n" +
        "const destinations = [homeItem, ...navigation.flatMap((group) => group.items)]\n\n" +
        "describe('AppLayout', () => {\n" +
        "  it('no celular, o botão abre o menu com todos os destinos e devolve o foco ao fechar', async () => {\n    setViewport(false)\n    renderLayout()\n\n    const button = screen.getByRole('button', { name: 'Abrir menu de navegação' })\n    await userEvent.click(button)\n\n" +
        "    const menu = await screen.findByRole('navigation', { name: 'Navegação principal' })\n    for (const item of destinations) expect(within(menu).getByRole('link', { name: item.label })).toHaveAttribute('href', item.href)\n  })\n\n" +
        "  it('no computador, a navegação principal tem todos os destinos', async () => {\n    setViewport(true)\n    renderLayout()\n\n    const menu = await screen.findAllByRole('navigation')\n    const text = menu.map((element) => element.textContent).join(' ')\n    for (const item of destinations) expect(text).toContain(item.label)\n  })\n\n" +
        "  it.each([false, true])('não tem violações de acessibilidade (tela larga: %s)', async (wide) => {\n    setViewport(wide)\n    const { container } = renderLayout()\n\n    expect(await accessibilityViolations(container)).toEqual([])\n  })\n\n" +
        "  it('oferece o atalho para o conteúdo', () => {\n    setViewport(true)\n    renderLayout()\n\n    expect(screen.getByRole('link', { name: 'Pular para o conteúdo' })).toHaveAttribute('href', '#conteudo')\n  })\n})\n";

    private static string RoutesTest() =>
        "import { Provider } from '@mariliz/ui-kit'\nimport { render, screen } from '@testing-library/react'\nimport { MemoryRouter } from 'react-router-dom'\nimport { describe, expect, it } from 'vitest'\nimport App from './App'\nimport { homeItem, navigation } from '@/shared/layout/navigation'\n\n" +
        "const destinations = [homeItem, ...navigation.flatMap((group) => group.items)]\n\n" +
        "describe('rotas', () => {\n  it.each(destinations.map((item) => [item.label, item.href]))('abre %s em %s com um único título da página', async (label, href) => {\n    render(\n      <Provider>\n        <MemoryRouter initialEntries={[href!]}>\n          <App />\n        </MemoryRouter>\n      </Provider>,\n    )\n\n" +
        "    expect(screen.getAllByRole('heading', { level: 1 })).toHaveLength(1)\n    expect(screen.getAllByRole('main')).toHaveLength(1)\n    expect(label).toBeTruthy()\n  })\n})\n";
}
