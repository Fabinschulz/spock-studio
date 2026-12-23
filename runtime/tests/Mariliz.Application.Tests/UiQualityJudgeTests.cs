using System.Text.Json.Nodes;
using Mariliz.Application.Design;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Scaffold;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// As regras de qualidade visual e de uso (QR-UI-011 a 020): só com o kit como design system, só no que o diff acrescenta, sempre como
// ponto a conferir. Cada regra tem o caso que ela pega e o parecido que ela deixa passar.
public sealed class UiQualityJudgeTests : IDisposable
{
    private const string Theme = """{"proposal": "petroleo", "mode": "system", "density": "compact", "chosenBy": "pessoa"}""";
    private const string Chosen = """{"designSystem": {"choice": "kit", "package": "@mariliz/ui-kit", "reason": "Padrão.", "requirements": [], "theme": """ + Theme + """}}""";
    private const string Unchosen = """{"designSystem": {"choice": "kit", "package": "@mariliz/ui-kit", "reason": "Padrão.", "requirements": []}}""";
    private const string Other = """{"designSystem": {"choice": "other", "identity": "Guia de marca", "reason": "x", "requirements": []}}""";

    private readonly TempProject _project = new();
    private readonly string _projectId;
    private readonly CodeReviewService _service;

    public UiQualityJudgeTests()
    {
        var engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        _project.Write("package.json", """{"name": "web", "dependencies": {"react": "19.0.0"}}""");
        _project.Write(".gitignore", "node_modules\n");
        _project.Git("init", "-b", "main");
        Commit("inicio");
        _projectId = engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        var files = new TestFilesFactory();
        _service = new CodeReviewService(engine.Workspace, new GitChangeReader(new SystemProcessRunner(), files), new FileReviewStore(_project.DataDir), new FakeClock(), files, new MemoryAudit());
    }

    public void Dispose() => _project.Dispose();

    private void Commit(string message)
    {
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", message);
    }

    private void Decide(string json)
    {
        _project.Write(".spock/arquitetura/interface.json", json);
        Commit("decisao de design system");
    }

    // Um kit de mentira com o mesmo desenho de declarações do pacote: reexportação em cadeia, tipos e ícones.
    private void InstallKit()
    {
        const string root = "node_modules/@mariliz/ui-kit";
        _project.Write($"{root}/package.json", """{"name": "@mariliz/ui-kit", "version": "0.11.2", "exports": {".": {"types": "./dist/index.d.ts"}}}""");
        _project.Write($"{root}/dist/index.d.ts", "export * from './components';\nexport * from './theme';\n");
        _project.Write($"{root}/dist/theme.d.ts", "export declare function initializeTheme(options: unknown): unknown;\nexport declare const Provider: unknown;\n");
        _project.Write($"{root}/dist/components/index.d.ts",
            "export { Button } from './Button';\nexport { Modal, type ModalProps } from './Modal';\nexport type { MenuItems } from './Menu';\n" +
            "export declare const Menu: unknown;\nexport declare const ErrorState: unknown;\nexport declare const SelectField: unknown;\nexport declare const Breadcrumb: unknown;\n" +
            "export declare const AppsIcon: unknown;\nexport declare const Typography: unknown;\n");
    }

    private async Task<ReviewRecord> Review(string path, string content)
    {
        _project.Write(path, content);
        return await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);
    }

    private static List<ReviewFinding> Of(ReviewRecord review, string rule) => [.. review.Findings.Where(finding => finding.RuleId == rule)];

    private static IEnumerable<string> NewRules(ReviewRecord review) =>
        review.Findings.Select(finding => finding.RuleId).Distinct().Where(rule => string.CompareOrdinal(rule, "QR-UI-011") >= 0 && rule.StartsWith("QR-UI-", StringComparison.Ordinal));

    private const string Screen = "src/features/orders/index.tsx";

    [Fact]
    public void O_inventario_vem_das_declaracoes_do_kit_instalado_sem_tipos_nem_icones()
    {
        InstallKit();

        var inventory = UiKitInventory.Read(new TestFilesFactory().Open(_project.Root))!;

        Assert.Equal("0.11.2", inventory.Version);
        Assert.Equal(["Breadcrumb", "Button", "ErrorState", "Menu", "Modal", "Provider", "SelectField", "Typography"], inventory.Components);
    }

    [Fact]
    public async Task Tema_sem_escolha_da_pessoa_e_apontado_e_o_escolhido_nao()
    {
        Decide(Unchosen);
        var open = await Review(Screen, "export function Orders() {\n  return <section>Pedidos</section>\n}\n");
        Assert.Equal(Screen, Assert.Single(Of(open, ReviewRules.UiThemeNotChosen)).Path);

        Decide(Chosen);
        _project.Write(Screen, "export function Orders() {\n  return <section>Pedidos do dia</section>\n}\n");
        var chosen = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);
        Assert.Empty(Of(chosen, ReviewRules.UiThemeNotChosen));
    }

    [Theory]
    [InlineData("src/App.tsx", "import { Provider } from '@mariliz/ui-kit'\n\nexport const App = () => (\n  <Provider>\n    <Routes />\n  </Provider>\n)\n", true)]
    [InlineData("src/App.tsx", "import { dark, light, Provider } from '@mariliz/ui-kit'\n\nexport const themes = { light, dark }\n", true)]
    [InlineData("src/App.tsx", "import { Provider } from '@mariliz/ui-kit'\nimport { themes } from './theme'\n\nexport const App = () => <Provider theme={themes.light}><Routes /></Provider>\n", false)]
    [InlineData("src/shared/ui/theme.ts", "import { initializeTheme } from '@mariliz/ui-kit'\nexport const theme = initializeTheme({ mode: 'light' })\n", true)]
    [InlineData("src/shared/ui/theme.ts", "import { initializeTheme } from '@mariliz/ui-kit'\nexport const theme = initializeTheme({ mode: 'light', overrides: { palette: { primary: { main: '#0f6e6a' } } } })\n", true)]
    [InlineData("src/shared/ui/theme.ts", "import { initializeTheme } from '@mariliz/ui-kit'\nexport const theme = initializeTheme({ mode: 'light', overrides: { palette: { primary: { main: '#0f6e6a' } }, components: { MuiCssBaseline: { styleOverrides: { html: { colorScheme: 'light' } } } } } })\n", false)]
    public async Task Tema_escolhido_que_o_app_nao_usa_e_apontado(string path, string content, bool flagged)
    {
        Decide(Chosen);

        var review = await Review(path, content);

        Assert.Equal(flagged, Of(review, ReviewRules.UiThemeNotApplied).Count > 0);
    }

    [Theory]
    [InlineData("<Box sx={{ color: '#ff0000' }}>x</Box>", true)]
    [InlineData("<Box sx={{ bgcolor: 'rgba(0, 0, 0, 0.5)' }}>x</Box>", true)]
    [InlineData("<Box sx={{ color: 'primary.main', borderColor: 'divider' }}>x</Box>", false)]
    [InlineData("<a href=\"#add\">Ir</a>", false)]
    [InlineData("// color: '#ff0000'", false)]
    public async Task Cor_escrita_na_tela_e_apontada(string line, bool flagged)
    {
        Decide(Chosen);

        var review = await Review(Screen, $"export function Orders() {{\n  return (\n    {line}\n  )\n}}\n");

        Assert.Equal(flagged, Of(review, ReviewRules.UiLooseColor).Count > 0);
    }

    [Fact]
    public async Task Componente_do_kit_importado_do_mui_e_menu_feito_a_mao_sao_apontados()
    {
        Decide(Chosen);
        InstallKit();

        var review = await Review("src/shared/layout/side-menu.tsx", """
            import { Link } from 'react-router-dom'
            import {
              Box,
              Dialog,
              List,
              ListItemButton,
            } from '@mui/material'

            export const SideMenu = () => (
              <Box component="nav">
                <List>
                  <ListItemButton component={Link} to="/pedidos">Pedidos</ListItemButton>
                </List>
              </Box>
            )
            """);

        var findings = Of(review, ReviewRules.UiKitReimplemented);
        Assert.Equal(2, findings.Count);
        Assert.Contains(findings, finding => finding.Description.Contains("Dialog (no kit: Modal)", StringComparison.Ordinal) && !finding.Description.Contains("Box", StringComparison.Ordinal));
        Assert.Contains(findings, finding => finding.Description.Contains("o kit instalado exporta o Menu", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pecas_de_layout_do_mui_e_lista_que_nao_navega_nao_sao_apontadas()
    {
        Decide(Chosen);
        InstallKit();

        var review = await Review(Screen,
            "import { Box, List, ListItemButton, Menu, Stack, Typography } from '@mui/material'\n\n" +
            "export const Orders = ({ pick }: { pick: () => void }) => (\n  <List>\n    <ListItemButton onClick={pick}>Um</ListItemButton>\n  </List>\n)\n");

        Assert.Empty(Of(review, ReviewRules.UiKitReimplemented));
    }

    [Fact]
    public async Task Sem_o_kit_instalado_o_reuso_nao_e_julgado_e_a_revisao_diz_por_que()
    {
        Decide(Chosen);

        var review = await Review(Screen, "import { Dialog } from '@mui/material'\nexport const Orders = () => <Dialog open />\n");

        Assert.Empty(Of(review, ReviewRules.UiKitReimplemented));
        Assert.Contains(review.Limitations, item => item.Contains("não está instalado", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Campo_e_botao_em_linha_feita_a_mao_e_filtro_esticado_sao_apontados_e_o_modelo_de_pagina_passa()
    {
        Decide(Chosen);
        const string loose = """
            export const TenantPicker = () => (
              <Box sx={{ display: 'flex', gap: 1 }}>
                <TextField size="small" label="Tenant" />
                <Button variant="contained">Usar</Button>
              </Box>
            )
            export const StatusFilter = () => <SelectField label="Status" options={options} />
            """;

        var review = await Review(Screen, loose);
        Assert.Equal(2, Of(review, ReviewRules.UiUnevenProportion).Count);

        var fixedUp = loose.Replace("<Box sx={{ display: 'flex', gap: 1 }}>", "<ControlRow>").Replace("</Box>", "</ControlRow>")
            .Replace("<SelectField label", "<SelectField fullWidth={false} label");
        var clean = await Review(Screen, fixedUp);
        Assert.Empty(Of(clean, ReviewRules.UiUnevenProportion));
    }

    [Fact]
    public async Task Formulario_em_coluna_nao_pede_o_controlrow()
    {
        Decide(Chosen);

        var review = await Review(Screen, """
            export const Form = () => (
              <Box sx={{ display: 'flex', flexDirection: 'column' }}>
                <TextFormField name="nome" label="Nome" />
                <Button type="submit">Salvar</Button>
              </Box>
            )
            """);

        Assert.Empty(Of(review, ReviewRules.UiUnevenProportion));
    }

    [Fact]
    public async Task Conteudo_sem_largura_maxima_e_apontado_so_na_casca_sem_modelo_de_pagina()
    {
        Decide(Chosen);
        const string shell = "export const AppShell = () => (\n  <Box component=\"main\">\n    <Outlet />\n  </Box>\n)\n";

        var review = await Review("src/shared/layout/app-shell.tsx", shell);
        Assert.Single(Of(review, ReviewRules.UiUnboundedContent));

        _project.Write("src/shared/ui/page/index.tsx", "export const PageContainer = () => null\n");
        var withModel = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);
        Assert.Empty(Of(withModel, ReviewRules.UiUnboundedContent));

        var screen = await Review("src/screens/Orders.tsx", "export const Orders = () => <main><h1>Pedidos</h1></main>\n");
        Assert.Empty(Of(screen, ReviewRules.UiUnboundedContent));
    }

    [Theory]
    [InlineData("src/features/orders/index.tsx", "<Box sx={{ mb: 5 }}>x</Box>", true)]
    [InlineData("src/features/orders/index.tsx", "<Box sx={{ p: 2, px: 3, mt: 1, gap: 2 }}>x</Box>", true)]
    [InlineData("src/features/orders/index.tsx", "<Box style={{ padding: '12px' }}>x</Box>", true)]
    [InlineData("src/features/orders/index.tsx", "<Box sx={{ mt: 2 }}>x</Box>", false)]
    [InlineData("src/features/orders/index.tsx", "<Chart options={{ m: 'auto', p: value }} />", false)]
    [InlineData("src/shared/ui/page/index.tsx", "<Box sx={{ p: 2, px: 3, mt: 1, gap: 8 }}>x</Box>", false)]
    public async Task Espacamento_solto_na_tela_e_apontado_e_o_do_modelo_de_pagina_nao(string path, string line, bool flagged)
    {
        Decide(Chosen);

        var review = await Review(path, $"export function Orders() {{\n  return (\n    {line}\n  )\n}}\n");

        Assert.Equal(flagged, Of(review, ReviewRules.UiLooseSpacing).Count > 0);
    }

    [Theory]
    [InlineData("{error && <Typography>Falhou</Typography>}", true)]
    [InlineData("{query.isError && (\n      <p>Falhou</p>\n    )}", true)]
    [InlineData("<Typography color=\"error\">Falhou</Typography>", true)]
    [InlineData("{orders.length === 0 && <Typography>Nada</Typography>}", true)]
    [InlineData("{error && <ErrorState title=\"Falhou\" />}", false)]
    [InlineData("{orders.length === 0 && <EmptyState title=\"Nada\" />}", false)]
    [InlineData("{orders.length > 0 && <Typography>{orders.length}</Typography>}", false)]
    public async Task Erro_e_vazio_em_texto_solto_sao_apontados(string jsx, bool flagged)
    {
        Decide(Chosen);

        var review = await Review(Screen, $"export function Orders() {{\n  return (\n    <>\n    {jsx}\n    </>\n  )\n}}\n");

        Assert.Equal(flagged, Of(review, ReviewRules.UiLooseFeedback).Count > 0);
    }

    [Theory]
    [InlineData("<TextFormField name=\"baseUrl\" label=\"Endereço do servidor\" />", true)]
    [InlineData("<TextField\n      label=\"URL da API\"\n      onChange={(event) => setUrl(event.target.value)}\n    />", true)]
    [InlineData("<TextFormField name=\"baseUrl\" label=\"Endereço do servidor\" helperText=\"Deixe vazio para usar o endereço deste site.\" />", false)]
    [InlineData("<TextFormField name=\"baseUrl\" label=\"Endereço do servidor\" required />", false)]
    [InlineData("<TextFormField name=\"street\" label=\"Endereço\" />", false)]
    public async Task Campo_opcional_de_endereco_sem_explicacao_e_apontado(string jsx, bool flagged)
    {
        Decide(Chosen);

        var review = await Review(Screen, $"export function Orders() {{\n  return (\n    {jsx}\n  )\n}}\n");

        Assert.Equal(flagged, Of(review, ReviewRules.UiUnexplainedAddress).Count > 0);
    }

    [Theory]
    [InlineData("import { Drawer, Menu } from '@mariliz/ui-kit'\nexport const Nav = () => (\n  <Drawer open title=\"Menu\">\n    <Menu items={items} />\n  </Drawer>\n)\n", true)]
    [InlineData("import { Drawer, Menu } from '@mariliz/ui-kit'\nexport const Nav = () => (\n  <>\n    <Menu items={items} />\n    <Drawer open title=\"Filtros\">x</Drawer>\n  </>\n)\n", false)]
    public async Task Menu_do_kit_dentro_de_gaveta_e_apontado(string content, bool flagged)
    {
        Decide(Chosen);
        InstallKit();

        var review = await Review(Screen, content);

        Assert.Equal(flagged, Of(review, ReviewRules.UiKitReimplemented).Count > 0);
    }

    [Theory]
    [InlineData("<FormProvider>\n      <TextFormField name=\"tenant\" />\n      <Button type=\"submit\">Usar</Button>\n    </FormProvider>", true)]
    [InlineData("<FormProvider>\n      <ControlRow>\n        <TextFormField name=\"tenant\" />\n        <Button type=\"submit\">Usar</Button>\n      </ControlRow>\n    </FormProvider>", false)]
    [InlineData("<FormProvider>\n      <TextFormField name=\"nome\" />\n      <TextFormField name=\"email\" />\n      <Button type=\"submit\">Salvar</Button>\n    </FormProvider>", false)]
    [InlineData("<Modal open>\n      <form>\n        <TextFormField name=\"motivo\" />\n        <Button type=\"submit\">Salvar</Button>\n      </form>\n    </Modal>", false)]
    public async Task Formulario_de_um_campo_esticado_e_apontado(string jsx, bool flagged)
    {
        Decide(Chosen);

        var review = await Review(Screen, $"export function Orders() {{\n  return (\n    {jsx}\n  )\n}}\n");

        Assert.Equal(flagged, Of(review, ReviewRules.UiUnevenProportion).Count > 0);
    }

    [Theory]
    [InlineData("{ field: 'a', headerName: 'A', width: 500 },\n  { field: 'b', headerName: 'B', width: 400 },\n  { field: 'c', headerName: 'C', width: 300 },", true)]
    [InlineData("{ field: 'a', headerName: 'A', renderCell: ({ value }) => <Typography noWrap>{value}</Typography> },", true)]
    [InlineData("{ field: 'a', headerName: 'A', flex: 1, minWidth: 500 },\n  { field: 'b', headerName: 'B', width: 120 },", false)]
    [InlineData("{ field: 'a', headerName: 'A', renderCell: () => <Box sx={{ width: 700 }} /> },\n  { field: 'b', headerName: 'B', renderCell: () => <img style={{ width: 600 }} /> },", false)]
    public async Task Tabela_que_corta_ou_rola_para_o_lado_e_apontada(string columns, bool flagged)
    {
        Decide(Chosen);

        var review = await Review(Screen, $"export const columns = [\n  {columns}\n]\n");

        Assert.Equal(flagged, Of(review, ReviewRules.UiUnevenProportion).Count > 0);
    }

    [Theory]
    [InlineData("<Menu items={items} />\n      <Box component=\"main\">x</Box>", true)]
    [InlineData("<a href=\"#conteudo\">Pular</a>\n      <Menu items={items} />\n      <Box component=\"main\" id=\"conteudo\">x</Box>", false)]
    [InlineData("<SkipLink />\n      <Menu items={items} />\n      <Box component=\"main\">x</Box>", false)]
    [InlineData("<Box component=\"main\">x</Box>", false)]
    public async Task Casca_com_menu_sem_atalho_para_o_conteudo_e_apontada(string jsx, bool flagged)
    {
        Decide(Chosen);

        var review = await Review("src/shared/layout/app-layout.tsx", $"export function AppLayout() {{\n  return (\n    <Box>\n      {jsx}\n    </Box>\n  )\n}}\n");

        Assert.Equal(flagged, Of(review, ReviewRules.UiShellWithoutSkipLink).Count > 0);
    }

    // O que o motor gera tem de passar na própria revisão: é o teste que impede o gerador e os juízes de se afastarem.
    [Theory]
    [InlineData(8, false)]
    [InlineData(2, false)]
    [InlineData(0, false)]
    [InlineData(8, true)]
    [InlineData(0, true)]
    public async Task O_esqueleto_gerado_nao_tem_nenhum_achado_de_interface(int destinations, bool keyGate)
    {
        Decide(Chosen);
        InstallKit();
        var theme = InterfaceTheme.From((JsonObject)JsonNode.Parse(Theme)!)!;
        var files = Skeleton(destinations, theme, keyGate);
        foreach (var (file, _, content) in files) _project.Write(file, content);

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        Assert.Empty(review.Findings.Where(finding => finding.RuleId.StartsWith("QR-UI-", StringComparison.Ordinal))
            .Select(finding => $"{finding.RuleId} {finding.Path} {finding.Description}"));
    }

    private static IReadOnlyList<(string File, string Title, string Content)> Skeleton(int destinations, InterfaceTheme theme, bool keyGate = false)
    {
        if (destinations == 0)
            return
            [
                (ScaffoldKit.ThemeFile, "", ScaffoldKit.Theme(theme)), (ScaffoldKit.AppProviderFile, "", ScaffoldKit.AppProvider),
                (ScaffoldKit.PageModelFile, "", ScaffoldKit.PageModel), (ScaffoldKit.ColumnsFile, "", ScaffoldKit.Columns),
                (ScaffoldKit.AppFile, "", keyGate ? ScaffoldKit.AppBehindKey(features: true) : ScaffoldKit.App), (ScaffoldKit.HomeFile, "", ScaffoldKit.Home),
                .. keyGate ? ScaffoldAccess.Files(features: true) : [],
                .. ScaffoldExperience.Files
            ];
        var resources = Enumerable.Range(1, destinations).Select(number =>
            new ResourceSignal($"Recurso {number}", Create: true, Update: true, Delete: true, Fields: destinations > 2 ? 10 : 3, Filters: 2, Paginated: true,
                Area: destinations > 2 ? (number <= 4 ? "Operação" : "Administração") : null)).ToList();
        var areas = resources.Select(resource => resource.Area).OfType<string>().Distinct().ToList();
        return ScaffoldLayout.Files(InterfaceLayoutAnalyzer.Analyze(new InterfaceSignals(resources, areas, 1, true, false, false, true, true, false, destinations * 3)), theme, new("Painel", keyGate));
    }

    [Theory]
    [InlineData(Other)]
    [InlineData(null)]
    public async Task Sem_o_kit_como_design_system_nenhuma_das_regras_novas_vale(string? decision)
    {
        if (decision is not null) Decide(decision);
        InstallKit();

        var review = await Review(Screen, """
            import { Dialog, TextField } from '@mui/material'

            export const Orders = () => (
              <Box component="main" sx={{ display: 'flex', p: 9, color: '#f00' }}>
                {error && <Typography color="error">Falhou</Typography>}
                <TextField label="URL do servidor" />
                <Button>Ir</Button>
              </Box>
            )
            """);

        Assert.Empty(NewRules(review));
        Assert.DoesNotContain(review.RulesApplied, rule => string.CompareOrdinal(rule, "QR-UI-011") >= 0 && string.CompareOrdinal(rule, "QR-UI-020") <= 0);
    }
}
