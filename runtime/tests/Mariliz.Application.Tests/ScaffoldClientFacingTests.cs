using System.Text.Json.Nodes;
using Mariliz.Application.Design;
using Mariliz.Application.Ideas;
using Mariliz.Application.Scaffold;

namespace Mariliz.Application.Tests;

// O que a pessoa que usa o app criado vê: nada de chamada inventada, texto de desenho, erro técnico, chave guardada no navegador, tela pedida
// fora do menu ou conferência visual de tela vazia.
public sealed class ScaffoldClientFacingTests
{
    private static InterfaceLayout Layout(bool contractRead) => InterfaceLayoutAnalyzer.Analyze(new InterfaceSignals(
        [new ResourceSignal("Pedidos", Detail: true, Create: true, Delete: true, Fields: 3, Filters: 2, Paginated: true),
         new ResourceSignal("Clientes", Create: true, Fields: 12)],
        [], 1, true, false, false, contractRead, contractRead, false, 4));

    private static Dictionary<string, string> Files(InterfaceLayout layout, bool existingApi = false) =>
        ScaffoldLayout.Files(layout, null, new ScaffoldShell("Painel", false, existingApi)).ToDictionary(file => file.File, file => file.Content);

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Com_contrato_ou_API_que_ja_existe_o_esqueleto_nao_chama_caminho_inventado(bool contractRead, bool existingApi)
    {
        var files = Files(Layout(contractRead), existingApi);

        Assert.All(files.Where(file => file.Key.StartsWith("src/", StringComparison.Ordinal)), file => Assert.DoesNotContain("http.get", file.Value));
        Assert.DoesNotContain(files.Keys, file => file.Contains("/service/", StringComparison.Ordinal));
        Assert.DoesNotContain("'GET /", files[ScaffoldVisual.ScreensFile]);
    }

    [Fact]
    public void Sem_contrato_o_exemplo_propoe_a_API_sob_api()
    {
        var files = Files(Layout(contractRead: false));

        var calls = files.Where(file => file.Key.EndsWith("-api.ts", StringComparison.Ordinal)).Select(file => file.Value).ToList();
        Assert.NotEmpty(calls);
        Assert.All(calls, call => Assert.DoesNotMatch(@"http\.\w+(<unknown>)?\(['`]/(?!api/)", call));
        Assert.Contains("'GET /api/pedidos'", files[ScaffoldVisual.ScreensFile]);
    }

    [Fact]
    public void A_partida_nao_mostra_o_texto_do_desenho_a_quem_usa()
    {
        var layout = Layout(contractRead: true);
        var files = Files(layout);

        foreach (var screen in ScaffoldLayout.Screens(layout))
        {
            var page = files[screen.File];
            Assert.Contains("<EmptyState title=\"Em breve\">Esta área ainda não está disponível.</EmptyState>", page);
            // O texto do desenho continua para quem desenvolve, só em comentário.
            var shown = page.Split('\n').Where(line => !line.StartsWith("//", StringComparison.Ordinal));
            Assert.DoesNotContain(shown, line => line.Contains(screen.Guidance, StringComparison.Ordinal) || line.Contains("Rota /", StringComparison.Ordinal));
        }
        Assert.DoesNotContain("Tela em construção", ScaffoldKit.Home);
    }

    [Fact]
    public void A_chave_fica_so_na_memoria_e_o_erro_tecnico_nao_vai_para_a_tela()
    {
        Assert.DoesNotContain("Storage.", ScaffoldFrontend.ApiKeyStore);
        Assert.Contains("error instanceof ZodError", ScaffoldFrontend.ParseApiError);
        Assert.DoesNotContain("error.message", ScaffoldFrontend.ParseApiError);
    }

    [Fact]
    public void Campo_de_selecao_do_kit_nao_encolhe_na_linha_e_o_pacote_e_dividido()
    {
        Assert.Contains("& > :has(> .MuiFormControl-root)", ScaffoldKit.PageModel);
        foreach (var proxy in new[] { false, true })
        {
            var config = ScaffoldFrontend.ViteConfig(proxy);
            Assert.Contains("codeSplitting: { groups: vendorGroups }", config);
            Assert.Contains("priority: 0, entriesAware: true", config);
        }
    }

    [Fact]
    public void A_conferencia_visual_reprova_tela_vazia_e_tem_o_passo_de_contexto()
    {
        var files = ScaffoldVisual.Files(null, keyGate: true).ToDictionary(file => file.File, file => file.Content);

        Assert.Contains("nenhuma tela a pediu", files[ScaffoldVisual.CheckFile]);
        Assert.Contains("run(page, prepare)", files[ScaffoldVisual.CheckFile]);
        Assert.Contains("export const prepare = []", files[ScaffoldVisual.ScreensFile]);
    }

    private static InterfaceLayout FromContract(string declared, params string[] epics)
    {
        var paths = new JsonObject();
        foreach (var resource in new[] { "orders", "catalog", "reference-data", "tenants" })
            paths[$"/api/{resource}"] = new JsonObject { ["get"] = new JsonObject() };
        var contract = new JsonObject { ["openapi"] = "3.0.1", ["paths"] = paths }.ToJsonString();
        var backlog = new JsonObject
        {
            ["epics"] = new JsonArray(epics.Select(title => (JsonNode)new JsonObject
            {
                ["title"] = title,
                ["stories"] = new JsonArray(new JsonObject { ["title"] = $"Como equipe, quero a lista de {title}" })
            }).ToArray())
        };
        var signals = InterfaceSignalReader.FromDesign(new IdeaArtifacts("Painel interno com chave de acesso.", null, null, backlog), contract);
        return InterfaceLayoutAnalyzer.Analyze(signals, DeclaredLayout.From(JsonNode.Parse(declared)!.AsObject()));
    }

    [Fact]
    public void Grupo_de_um_destino_so_com_o_mesmo_nome_nao_repete_o_nome()
    {
        var layout = FromContract("""{"resources": [{"name": "catalog", "label": "Catálogo"}]}""", "Catálogo", "Orders");
        layout = layout with { Navigation = layout.Navigation with { Breadcrumb = true } };
        var files = Files(layout);

        var navigation = files[ScaffoldLayout.NavigationFile];
        // Sozinho no grupo e com o mesmo nome, o endereço é um trecho só, num idioma.
        Assert.Contains("href: \"/catalogo\"", navigation);
        Assert.DoesNotContain("/catalogo/catalog", navigation);
        Assert.DoesNotContain("title: \"Catálogo\"", navigation);
        Assert.Contains("if (group && !group.title) return", files["src/shared/layout/app-layout.tsx"]);
        Assert.Contains("const loose = navigation.filter((group) => !group.title)", files[ScaffoldKit.HomeFile]);
    }

    [Fact]
    public void A_tela_pedida_que_reune_recursos_entra_no_menu_no_lugar_deles()
    {
        var layout = FromContract("""{"resources": [{"name": "Onboarding do cliente", "label": "Onboarding do cliente", "covers": ["reference-data"]}]}""");

        Assert.Equal(["Orders", "Catalog", "Onboarding do cliente", "Tenants"], layout.Resources.Select(resource => resource.Name));
        Assert.Equal(["Orders", "Catalog", "Onboarding do cliente", "Tenants"], layout.Navigation.Areas.SelectMany(area => area.Items));
        Assert.Contains(layout.Divergences, item => item.Contains("reúne Reference data", StringComparison.Ordinal));
        var files = Files(layout);
        Assert.Contains("{ label: \"Onboarding do cliente\", href: \"/onboarding-do-cliente\"", files[ScaffoldLayout.NavigationFile]);
        Assert.DoesNotContain("reference-data", files[ScaffoldLayout.NavigationFile]);

        var read = InterfaceLayout.From(JsonNode.Parse(layout.ToJson().ToJsonString())!.AsObject())!;
        Assert.Equal(layout.Resources.Select(resource => resource.Title), read.Resources.Select(resource => resource.Title));
        Assert.Equal(["reference-data"], Assert.Single(read.Declared!.Resources).Covers);
    }

    [Fact]
    public void Tela_que_cita_recurso_que_nao_existe_e_dita_e_nada_sai_do_menu()
    {
        var layout = FromContract("""{"resources": [{"name": "Onboarding", "covers": ["checklists"]}]}""");

        Assert.Equal(4, layout.Resources.Count);
        Assert.Contains("não é um recurso lido", Assert.Single(layout.Divergences));
    }

    [Fact]
    public void A_tela_que_reune_recursos_dispensa_o_motivo()
    {
        var architecture = new JsonObject
        {
            ["stack"] = new JsonArray(new JsonObject { ["area"] = "frontend", ["choice"] = "React" }),
            ["interfaceLayout"] = JsonNode.Parse("""{"resources": [{"name": "Onboarding", "covers": ["tenants"]}]}""")
        };

        Assert.True(InterfaceChecks.For(architecture, new JsonObject(), null).Single(check => check.Id == "interface-layout").Passed);
    }
}
