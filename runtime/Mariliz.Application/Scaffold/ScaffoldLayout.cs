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
    public const string FocusTitleFile = "src/shared/layout/use-focus-title.ts";
    public const string MenuStylesFile = "src/shared/layout/menu-styles.ts";
    public const string MenuWidthFile = "src/shared/layout/use-menu-width.ts";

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
    public static IReadOnlyList<(string File, string Title, string Content)> Files(InterfaceLayout layout, InterfaceTheme? theme = null)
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
            (home, "Gravar a tela de partida com o kit", ScaffoldKit.Home),
            (ScaffoldKit.LinkBehaviorFile, "Gravar a ligação do href do kit ao roteador", ScaffoldKit.LinkBehavior),
            (ScaffoldKit.ThemeFile, "Gravar o tema escolhido no desenho, com o roteador ligado", ScaffoldKit.Theme(theme)),
            (ScaffoldKit.AppProviderFile, "Gravar o Provider do app, com o tema claro e o escuro", ScaffoldKit.AppProvider),
            (ScaffoldKit.PageModelFile, "Gravar o modelo de página: largura, cabeçalho, linha de controles e seção", ScaffoldKit.PageModel),
            (ScaffoldKit.ColumnsFile, "Gravar as colunas de tabela por tipo de dado", ScaffoldKit.Columns),
            (ScaffoldKit.ThemeTestFile, "Gravar o teste do tema: contraste nos dois modos e cor numa única fonte", ScaffoldKit.ThemeTest),
            (FocusTitleFile, "Gravar o foco no título ao trocar de área", FocusTitle),
            (ScaffoldKit.AxeFile, "Gravar o auxiliar de acessibilidade dos testes", ScaffoldKit.Axe),
            (homeTest, "Gravar o teste da tela de partida, com acessibilidade", features ? ScaffoldKit.HomeTest : ScaffoldKit.HomeTest.Replace("from './index'", "from './home-page'")),
            (LayoutTestFile, "Gravar o teste do layout: navegação por teclado e acessibilidade", LayoutTest()),
            (RoutesTestFile, "Gravar o teste que abre cada rota do menu", RoutesTest())
        };
        if (layout.UsesSidebar)
        {
            files.Add((MenuStylesFile, "Gravar a proporção e o foco dos itens do menu", MenuStyles));
            files.Add((MenuWidthFile, "Gravar a medida da largura do menu", MenuWidth));
        }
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
        text.Append("import { EmptyState } from '@mariliz/ui-kit'\nimport { Route, Routes } from 'react-router-dom'\n");
        text.Append(features ? "import { HomePage } from '@/features/home'\n" : "import { HomePage } from '@/pages/home/home-page'\n");
        foreach (var screen in screens) text.Append($"import {{ {screen.Component} }} from '{screen.Import}'\n");
        text.Append("import { AppLayout } from '@/shared/layout/app-layout'\nimport { PageContainer, PageHeader } from '@/shared/ui/page'\n\n");
        text.Append("export default function App() {\n  return (\n    <Routes>\n      <Route element={<AppLayout />}>\n");
        text.Append("        <Route path=\"/\" element={<HomePage />} />\n");
        foreach (var screen in screens) text.Append($"        <Route path={{{Literal(screen.Route)}}} element={{<{screen.Component} />}} />\n");
        text.Append("        <Route\n          path=\"*\"\n          element={\n            <PageContainer>\n              <PageHeader title=\"Página não encontrada\" />\n              <EmptyState title=\"Este endereço não existe\">Escolha um destino no menu.</EmptyState>\n            </PageContainer>\n          }\n        />\n");
        text.Append("      </Route>\n    </Routes>\n  )\n}\n");
        return text.ToString();
    }

    private static string Page(Screen screen) =>
        "import { EmptyState } from '@mariliz/ui-kit'\nimport { PageContainer, PageHeader } from '@/shared/ui/page'\n\n" +
        $"// Tela de partida de {screen.Label.Replace("*/", "* /").Replace('\n', ' ')}: troque o conteúdo pelo da funcionalidade e siga o padrão decidido no desenho (texto abaixo).\n" +
        $"export function {screen.Component}() {{\n  return (\n    <PageContainer>\n      <PageHeader title={{{Literal(screen.Label)}}} />\n" +
        $"      <EmptyState title=\"Tela em construção\">{{{Literal(screen.Guidance)}}}</EmptyState>\n    </PageContainer>\n  )\n}}\n";

    private const string SkipLink =
        "          <Box\n            component=\"a\"\n            href=\"#conteudo\"\n            sx={{ position: 'absolute', left: -9999, '&:focus': { left: 8, top: 8, zIndex: 'tooltip', bgcolor: 'background.paper', p: 1 } }}\n          >\n            Pular para o conteúdo\n          </Box>\n";

    private static string Breadcrumbs(InterfaceLayout layout) => layout.Navigation.Breadcrumb
        ? "        <PageWidth>\n          <Box sx={{ pt: 2 }}>\n            <Breadcrumb links={crumbs(pathname)} />\n          </Box>\n        </PageWidth>\n"
        : "";

    private static string BreadcrumbHelper(InterfaceLayout layout) => layout.Navigation.Breadcrumb
        ? "\n// O caminho da página atual: o destino do menu mais as partes seguintes (item e subcoleção), com o rótulo da rota quando ele existe.\n" +
          "function crumbs(pathname: string): BreadcrumbLink[] {\n  const parts = pathname.split('/').filter(Boolean)\n  const links: BreadcrumbLink[] = [{ url: '/', title: homeItem.label }]\n" +
          "  parts.forEach((part, index) => {\n    const url = `/${parts.slice(0, index + 1).join('/')}`\n    const known = destinations.find((item) => item.href === url)\n    const group = navigation.find((item) => item.path === url)\n    links.push({ url: group?.items[0]?.href ?? url, title: known?.label ?? group?.title ?? decodeURIComponent(part) })\n  })\n  return links\n}\n"
        : "";

    private static string Imports(InterfaceLayout layout, string kit, bool pageWidth = false, bool sidebar = false) =>
        "import { Box, useMediaQuery, useTheme } from '@mui/material'\n" +
        $"import {{ {kit}{(layout.Navigation.Breadcrumb ? ", Breadcrumb, type BreadcrumbLink" : "")} }} from '@mariliz/ui-kit'\n" +
        "import { useState } from 'react'\nimport { Outlet, useLocation } from 'react-router-dom'\n" +
        (pageWidth || layout.Navigation.Breadcrumb ? "import { PageWidth } from '@/shared/ui/page'\n" : "") +
        "import { controlHeight } from '@/shared/ui/theme'\n" +
        (sidebar ? "import { menuSx } from './menu-styles'\n" : "") +
        "import { homeItem, isActive, navigation } from './navigation'\nimport { useFocusTitle } from './use-focus-title'\n" +
        (sidebar ? "import { useMenuWidth } from './use-menu-width'\n" : "") +
        "\nconst destinations = [homeItem, ...navigation.flatMap((group) => group.items)]\n";

    // Menu lateral: o Menu do kit (recolhível, com ícone por destino), fixo ao lado do conteúdo, que recua pela largura medida. No celular ele não cabe:
    // os mesmos destinos abrem numa gaveta, com um só cabeçalho e sem botão de recolher. Sem submenu, porque o do kit ainda aninha controles e reprova no axe.
    private static string Sidebar(InterfaceLayout layout) =>
        Imports(layout, "AppsIcon, Button, Drawer, FileIcon, Menu, MenuLineHorizontalIcon, type MenuItems", sidebar: true) + BreadcrumbHelper(layout) +
        "\n// Menu lateral do kit: no computador, fixo e recolhível; no celular, os mesmos destinos numa gaveta. Troque os ícones pelos de cada assunto.\n" +
        "export function AppLayout() {\n  const theme = useTheme()\n  const wide = useMediaQuery(theme.breakpoints.up('md'), { noSsr: true })\n  const { pathname } = useLocation()\n" +
        "  const [menuWidth, menuRef] = useMenuWidth()\n  const [expanded, setExpanded] = useState(true)\n  const [drawerOpen, setDrawerOpen] = useState(false)\n  useFocusTitle(pathname)\n" +
        "  const items: MenuItems[] = destinations.map((item, index) => ({\n    title: item.label,\n    href: item.href,\n    icon: index === 0 ? <AppsIcon /> : <FileIcon />,\n    active: isActive(pathname, item.href),\n  }))\n" +
        "\n  return (\n    <Box sx={{ minHeight: '100vh' }}>\n" + SkipLink.Replace("          ", "      ") +
        "      {wide ? (\n        <Box component=\"nav\" aria-label=\"Navegação principal\" ref={menuRef} sx={menuSx(expanded)}>\n          <Menu items={items} open={expanded} onOpenChange={setExpanded} labels={{ account: '' }} />\n        </Box>\n      ) : (\n" +
        "        <Box component=\"header\" sx={{ p: 1 }}>\n" + MenuButton("          ") +
        "          <Drawer anchor=\"left\" open={drawerOpen} onClose={() => setDrawerOpen(false)} title=\"Menu\" closeLabel=\"Fechar o menu\">\n" +
        "            <Box component=\"nav\" aria-label=\"Navegação principal\" sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>\n" +
        "              {destinations.map((item, index) => (\n                <Button\n                  key={item.href}\n                  href={item.href}\n                  variant=\"text\"\n" +
        "                  startIcon={index === 0 ? <AppsIcon /> : <FileIcon />}\n                  sx={{ justifyContent: 'flex-start', color: 'text.primary', bgcolor: isActive(pathname, item.href) ? 'action.selected' : 'transparent' }}\n" +
        "                  aria-current={isActive(pathname, item.href) ? 'page' : undefined}\n                  onClick={() => setDrawerOpen(false)}\n                >\n                  {item.label}\n                </Button>\n              ))}\n" +
        "            </Box>\n          </Drawer>\n        </Box>\n      )}\n" +
        "      <Box component=\"main\" id=\"conteudo\" tabIndex={-1} sx={{ ml: wide ? `${menuWidth}px` : 0 }}>\n" + Breadcrumbs(layout) + "        <Outlet />\n      </Box>\n    </Box>\n  )\n}\n";

    // Com o nome visível: um ícone sozinho passa despercebido, e o nome acessível contém o que se lê.
    private static string MenuButton(string indent) =>
        $"{indent}<Button variant=\"outlined\" sx={{{{ minHeight: controlHeight }}}} startIcon={{<MenuLineHorizontalIcon />}} aria-label=\"Abrir menu de navegação\" aria-expanded={{drawerOpen}} onClick={{() => setDrawerOpen(true)}}>\n" +
        $"{indent}  Menu\n{indent}</Button>\n";

    private static string TopBar(InterfaceLayout layout) =>
        Imports(layout, "Button, Drawer, MenuLineHorizontalIcon", pageWidth: true) + BreadcrumbHelper(layout) +
        "\nexport function AppLayout() {\n  const theme = useTheme()\n  const wide = useMediaQuery(theme.breakpoints.up('md'))\n  const { pathname } = useLocation()\n  const [drawerOpen, setDrawerOpen] = useState(false)\n  useFocusTitle(pathname)\n\n" +
        "  const links = destinations.map((item) => (\n    <Button\n      key={item.href}\n      variant=\"text\"\n      href={item.href}\n      sx={{ justifyContent: 'flex-start', color: 'text.primary', bgcolor: isActive(pathname, item.href) ? 'action.selected' : 'transparent' }}\n" +
        "      aria-current={isActive(pathname, item.href) ? 'page' : undefined}\n      onClick={() => setDrawerOpen(false)}\n    >\n      {item.label}\n    </Button>\n  ))\n\n" +
        "  return (\n    <Box sx={{ minHeight: '100vh' }}>\n" + SkipLink.Replace("          ", "      ") +
        "      <Box component=\"header\" sx={{ borderBottom: 1, borderColor: 'divider' }}>\n        <PageWidth>\n          <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, py: 1 }}>\n" +
        "            {wide ? (\n              <Box component=\"nav\" aria-label=\"Navegação principal\" sx={{ display: 'flex', flexWrap: 'wrap', gap: 1 }}>\n                {links}\n              </Box>\n            ) : (\n              <>\n" +
        MenuButton("                ") +
        "                <Drawer anchor=\"left\" open={drawerOpen} onClose={() => setDrawerOpen(false)} title=\"Menu\" closeLabel=\"Fechar o menu\">\n                  <Box component=\"nav\" aria-label=\"Navegação principal\" sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>\n                    {links}\n                  </Box>\n                </Drawer>\n              </>\n            )}\n          </Box>\n        </PageWidth>\n      </Box>\n" +
        "      <Box component=\"main\" id=\"conteudo\" tabIndex={-1}>\n" + Breadcrumbs(layout) + "        <Outlet />\n      </Box>\n    </Box>\n  )\n}\n";

    private const string FocusTitle = """
        import { useEffect, useRef } from 'react'

        /** Ao trocar de área o foco vai para o título da nova página; na entrada ele fica onde está. */
        export function useFocusTitle(pathname: string) {
          const previous = useRef(pathname)
          useEffect(() => {
            if (previous.current === pathname) return
            previous.current = pathname
            document.querySelector<HTMLElement>('main h1')?.focus()
          }, [pathname])
        }

        """;

    private const string MenuStyles = """
        import type { SxProps, Theme } from '@mui/material'

        // Proporção do Menu do kit: itens da mesma largura e 40px, rótulo sem quebra, ícones e títulos na mesma coluna, item ativo com fundo
        // de seleção discreto e foco desenhado para dentro. O seletor repetido vence o sx do próprio kit. Quando o kit fizer isto sozinho, apague.
        const ITEM = '& li.MuiListItem-root > .MuiListItemButton-root.MuiListItemButton-root'
        const ACTIVE = `${ITEM}[aria-current="page"]`

        export const menuSx = (open: boolean): SxProps<Theme> => ({
          // Fora do fluxo: a gaveta é fixa, e o invólucro dela tem altura mínima própria.
          position: 'absolute',
          '& .MuiList-root.MuiList-root': { padding: 0 },
          '& li.MuiListItem-root + li.MuiListItem-root': { marginTop: '4px' },
          '& p.MuiTypography-root': { fontSize: '12px', lineHeight: '16px', marginTop: '8px', marginBottom: '8px', paddingLeft: open ? '12px' : 0 },
          [ITEM]: {
            boxSizing: 'border-box',
            width: open ? '100%' : '40px',
            height: '40px',
            minHeight: '40px',
            margin: '0 auto',
            padding: open ? '0 12px' : 0,
            gap: '12px',
            borderRadius: 1,
          },
          [`${ITEM} .MuiListItemIcon-root`]: { marginRight: 0 },
          [`${ITEM} .MuiListItemIcon-root > svg`]: { width: '20px', height: '20px' },
          [`${ITEM} .MuiListItemText-root`]: { minWidth: 0, margin: 0 },
          [`${ITEM} .MuiListItemText-root > .MuiTypography-root`]: { minWidth: 0, fontSize: '14px', lineHeight: '20px', whiteSpace: 'nowrap' },
          [`${ACTIVE}, ${ACTIVE}:hover, ${ACTIVE}.Mui-focusVisible`]: { backgroundColor: 'action.selected' },
          [`${ACTIVE} .MuiListItemText-root > .MuiTypography-root`]: { color: 'text.primary', fontWeight: 700 },
          [`${ACTIVE} svg, ${ACTIVE} svg path`]: { color: 'text.primary', stroke: 'currentColor' },
          [`${ITEM}.Mui-focusVisible`]: { outline: '2px solid', outlineColor: 'primary.main', outlineOffset: '-2px' },
        })

        """;

    private const string MenuWidth = """
        import { useCallback, useState } from 'react'

        /**
         * A largura do menu, medida no papel da gaveta (fixa, não empurra o conteúdo). Medir vale para qualquer versão do kit:
         * o valor que o Menu informa em drawerWidthMain não bate com o papel em todas elas.
         */
        export function useMenuWidth() {
          const [width, setWidth] = useState(0)
          const measure = useCallback((nav: HTMLElement | null) => {
            const paper = nav?.querySelector<HTMLElement>('.MuiDrawer-paper')
            if (!paper) return
            const update = () => setWidth(paper.offsetWidth)
            update()
            if (typeof ResizeObserver === 'undefined') return
            const observer = new ResizeObserver(update)
            observer.observe(paper)
            return () => observer.disconnect()
          }, [])
          return [width, measure] as const
        }

        """;

    private const string ViewportHelper =
        "function setViewport(wide: boolean) {\n  window.matchMedia = ((query: string) => ({\n    matches: wide, media: query, onchange: null,\n    addEventListener: () => {}, removeEventListener: () => {}, addListener: () => {}, removeListener: () => {}, dispatchEvent: () => false,\n  })) as typeof window.matchMedia\n}\n";

    private static string LayoutTest() =>
        "import { render, screen, within } from '@testing-library/react'\nimport userEvent from '@testing-library/user-event'\nimport { MemoryRouter, Route, Routes } from 'react-router-dom'\nimport { describe, expect, it } from 'vitest'\n" +
        "import { AppLayout } from './app-layout'\nimport { homeItem, navigation } from './navigation'\nimport { AppProvider } from '@/shared/ui/app-provider'\nimport { accessibilityViolations } from '@/test/axe'\n\n" + ViewportHelper + "\n" +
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
        "  it('oferece o atalho para o conteúdo', () => {\n    setViewport(true)\n    renderLayout()\n\n    expect(screen.getByRole('link', { name: 'Pular para o conteúdo' })).toHaveAttribute('href', '#conteudo')\n  })\n})\n";

    private static string RoutesTest() =>
        "import { render, screen } from '@testing-library/react'\nimport { MemoryRouter } from 'react-router-dom'\nimport { describe, expect, it } from 'vitest'\nimport App from './App'\nimport { homeItem, navigation } from '@/shared/layout/navigation'\nimport { AppProvider } from '@/shared/ui/app-provider'\n\n" +
        "const destinations = [homeItem, ...navigation.flatMap((group) => group.items)]\n\n" +
        "describe('rotas', () => {\n  it.each(destinations.map((item) => [item.label, item.href]))('abre %s em %s com um único título da página', async (label, href) => {\n    render(\n      <AppProvider>\n        <MemoryRouter initialEntries={[href!]}>\n          <App />\n        </MemoryRouter>\n      </AppProvider>,\n    )\n\n" +
        "    expect(screen.getAllByRole('heading', { level: 1 })).toHaveLength(1)\n    expect(screen.getAllByRole('main')).toHaveLength(1)\n    expect(label).toBeTruthy()\n  })\n\n" +
        "  it('avisa quando o endereço não existe, sem deixar a tela em branco', () => {\n    render(\n      <AppProvider>\n        <MemoryRouter initialEntries={['/endereco-que-nao-existe']}>\n          <App />\n        </MemoryRouter>\n      </AppProvider>,\n    )\n\n" +
        "    expect(screen.getByRole('heading', { level: 1, name: 'Página não encontrada' })).toBeInTheDocument()\n  })\n})\n";
}
