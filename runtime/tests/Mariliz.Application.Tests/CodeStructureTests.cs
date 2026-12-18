using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Design;
using Mariliz.Application.Execution;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// A estrutura de pastas do código de interface: o Spock decide junto do formato (pasta por feature, service por domínio, shared por responsabilidade),
// grava em interface.json (layout.codeStructure) e cobra no Harness, no briefing, no esqueleto e na revisão de código.
public sealed class CodeStructureTests
{
    private static ResourceSignal Resource(string name, string? area = null, int fields = 4) =>
        new(name, Create: true, Update: true, Delete: true, Fields: fields, Filters: 2, Paginated: true, Area: area);

    private static InterfaceLayout Analyze(ResourceSignal[] resources, bool ssr = false, string? framework = null, DeclaredLayout? declared = null)
    {
        var areas = resources.Select(resource => resource.Area).OfType<string>().Distinct().ToList();
        return InterfaceLayoutAnalyzer.Analyze(new InterfaceSignals(resources, areas, 1, true, false, false, true, true, ssr, resources.Length * 3, null, UiFramework: framework), declared);
    }

    [Fact]
    public void O_formato_decidido_traz_a_estrutura_por_feature_com_o_service_de_cada_dominio()
    {
        var layout = Analyze([Resource("Vagas", "Recrutamento"), Resource("Candidatos", "Recrutamento"), Resource("Usuários", "Administração"), Resource("Clientes")]);

        var structure = layout.Structure!;
        Assert.Equal(CodeStyles.FeatureFolders, structure.Style);
        Assert.Equal(UiFrameworks.React, structure.Framework);
        Assert.Equal(CodeStructure.Recommended, structure.Origin);
        Assert.Equal(["recrutamento", "administracao", "clientes"], structure.Features.Select(feature => feature.Domain));
        var recruitment = structure.Features[0];
        Assert.Equal("src/features/recrutamento", recruitment.Path);
        Assert.Equal("src/features/recrutamento/service", recruitment.ServicePath);
        Assert.Equal(["src/features/recrutamento/vagas", "src/features/recrutamento/candidatos"], recruitment.Screens.Select(screen => screen.Path));
        // Um recurso sem área é o próprio domínio: a tela mora na pasta do domínio, e o service ao lado.
        Assert.Equal("src/features/clientes", structure.Features[2].Screens.Single().Path);
        Assert.Equal("src/features/clientes/service", structure.Features[2].ServicePath);
        Assert.Equal(["*-api.ts", "*-keys.ts", "*-queries.ts", "*-request-schema.ts", "*-response-schema.ts", "index.ts"], structure.ServiceFiles);
        Assert.Equal(2, structure.SharedMinUses);
        Assert.True(structure.PureMutations);
        Assert.True(structure.NoCrossFeatureImports);
        Assert.Equal("src/architecture.test.ts", structure.ArchitectureTest);
        Assert.Contains("REF-R22", structure.Why);
    }

    [Fact]
    public void O_framework_muda_a_pagina_e_a_pasta_de_hooks_e_o_estilo_por_tipo_so_vale_com_o_motivo()
    {
        var resources = new[] { Resource("Clientes"), Resource("Produtos") };

        var next = Analyze(resources, ssr: true).Structure!;
        var vue = Analyze(resources, framework: UiFrameworks.Vue).Structure!;
        Assert.Equal((UiFrameworks.Next, "index.tsx", "hooks"), (next.Framework, next.ScreenFile, next.HooksFolder));
        Assert.Equal((UiFrameworks.Vue, "index.vue", "composables"), (vue.Framework, vue.ScreenFile, vue.HooksFolder));
        Assert.DoesNotContain("context", vue.SharedFolders);
        Assert.Contains("composables", vue.SharedFolders);

        var withoutReason = Analyze(resources, declared: new DeclaredLayout(null, null, null, [], CodeStyles.ByType));
        Assert.Equal(CodeStyles.FeatureFolders, withoutReason.Structure!.Style);
        Assert.Contains(withoutReason.Divergences, text => text.Contains("não traz o motivo", StringComparison.Ordinal));

        var declared = Analyze(resources, declared: new DeclaredLayout(null, null, "O projeto existente já se organiza por tipo de arquivo.", [], CodeStyles.ByType));
        Assert.Equal(CodeStyles.ByType, declared.Structure!.Style);
        Assert.False(declared.Structure.UsesFeatureFolders);
        Assert.Equal(InterfaceLayout.DeclaredOrigin, declared.Origin);
        Assert.Contains(declared.Divergences, text => text.StartsWith("Estrutura de pastas:", StringComparison.Ordinal) && text.Contains("por tipo de arquivo", StringComparison.Ordinal));
    }

    [Fact]
    public void A_estrutura_vai_e_volta_pelo_interface_json_e_um_arquivo_de_antes_dela_continua_valendo()
    {
        var layout = Analyze([Resource("Vagas", "Recrutamento"), Resource("Candidatos", "Recrutamento")]);

        var parsed = InterfaceLayout.Parse("{\"layout\": " + layout.ToJson().ToJsonString() + "}")!;

        Assert.Equal(layout.Structure, parsed.Structure with { Features = [.. parsed.Structure.Features] }, new StructureComparer());
        Assert.Equal(layout.Structure!.Features.Select(feature => feature.Path), parsed.Structure!.Features.Select(feature => feature.Path));
        Assert.Equal("feature-folders", layout.ToJson()["codeStructure"]!["style"]!.GetValue<string>());

        var old = layout.ToJson();
        old.Remove("codeStructure");
        var legacy = InterfaceLayout.Parse("{\"layout\": " + old.ToJsonString() + "}")!;
        Assert.Null(legacy.Structure);
        // Projeto aprovado antes da estrutura existir: o Harness recomenda a de agora, mas a revisão não a cobra.
        var resolved = new ResolvedLayout(legacy, true);
        Assert.False(resolved.StructureRecorded);
        Assert.Equal(CodeStyles.FeatureFolders, resolved.Structure.Style);
    }

    private sealed class StructureComparer : IEqualityComparer<CodeStructure?>
    {
        public bool Equals(CodeStructure? x, CodeStructure? y) => x is not null && y is not null && x.ToJson().ToJsonString() == y.ToJson().ToJsonString();

        public int GetHashCode(CodeStructure? obj) => obj?.ToJson().ToJsonString().GetHashCode() ?? 0;
    }

    [Fact]
    public void O_Harness_manda_seguir_a_estrutura_com_service_puro_e_shared_so_com_dois_usos()
    {
        var layout = Analyze([Resource("Vagas", "Recrutamento"), Resource("Candidatos", "Recrutamento")]);

        var note = InterfaceLayoutGuidance.RuleNote(new ResolvedLayout(layout, true));

        Assert.Contains("## Code structure (decided with the interface layout)", note);
        Assert.Contains("`layout.codeStructure`", note);
        Assert.Contains("`src/features/<domain>/service/`", note);
        Assert.Contains("a mutation is pure: no toast, no navigation, no JSX", note);
        Assert.Contains("Only the service imports `@/shared/api`", note);
        Assert.Contains("only when 2 or more features use it", note);
        Assert.Contains("remove the duplicates: one function, one schema, one component", note);
        Assert.Contains("No feature imports internal files of another feature", note);
        Assert.Contains("`src/architecture.test.ts` checks these imports", note);
        Assert.Contains("`src/features/recrutamento/`: Vagas (`src/features/recrutamento/vagas`), Candidatos (`src/features/recrutamento/candidatos`); service `src/features/recrutamento/service/`", note);
        Assert.Contains("QR-UI-007 to QR-UI-010", note);
        Assert.Contains("`REF-R22` to `REF-R26`", note);
    }

    [Fact]
    public void O_Harness_de_Vue_e_de_Next_fala_a_estrutura_do_framework_e_um_estilo_por_tipo_nao_manda_pasta_por_feature()
    {
        var next = InterfaceLayoutGuidance.StructureNote(new ResolvedLayout(Analyze([Resource("Clientes"), Resource("Produtos")], ssr: true), true));
        var vue = InterfaceLayoutGuidance.StructureNote(new ResolvedLayout(Analyze([Resource("Clientes"), Resource("Produtos")], framework: UiFrameworks.Vue), true));
        var byType = InterfaceLayoutGuidance.StructureNote(new ResolvedLayout(
            Analyze([Resource("Clientes")], declared: new DeclaredLayout(null, null, "Já é por tipo.", [], CodeStyles.ByType)), true));

        Assert.Contains("the files under `src/app/**/page.tsx` stay thin", next);
        Assert.Contains("`index.vue` is the page", vue);
        Assert.Contains("TanStack Vue Query", vue);
        Assert.DoesNotContain("`context`", vue);
        Assert.Contains("do not apply", byType);
        Assert.DoesNotContain("Service:", byType);
    }

    [Fact]
    public void O_briefing_da_tarefa_diz_onde_a_tela_e_o_service_ficam_e_as_regras_de_service_e_shared()
    {
        var layout = Analyze([Resource("Vagas", "Recrutamento"), Resource("Candidatos", "Recrutamento")]);
        var resolved = new ResolvedLayout(layout, true);

        var constraints = InterfaceLayoutGuidance.TaskConstraints(resolved, "Criar a tela de vagas");

        var line = Assert.Single(constraints, item => item.StartsWith("Estrutura de pastas do código", StringComparison.Ordinal));
        Assert.Contains("A tela de Vagas fica em src/features/recrutamento/vagas/index.tsx, e o service do domínio em src/features/recrutamento/service/", line);
        Assert.Contains("a mutation é pura (sem toast, navegação nem JSX", line);
        Assert.Contains("promova para shared só o que 2 ou mais features usam, removendo a duplicação", line);
        Assert.Contains("src/architecture.test.ts tem de continuar verde (QR-UI-007 a QR-UI-010)", line);
        Assert.Contains(".spock/arquitetura/interface.json", line);
    }

    [Fact]
    public void O_documento_de_arquitetura_mostra_a_estrutura_para_a_pessoa_aprovar()
    {
        var layout = Analyze([Resource("Vagas", "Recrutamento"), Resource("Clientes")]);

        var lines = InterfaceLayoutGuidance.ArchitectureLines(layout);

        Assert.Contains(lines, text => text.StartsWith("**Estrutura de pastas do código:** Pastas por feature", StringComparison.Ordinal));
        Assert.Contains(lines, text => text.StartsWith("**Service por domínio:**", StringComparison.Ordinal) && text.Contains("`*-queries.ts`", StringComparison.Ordinal));
        Assert.Contains(lines, text => text.StartsWith("**recrutamento:** `src/features/recrutamento/`", StringComparison.Ordinal));
    }
}

// O juiz da estrutura de pastas compara os arquivos da alteração com a estrutura decidida. Heurístico: pede conferência e nunca bloqueia sozinho;
// sem a estrutura gravada (projeto de antes) ou com o estilo por tipo, ele não existe.
public sealed class StructureJudgeTests : IDisposable
{
    private readonly TempProject _project = new();
    private readonly string _projectId;
    private readonly CodeReviewService _service;

    public StructureJudgeTests()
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

    private void Decide(bool withStructure = true, DeclaredLayout? declared = null)
    {
        var resources = new[]
        {
            new ResourceSignal("Clientes", Create: true, Update: true, Delete: true, Fields: 3, Filters: 2, Paginated: true),
            new ResourceSignal("Pedidos", Create: true, Update: true, Delete: true, Fields: 8, Filters: 2, Paginated: true)
        };
        var json = InterfaceLayoutAnalyzer.Analyze(new InterfaceSignals(resources, [], 1, true, false, false, true, true, false, 6), declared).ToJson();
        if (!withStructure) json.Remove("codeStructure");
        _project.Write(".spock/arquitetura/interface.json", "{\"layout\": " + json.ToJsonString() + "}");
        Commit("formato e estrutura");
    }

    private static IReadOnlyList<ReviewFinding> Structure(ReviewRecord review) =>
        [.. review.Findings.Where(finding => finding.RuleId is ReviewRules.StructureFlatFolder or ReviewRules.StructureServiceEffect or ReviewRules.StructureCrossFeatureImport or ReviewRules.StructureDuplicatedHelper)];

    private const string Screen = """
        export function ClientesPage() {
          return (
            <main>
              <h1>Clientes</h1>
            </main>
          )
        }
        """;

    private const string ApiCall = """
        import { http } from '@/shared/api'

        export async function listClientes() {
          return http.get('/clientes')
        }
        """;

    [Fact]
    public async Task Tela_e_chamada_de_api_na_mesma_pasta_de_feature_sem_service_e_apontado()
    {
        Decide();
        _project.Write("src/features/clientes/index.tsx", Screen);
        _project.Write("src/features/clientes/clientes-api.ts", ApiCall);
        _project.Write("src/features/clientes/use-clientes.ts", "import { useQuery } from '@tanstack/react-query'\nexport const useClientes = () => useQuery({ queryKey: ['c'], queryFn: async () => [] })\n");

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        var finding = Assert.Single(Structure(review), item => item.RuleId == ReviewRules.StructureFlatFolder);
        Assert.StartsWith("src/features/clientes/", finding.Path);
        Assert.Contains("features/clientes/service/", finding.Description);
        var judge = Assert.Single(review.Judges, item => item.Id == JudgeIds.Interface);
        Assert.Equal(ReviewVerdicts.ApprovedWithWarnings, judge.Verdict);
        Assert.NotEqual(ReviewVerdicts.Rejected, review.Verdict);
        Assert.Contains(ReviewRules.StructureFlatFolder, review.RulesApplied);
    }

    [Fact]
    public async Task Tela_em_pasta_propria_com_o_service_separado_nao_e_apontada()
    {
        Decide();
        _project.Write("src/features/clientes/index.tsx", Screen);
        _project.Write("src/features/clientes/clientes-form-schema.ts", "export const clientesFormSchema = {}\n");
        _project.Write("src/features/clientes/service/clientes-api.ts", ApiCall);
        _project.Write("src/features/clientes/service/clientes-queries.ts", "import { useQuery } from '@tanstack/react-query'\nexport const useClientesList = () => useQuery({ queryKey: ['c'], queryFn: async () => [] })\n");
        _project.Write("src/features/clientes/service/index.ts", "export { useClientesList } from './clientes-queries'\n");

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        Assert.Empty(Structure(review));
    }

    [Fact]
    public async Task Hook_do_service_com_toast_ou_navegacao_e_arquivo_de_componente_no_service_sao_apontados()
    {
        Decide();
        _project.Write("src/features/clientes/service/clientes-queries.ts", "import { useMutation } from '@tanstack/react-query'\nimport { toast } from 'sonner'\nexport const useSalvar = () => useMutation({ mutationFn: async () => 1, onSuccess: () => toast.success('Salvo') })\n");
        _project.Write("src/features/pedidos/service/pedidos-queries.ts", "import { useMutation } from '@tanstack/react-query'\nexport const usePedidoSalvar = () => { const navigate = useNavigate(); return useMutation({ mutationFn: async () => 1, onSuccess: () => navigate('/pedidos') }) }\n");
        _project.Write("src/features/pedidos/service/pedidos-dialog.tsx", Screen);

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        var findings = Structure(review).Where(item => item.RuleId == ReviewRules.StructureServiceEffect).ToList();
        Assert.Equal(3, findings.Count);
        Assert.Contains(findings, item => item.Path.EndsWith("clientes-queries.ts", StringComparison.Ordinal) && item.Description.Contains("mutation é pura", StringComparison.Ordinal));
        Assert.Contains(findings, item => item.Path.EndsWith("pedidos-dialog.tsx", StringComparison.Ordinal) && item.Description.Contains("arquivo de componente", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Feature_que_importa_de_outra_feature_e_shared_que_importa_de_feature_sao_apontados_mas_o_proprio_dominio_nao()
    {
        Decide();
        _project.Write("src/features/pedidos/index.tsx", "import { ClienteForm } from '@/features/clientes/cliente-form'\nexport const x = ClienteForm\n");
        _project.Write("src/features/pedidos/pedido-form.tsx", "import { y } from '../clientes/service'\nexport const z = y\n");
        _project.Write("src/features/clientes/index.tsx", "import { ClienteForm } from './cliente-form'\nexport const w = ClienteForm\n");
        _project.Write("src/shared/utils/format.ts", "import { y } from '@/features/clientes/service'\nexport const q = y\n");

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        var findings = Structure(review).Where(item => item.RuleId == ReviewRules.StructureCrossFeatureImport).ToList();
        Assert.Equal(3, findings.Count);
        Assert.Contains(findings, item => item.Path == "src/features/pedidos/index.tsx" && item.Description.Contains("importa de features/clientes", StringComparison.Ordinal));
        Assert.Contains(findings, item => item.Path == "src/features/pedidos/pedido-form.tsx");
        Assert.Contains(findings, item => item.Path == "src/shared/utils/format.ts" && item.Description.Contains("shared importa de features/clientes", StringComparison.Ordinal));
        Assert.DoesNotContain(findings, item => item.Path == "src/features/clientes/index.tsx");
    }

    [Fact]
    public async Task Mesmo_helper_exportado_em_duas_features_e_apontado_e_nomes_genericos_nao()
    {
        Decide();
        _project.Write("src/features/clientes/format-currency.ts", "export function formatCurrency(value: number) {\n  return value.toFixed(2)\n}\nexport const columns = []\n");
        _project.Write("src/features/pedidos/format-currency.ts", "export function formatCurrency(value: number) {\n  return value.toFixed(2)\n}\nexport const columns = []\n");

        var review = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);

        var finding = Assert.Single(Structure(review));
        Assert.Equal(ReviewRules.StructureDuplicatedHelper, finding.RuleId);
        Assert.Contains("\"formatCurrency\" é exportado em features/clientes e features/pedidos", finding.Description);
        Assert.Contains("src/shared/", finding.Description);
    }

    [Fact]
    public async Task Sem_a_estrutura_gravada_ou_com_o_estilo_por_tipo_o_juiz_de_estrutura_nao_existe()
    {
        Decide(withStructure: false);
        _project.Write("src/features/clientes/index.tsx", Screen);
        _project.Write("src/features/clientes/clientes-api.ts", ApiCall);

        var legacy = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);
        Assert.Empty(Structure(legacy));
        Assert.DoesNotContain(legacy.RulesApplied, rule => rule is ReviewRules.StructureFlatFolder or ReviewRules.StructureServiceEffect or ReviewRules.StructureCrossFeatureImport or ReviewRules.StructureDuplicatedHelper);

        Decide(declared: new DeclaredLayout(null, null, "O projeto existente já se organiza por tipo.", [], CodeStyles.ByType));
        var byType = await _service.ReviewWorkingTreeAsync(_projectId, CancellationToken.None);
        Assert.Empty(Structure(byType));
        Assert.DoesNotContain(byType.RulesApplied, rule => rule == ReviewRules.StructureFlatFolder);
    }

    [Fact]
    public void As_quatro_regras_novas_pedem_conferencia_e_nao_bloqueiam()
    {
        var rules = new[] { ReviewRules.StructureFlatFolder, ReviewRules.StructureServiceEffect, ReviewRules.StructureCrossFeatureImport, ReviewRules.StructureDuplicatedHelper };

        Assert.Equal(["QR-UI-007", "QR-UI-008", "QR-UI-009", "QR-UI-010"], rules);
        Assert.All(rules, id =>
        {
            var rule = ReviewRules.Find(id);
            Assert.Equal(JudgeIds.Interface, rule.Judge);
            Assert.Equal(FindingConfidences.Heuristic, rule.Confidence);
            Assert.NotEmpty(rule.Expected);
            Assert.NotEmpty(rule.Suggestion);
        });
        Assert.NotNull(JsonNode.Parse(InterfaceLayoutAnalyzer.Analyze(InterfaceSignals.Empty).ToJson().ToJsonString())!["codeStructure"]);
    }
}
