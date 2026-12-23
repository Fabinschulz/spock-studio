using Mariliz.Application.Design;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Scaffold;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// As melhorias de experiência que todo projeto React do Spock tem: ícones por intenção, fronteira de erro, esqueleto de carregamento, cache do
// servidor, responsividade e tela sob demanda. Cada regra do juiz (QR-UI-024 a 030) tem o caso que ela pega e o parecido que ela deixa passar.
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
    public async Task A_regra_deixa_passar_o_parecido(string rule, string content)
    {
        Assert.Empty(await Review("export const Orders = () => {\n" + content + "\n}\n", rule));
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
        foreach (var expected in new[] { "route error boundary", "skeleton", "TanStack Query", "Responsive", "React.lazy", "`remove` is `DeleteIcon`", "QR-UI-024 to QR-UI-030" })
            Assert.Contains(expected, note);

        var files = new TestFilesFactory().Open(_project.Root);
        Decide(Kit);
        var brief = string.Join('\n', UiKitGuidance.TaskConstraints(InterfaceDecision.Read(files)!));
        Assert.Contains("React.lazy", brief);
        Assert.Contains("Ícones: ícones do kit só onde ajudam a achar", brief);
    }

    [Fact]
    public void O_vocabulario_do_esqueleto_traz_cada_intencao_uma_vez()
    {
        var icons = ScaffoldExperience.Files.Single(file => file.File == ExperienceRules.IconsFile).Content;

        foreach (var (intent, icon) in ExperienceRules.ActionIcons) Assert.Contains($"  {intent}: {icon},", icons);
        Assert.Equal(ExperienceRules.ActionIcons.Count, ExperienceRules.ActionIcons.Select(item => item.Icon).Distinct().Count());
    }
}
