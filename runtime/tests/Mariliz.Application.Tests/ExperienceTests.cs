using Mariliz.Application.Design;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Scaffold;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// As melhorias de experiência que todo projeto React do Spock tem: ícones por intenção, fronteira de erro, esqueleto de carregamento, cache do
// servidor, responsividade e tela sob demanda. Cada regra do juiz (QR-UI-024 a 033) tem o caso que ela pega e o parecido que ela deixa passar.
public sealed class ExperienceTests : IDisposable
{
    private const string Kit = """{"designSystem": {"choice": "kit", "package": "@mariliz/ui-kit", "reason": "Padrão.", "requirements": []}}""";
    private const string Other = """{"designSystem": {"choice": "other", "identity": "Guia de marca", "reason": "x", "requirements": []}}""";
    private const string Screen = "src/features/orders/index.tsx";

    private readonly TempProject _project = new();
    private readonly string _projectId;
    private readonly CodeReviewService _service;

    public ExperienceTests()
    {
        var engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        _project.Write("package.json", """{"name": "web", "dependencies": {"react": "19.0.0"}}""");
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

    private async Task<List<ReviewFinding>> Review(string content, string rule, string path = Screen)
    {
        Decide(Kit);
        _project.Write(path, content);
        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);
        return [.. review.Findings.Where(finding => finding.RuleId == rule)];
    }

    [Theory]
    [InlineData(ReviewRules.UiIconSet, "import DeleteIcon from '@mui/icons-material/Delete'")]
    [InlineData(ReviewRules.UiIconSet, "import { Trash } from 'lucide-react'")]
    [InlineData(ReviewRules.UiIconSet, "<Typography component=\"h1\"><SettingIcon /> Ajustes</Typography>")]
    [InlineData(ReviewRules.UiIconSet, "<TextField label={<span><MailIcon /> E-mail</span>} />")]
    [InlineData(ReviewRules.UiUnnamedIconButton, "<IconButton onClick={() => remove(id)}>\n  <DeleteIcon />\n</IconButton>")]
    [InlineData(ReviewRules.UiLoadingWithoutSkeleton, "if (isLoading) return <CircularProgress />")]
    [InlineData(ReviewRules.UiLoadingWithoutSkeleton, "{isPending && <Typography>Carregando...</Typography>}")]
    [InlineData(ReviewRules.UiFetchInEffect, "useEffect(() => {\n  fetch('/api/orders').then(setOrders)\n}, [])")]
    [InlineData(ReviewRules.UiFetchInEffect, "useEffect(() => {\n  async function load() {\n    setOrders(await listOrders())\n  }\n  load()\n}, [])")]
    [InlineData(ReviewRules.UiFixedWidth, "<Box sx={{ width: 640 }} />")]
    [InlineData(ReviewRules.UiFixedWidth, "<Paper sx={{\n  minWidth: '480px',\n}} />")]
    [InlineData(ReviewRules.UiPageWithoutPreviousData, "const { data } = useQuery({\n  queryKey: keys.list({ page }),\n  queryFn: () => listOrders(page),\n})")]
    [InlineData(ReviewRules.UiFormWithoutSchema, "<FormProvider onSubmit={save}>\n  <TextFormField name=\"name\" />\n</FormProvider>")]
    [InlineData(ReviewRules.UiFormWithoutSchema, "const form = useForm<Order>({ defaultValues })")]
    public async Task A_regra_pega_o_caso(string rule, string content)
    {
        var finding = Assert.Single(await Review("export const Orders = () => {\n" + content + "\n}\n", rule));

        Assert.Equal(Screen, finding.Path);
    }

    [Theory]
    [InlineData(ReviewRules.UiIconSet, "import { DeleteIcon } from '@mariliz/ui-kit'\n<Button startIcon={<DeleteIcon />}>Excluir</Button>")]
    [InlineData(ReviewRules.UiUnnamedIconButton, "<IconButton aria-label=\"Excluir pedido\" onClick={() => remove(id)}>\n  <DeleteIcon />\n</IconButton>")]
    [InlineData(ReviewRules.UiLoadingWithoutSkeleton, "<DataTable skeleton={isLoading} rows={rows} />")]
    [InlineData(ReviewRules.UiLoadingWithoutSkeleton, "<Button disabled={isPending}>{isPending ? 'Salvando' : 'Salvar'}</Button>")]
    [InlineData(ReviewRules.UiLoadingWithoutSkeleton, "<Button startIcon={isPending ? <CircularProgress size={16} /> : <SaveIcon />}>Salvar</Button>")]
    [InlineData(ReviewRules.UiFetchInEffect, "useEffect(() => {\n  document.title = title\n}, [title])\nconst { data } = useQuery(ordersQuery(filters))")]
    [InlineData(ReviewRules.UiFixedWidth, "<Box sx={{ width: { xs: '100%', md: 640 } }} />")]
    [InlineData(ReviewRules.UiFixedWidth, "<Box sx={{ maxWidth: 1200, width: '100%' }} />")]
    [InlineData(ReviewRules.UiFixedWidth, "<Box sx={{ width: 240 }} />")]
    [InlineData(ReviewRules.UiPageWithoutPreviousData, "const { data } = useQuery({\n  queryKey: keys.list({ page }),\n  queryFn: () => listOrders(page),\n  placeholderData: keepPreviousData,\n})")]
    [InlineData(ReviewRules.UiPageWithoutPreviousData, "const { data } = useQuery(orderQuery(id))")]
    [InlineData(ReviewRules.UiFormWithoutSchema, "<FormProvider<Order> resolver={zodResolver(schema)} onSubmit={save}>\n</FormProvider>")]
    [InlineData(ReviewRules.UiFormWithoutSchema, "const form = useForm<Order>({\n  resolver: zodResolver(schema),\n})")]
    [InlineData(ReviewRules.UiFormWithoutSchema, "<FormProvider {...form}>\n</FormProvider>")]
    public async Task A_regra_deixa_passar_o_parecido(string rule, string content)
    {
        Assert.Empty(await Review("export const Orders = () => {\n" + content + "\n}\n", rule));
    }

    [Theory]
    [InlineData("export async function logout() {\n  await api.post('/logout')\n}\n", true)]
    [InlineData("instance.interceptors.response.use(undefined, (error) => {\n  if (error.response?.status === 401) goToLogin()\n})\n", true)]
    [InlineData("export async function logout() {\n  await api.post('/logout')\n  queryClient.clear()\n}\n", false)]
    [InlineData("export async function logout() {\n  clearSessionCache()\n}\n", false)]
    public async Task Sessao_encerrada_sem_limpar_o_cache_e_apontada(string content, bool found)
    {
        _project.Write("package.json", """{"name": "web", "dependencies": {"react": "19.0.0", "@tanstack/react-query": "5.0.0"}}""");
        Commit("consultas");

        var findings = await Review(content, ReviewRules.UiSessionCacheKept, "src/shared/auth/session.ts");

        Assert.Equal(found, findings.Count == 1);
    }

    [Fact]
    public async Task Sem_cache_de_consultas_a_saida_da_sessao_nao_e_apontada()
    {
        Assert.Empty(await Review("export function logout() {}\n", ReviewRules.UiSessionCacheKept, "src/shared/auth/session.ts"));
    }

    [Fact]
    public async Task Rota_com_tela_importada_direto_e_sem_fronteira_de_erro_e_apontada()
    {
        const string app = """
            import { Route, Routes } from 'react-router-dom'
            import { OrdersPage } from '@/features/orders'

            export default function App() {
              return (
                <Routes>
                  <Route path="/pedidos" element={<OrdersPage />} />
                </Routes>
              )
            }
            """;
        Decide(Kit);
        _project.Write("src/app/App.tsx", app);

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        Assert.Contains(review.Findings, finding => finding.RuleId == ReviewRules.UiEagerRoute && finding.Description.Contains("OrdersPage", StringComparison.Ordinal));
        Assert.Contains(review.Findings, finding => finding.RuleId == ReviewRules.UiRouteWithoutBoundary);
    }

    [Fact]
    public async Task Tela_importada_por_padrao_para_a_rota_tambem_e_apontada()
    {
        var findings = await Review("""
            import OrdersPage from '@/features/orders'

            export const routes = <Route path="/pedidos" element={<OrdersPage />} />
            """, ReviewRules.UiEagerRoute, "src/app/routes.tsx");

        Assert.Single(findings);
    }

    [Fact]
    public async Task Rota_sob_demanda_com_a_fronteira_do_projeto_passa()
    {
        _project.Write(ExperienceRules.ErrorBoundaryFile, "export class ErrorBoundary {}\n");
        var findings = await Review("""
            const OrdersPage = lazy(() => import('@/features/orders').then((module) => ({ default: module.OrdersPage })))

            export default function App() {
              return (
                <Routes>
                  <Route path="/pedidos" element={<OrdersPage />} />
                </Routes>
              )
            }
            """, ReviewRules.UiRouteWithoutBoundary, "src/app/App.tsx");

        Assert.Empty(findings);
        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);
        Assert.DoesNotContain(review.Findings, finding => finding.RuleId == ReviewRules.UiEagerRoute);
    }

    [Fact]
    public async Task Com_outro_design_system_o_conjunto_de_icones_e_livre_e_o_resto_vale()
    {
        Decide(Other);
        _project.Write(Screen, "import { Trash } from 'lucide-react'\nexport const Orders = () => (\n  <Box sx={{ width: 900 }}>\n    <Trash />\n  </Box>\n)\n");

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        Assert.DoesNotContain(review.Findings, finding => finding.RuleId == ReviewRules.UiIconSet);
        Assert.Contains(review.Findings, finding => finding.RuleId == ReviewRules.UiFixedWidth);
        Assert.Contains(ReviewRules.UiFixedWidth, review.RulesApplied);
        Assert.DoesNotContain(ReviewRules.UiIconSet, review.RulesApplied);
    }

    [Theory]
    [InlineData("Usuários", "UserGroupIcon")]
    [InlineData("Planos e cobrança", "WalletIcon")]
    [InlineData("Relatórios", "ReportIcon")]
    [InlineData("Vagas", "BriefcaseLineIcon")]
    [InlineData("Configurações", "SettingIcon")]
    [InlineData("Recurso 3", "FileIcon")]
    public void Cada_destino_ganha_o_icone_do_assunto(string label, string icon) => Assert.Equal(icon, ExperienceRules.NavigationIcon(label));

    [Fact]
    public void O_harness_e_o_brief_dizem_as_seis_melhorias()
    {
        var note = string.Join('\n', UiKitGuidance.RuleNotes(null, kitDetected: true, projectExists: true));
        foreach (var expected in new[] { "route error boundary", "skeleton", "TanStack Query", "Responsive", "React.lazy", "`remove` is `DeleteIcon`", "QR-UI-024 to QR-UI-033" })
            Assert.Contains(expected, note);

        var files = new TestFilesFactory().Open(_project.Root);
        Decide(Kit);
        var brief = string.Join('\n', UiKitGuidance.TaskConstraints(InterfaceDecision.Read(files)!));
        Assert.Contains("React.lazy", brief);
        Assert.Contains("Ícones: ícones do kit só onde ajudam a achar", brief);
    }

    // Lacunas vistas no app gerado: seleção de 56px ao lado de campo de 40px, e a última aba cortada sem seta numa janela estreita.
    [Theory]
    [InlineData(ThemeDensities.Compact)]
    [InlineData(ThemeDensities.Comfortable)]
    public void O_tema_do_esqueleto_iguala_a_selecao_ao_campo_e_nao_corta_abas(string density)
    {
        var theme = InterfaceTheme.From(new() { ["proposal"] = InterfaceThemes.Proposals[0].Id, ["density"] = density })!;
        var written = ScaffoldKit.Theme(theme);

        Assert.Contains(".MuiSelect-select.MuiInputBase-input': { height: `${controlHeight}px !important`", written);
        Assert.Contains("MuiAutocomplete", written);
        Assert.Contains("'&.MuiTab-root': { paddingLeft: 24, paddingRight: 24 }", written);
        Assert.Contains(".MuiTabs-scrollButtons.MuiTabScrollButton-root': { display: 'inline-flex' }", written);
        // O tamanho pequeno é só da densidade compacta, no campo de texto e no controle.
        Assert.Equal(density == ThemeDensities.Compact ? 2 : 0, written.Split("defaultProps: { size: 'small' }").Length - 1);
    }

    [Fact]
    public void Dado_ausente_e_Sem_dado_nas_regras_e_no_esqueleto()
    {
        var files = ScaffoldLayout.Files(Layout()).ToDictionary(file => file.File, file => file.Content);

        Assert.Contains("export const NO_DATA = 'Sem dado'", files[ScaffoldKit.PageModelFile]);
        Assert.Contains(@"/[\u2012-\u2015]/.test(source)", files[ScaffoldKit.ThemeTestFile]);
        Assert.Contains("\"Sem dado\"", ExperienceRules.PortugueseLine);
        Assert.Contains("\"Sem dado\"", string.Join('\n', UiKitGuidance.RuleNotes(null, kitDetected: true, projectExists: true)));
        // O nome que a especificação escreve com traço longo não reprova o teste logo no esqueleto.
        Assert.Contains("\"Loja - Painel\"", ScaffoldAccess.Product("Loja \u2013 Painel"));
    }

    [Fact]
    public void A_conferencia_visual_mede_altura_aba_cortada_e_traco_numa_largura_intermediaria()
    {
        var files = ScaffoldVisual.Files(null).ToDictionary(file => file.File, file => file.Content);

        Assert.Contains("width: 1000", files[ScaffoldVisual.CheckFile]);
        Assert.Contains("na mesma linha", files[ScaffoldVisual.MeasureFile]);
        Assert.Contains("aba cortada, sem seta", files[ScaffoldVisual.MeasureFile]);
        Assert.Contains("só um traço no lugar do dado", files[ScaffoldVisual.MeasureFile]);
    }

    private static InterfaceLayout Layout(bool paginated = true) => InterfaceLayoutAnalyzer.Analyze(new InterfaceSignals(
        [new ResourceSignal("Pedidos", Detail: true, Create: true, Delete: true, Fields: 3, Filters: 2, Paginated: paginated, Relations: 3, ChildCollections: 1),
         new ResourceSignal("Clientes", Create: true, Fields: 12, Filters: 0, Paginated: false)],
        [], 1, true, false, false, true, true, false, 6));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void O_esqueleto_traz_telas_que_funcionam_e_a_conferencia_visual_sem_sobra_de_modelo(bool paginated)
    {
        var layout = Layout(paginated);
        var files = ScaffoldLayout.Files(layout).ToDictionary(file => file.File, file => file.Content);

        Assert.NotEmpty(ScaffoldScreens.Examples(layout));
        // Toda tabela do modelo mostra o padrão do celular: sem ele as ações ficavam fora da tela.
        var tables = files.Values.Where(content => content.Contains("<DataTable<", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(tables);
        Assert.All(tables, content => Assert.Contains("columnVisibilityModel={visibleColumns}", content));
        foreach (var example in ScaffoldScreens.Examples(layout))
        {
            Assert.DoesNotContain("Tela em construção", files[example.Screen.File]);
            Assert.Contains(example.Screen.File.Replace("index.tsx", "index.test.tsx"), files.Keys);
        }
        Assert.All(files.Where(file => file.Key.StartsWith("src/", StringComparison.Ordinal)), file =>
        {
            Assert.DoesNotContain("//#", file.Value);
            Assert.DoesNotMatch("__(Pascal|camel|slug|label|title|createTitle|route|newRoute|service|resetPage|startUrl|firstPage)__", file.Value);
        });
        Assert.Contains(ScaffoldVisual.CheckFile, files.Keys);
        Assert.Contains("390", files[ScaffoldVisual.CheckFile]);
        Assert.Contains("1366", files[ScaffoldVisual.CheckFile]);
    }

    [Fact]
    public async Task As_telas_do_esqueleto_passam_nos_proprios_juizes_de_experiencia()
    {
        Decide(Kit);
        foreach (var (file, _, content) in ScaffoldLayout.Files(Layout())) _project.Write(file, content);

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        Assert.DoesNotContain(review.Findings, finding => string.CompareOrdinal(finding.RuleId, ReviewRules.UiIconSet) >= 0 && finding.RuleId.StartsWith("QR-UI-", StringComparison.Ordinal));
    }

    [Fact]
    public void O_vocabulario_do_esqueleto_traz_cada_intencao_uma_vez()
    {
        var icons = ScaffoldExperience.Files.Single(file => file.File == ExperienceRules.IconsFile).Content;

        foreach (var (intent, icon) in ExperienceRules.ActionIcons) Assert.Contains($"  {intent}: {icon},", icons);
        Assert.Equal(ExperienceRules.ActionIcons.Count, ExperienceRules.ActionIcons.Select(item => item.Icon).Distinct().Count());
    }

    // No menu em português todo destino saía com o mesmo ícone de documento.
    [Fact]
    public void Destinos_em_portugues_tem_icones_distintos()
    {
        var icons = ExperienceRules.NavigationIcons(["Catálogo", "Operação do tenant", "Pedidos com atenção", "Onboarding", "Xyz", "Abc"]);

        Assert.Equal(icons.Count, icons.Distinct(StringComparer.Ordinal).Count());
    }
}
