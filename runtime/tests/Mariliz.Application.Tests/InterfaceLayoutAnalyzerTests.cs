using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Design;

namespace Mariliz.Application.Tests;

// Análise do formato da interface: os mesmos sinais dão a mesma recomendação, cada decisão cita o número que a sustenta e o que o escopo
// não diz vira pergunta. Os limites vêm de InterfaceLayoutRules e são cobertos dos dois lados.
public sealed class InterfaceLayoutAnalyzerTests
{
    private static ResourceSignal Crud(string name, int? fields = 5, string? area = null, int filters = 2, bool paginated = true, int relations = 0, bool detail = false, int children = 0) =>
        new(name, Detail: detail, Create: true, Update: true, Delete: true, Fields: fields, Filters: filters, Paginated: paginated, Relations: relations, ChildCollections: children, Area: area);

    private static InterfaceSignals Signals(IReadOnlyList<ResourceSignal> resources, IReadOnlyList<string>? areas = null, bool authenticated = true, bool publicContent = false,
        bool contract = true, bool contractExpected = true, bool ssr = false, ExistingInterface? existing = null) =>
        new(resources, areas ?? [], 1, authenticated, publicContent, false, contract, contractExpected, ssr, resources.Count * 3, existing);

    [Fact]
    public void Painel_pequeno_com_poucas_rotas_fica_numa_barra_superior_com_janela_para_formulario_curto()
    {
        var layout = InterfaceLayoutAnalyzer.Analyze(Signals([Crud("Clientes", fields: 3), Crud("Produtos", fields: 3)]));

        Assert.Equal(InterfaceKinds.Spa, layout.Kind);
        Assert.Equal(NavigationKinds.TopBar, layout.Navigation.Kind);
        Assert.False(layout.Navigation.Collapsible);
        Assert.Contains("cabe numa barra superior", layout.Navigation.Why);
        var clients = layout.Find("clientes")!;
        Assert.Equal((InteractionPatterns.Modal, InteractionPatterns.Modal), (clients.Create, clients.Edit));
        Assert.True(clients.ConfirmDelete);
        Assert.Equal(ListPresentations.Table, clients.List);
        Assert.Equal(FilterForms.Inline, clients.FilterForm);
        Assert.True(clients.FiltersInUrl);
        Assert.Equal("/clientes", clients.Route);
        Assert.Empty(layout.Questions);
        Assert.Equal(InterfaceLayout.Recommended, layout.Origin);
    }

    [Fact]
    public void Painel_com_muitos_recursos_e_crud_usa_menu_lateral_recolhivel_agrupado_e_pagina_para_formulario_grande()
    {
        string[] names = ["Vagas", "Candidatos", "Empresas", "Entrevistas", "Usuários", "Perfis", "Relatórios", "Planos", "Pagamentos"];
        var resources = names.Select((name, index) => Crud(name, fields: index == 0 ? 12 : 4, area: index < 4 ? "Recrutamento" : "Administração", detail: index == 0, children: index == 0 ? 2 : 0)).ToList();

        var layout = InterfaceLayoutAnalyzer.Analyze(Signals(resources, ["Recrutamento", "Administração"]));

        Assert.Equal(NavigationKinds.Sidebar, layout.Navigation.Kind);
        Assert.True(layout.Navigation.Collapsible);
        Assert.True(layout.Navigation.Grouped);
        Assert.True(layout.Navigation.MobileDrawer);
        Assert.Equal(["Recrutamento", "Administração"], layout.Navigation.Areas.Select(area => area.Name));
        Assert.Contains("9 destinos passam de 6", layout.Navigation.Why);
        var jobs = layout.Find("Vagas")!;
        Assert.Equal((InteractionPatterns.Page, InteractionPatterns.Page, InteractionPatterns.Page), (jobs.Create, jobs.Edit, jobs.Detail));
        Assert.Contains("subcoleção", jobs.Why);
        Assert.Equal("/recrutamento/vagas", jobs.Route);
        Assert.Equal(InteractionPatterns.Drawer, layout.Find("Candidatos")!.Create);
        Assert.True(layout.Navigation.Breadcrumb);
        Assert.Equal(9, layout.Signals.CrudResources);
        Assert.Equal(9, layout.Signals.Destinations);
    }

    [Fact]
    public void Site_publico_vira_varias_paginas_com_barra_superior_e_pergunta_de_indexacao()
    {
        var resources = new[] { new ResourceSignal("Vagas", Detail: true, Fields: 6, Paginated: true, Filters: 2), new ResourceSignal("Empresas", Detail: true, Fields: 5) };
        var layout = InterfaceLayoutAnalyzer.Analyze(Signals(resources, authenticated: false, publicContent: true));

        Assert.Equal(InterfaceKinds.Site, layout.Kind);
        Assert.Equal(NavigationKinds.TopBar, layout.Navigation.Kind);
        Assert.Equal(ListPresentations.Cards, layout.Find("Vagas")!.List);
        Assert.Contains(layout.Questions, question => question.Id == "seo");
    }

    [Fact]
    public void Publico_com_area_autenticada_e_hibrido_e_a_pergunta_de_indexacao_some_com_stack_de_servidor()
    {
        var resources = new[] { Crud("Vagas"), new ResourceSignal("Vitrine", Fields: 3) };
        var withVite = InterfaceLayoutAnalyzer.Analyze(Signals(resources, publicContent: true));
        var withNext = InterfaceLayoutAnalyzer.Analyze(Signals(resources, publicContent: true, ssr: true));

        Assert.Equal(InterfaceKinds.Hybrid, withVite.Kind);
        Assert.Contains("área pública mantém a própria barra superior", withVite.Navigation.Why);
        Assert.Contains(withVite.Questions, question => question.Id == "seo");
        Assert.DoesNotContain(withNext.Questions, question => question.Id == "seo");
    }

    [Fact]
    public void Sem_contrato_os_campos_sao_assumidos_e_viram_pergunta_com_o_que_foi_assumido()
    {
        var resources = new[] { Crud("Clientes", fields: null, paginated: false, filters: 0) };
        var layout = InterfaceLayoutAnalyzer.Analyze(Signals(resources, contract: false, contractExpected: false));

        var clients = layout.Find("Clientes")!;
        Assert.True(clients.Assumed);
        Assert.Equal(InteractionPatterns.Drawer, clients.Create);
        Assert.Contains("5 campos assumidos", clients.Why);
        var question = Assert.Single(layout.Questions);
        Assert.Equal("fields", question.Id);
        Assert.Contains("assumiu 5 campos", question.Text);
    }

    [Fact]
    public void Contrato_indicado_e_nao_lido_pergunta_sem_calar()
    {
        var layout = InterfaceLayoutAnalyzer.Analyze(Signals([Crud("Clientes", fields: null)], contract: false, contractExpected: true));

        Assert.Contains(layout.Questions, question => question.Id == "contract");
    }

    [Fact]
    public void Sem_recursos_a_analise_pergunta_pelas_telas_e_nao_inventa_nenhuma()
    {
        var layout = InterfaceLayoutAnalyzer.Analyze(Signals([]));

        Assert.Empty(layout.Resources);
        Assert.Equal("resources", Assert.Single(layout.Questions).Id);
        Assert.Equal(NavigationKinds.TopBar, layout.Navigation.Kind);
    }

    [Theory]
    [InlineData(6, 2, NavigationKinds.TopBar)]
    [InlineData(7, 2, NavigationKinds.Sidebar)]
    [InlineData(4, 3, NavigationKinds.Sidebar)]
    [InlineData(2, 2, NavigationKinds.TopBar)]
    public void O_limite_da_barra_superior_e_o_das_areas_valem_dos_dois_lados(int destinations, int areas, string expected)
    {
        var names = Enumerable.Range(0, areas).Select(index => $"Área {index}").ToList();
        var resources = Enumerable.Range(0, destinations).Select(index => Crud($"Recurso {index}", area: names[index % areas])).ToList();

        Assert.Equal(expected, InterfaceLayoutAnalyzer.Analyze(Signals(resources, names)).Navigation.Kind);
    }

    [Theory]
    [InlineData(3, 0, InteractionPatterns.Modal)]
    [InlineData(4, 0, InteractionPatterns.Drawer)]
    [InlineData(6, 0, InteractionPatterns.Drawer)]
    [InlineData(7, 0, InteractionPatterns.Page)]
    [InlineData(3, 2, InteractionPatterns.Drawer)]
    [InlineData(6, 2, InteractionPatterns.Page)]
    [InlineData(8, 5, InteractionPatterns.Page)]
    public void O_formulario_muda_de_forma_nos_limites_de_campos_e_de_relacoes(int fields, int relations, string expected) =>
        Assert.Equal(expected, InterfaceLayoutRules.FormPattern(fields, relations, assumed: false).Pattern);

    [Theory]
    [InlineData(4, FilterForms.Inline)]
    [InlineData(5, FilterForms.Drawer)]
    [InlineData(0, FilterForms.Inline)]
    public void Mais_de_quatro_filtros_vao_para_uma_gaveta(int filters, string expected) =>
        Assert.Equal(expected, InterfaceLayoutAnalyzer.Analyze(Signals([Crud("Pedidos", filters: filters)])).Find("Pedidos")!.FilterForm);

    [Fact]
    public void Tela_de_conta_com_poucos_campos_vira_cartao_no_rodape_e_nao_janela()
    {
        var account = new ResourceSignal("Perfil", List: false, Create: true, Update: true, Fields: 3, Singleton: true);
        var layout = InterfaceLayoutAnalyzer.Analyze(Signals([Crud("Clientes"), account]));

        Assert.Equal(InteractionPatterns.Card, layout.Find("Perfil")!.Edit);
        Assert.Equal(ListPresentations.None, layout.Find("Perfil")!.List);
    }

    [Fact]
    public void A_navegacao_existente_em_barra_com_muitos_destinos_vira_pergunta_de_migracao()
    {
        var resources = Enumerable.Range(0, 8).Select(index => Crud($"Recurso {index}")).ToList();
        var layout = InterfaceLayoutAnalyzer.Analyze(Signals(resources, existing: new(8, NavigationKinds.TopBar, 8)));

        Assert.Contains(layout.Questions, question => question.Id == "existing-navigation");
    }

    [Fact]
    public void A_decisao_do_desenho_so_vale_com_o_motivo_e_fica_registrada_como_divergencia()
    {
        var resources = new[] { Crud("Clientes", fields: 3), Crud("Produtos", fields: 3) };
        var withoutReason = InterfaceLayoutAnalyzer.Analyze(Signals(resources), new DeclaredLayout(null, NavigationKinds.Sidebar, null, []));
        var withReason = InterfaceLayoutAnalyzer.Analyze(Signals(resources),
            new DeclaredLayout(null, NavigationKinds.Sidebar, "A equipe quer o menu lateral desde o começo.", [new("Clientes", InteractionPatterns.Page, null, null)]));

        Assert.Equal(NavigationKinds.TopBar, withoutReason.Navigation.Kind);
        Assert.Contains("não traz o motivo", Assert.Single(withoutReason.Divergences));
        Assert.Equal(InterfaceLayout.Recommended, withoutReason.Origin);
        Assert.Equal(NavigationKinds.Sidebar, withReason.Navigation.Kind);
        Assert.Equal(InterfaceLayout.DeclaredOrigin, withReason.Origin);
        Assert.Equal(InteractionPatterns.Page, withReason.Find("Clientes")!.Create);
        Assert.Equal(InteractionPatterns.Modal, withReason.Find("Clientes")!.Edit);
        Assert.Equal(2, withReason.Divergences.Count);
    }

    [Fact]
    public void O_mesmo_escopo_da_a_mesma_analise_e_o_json_volta_igual()
    {
        var resources = new[] { Crud("Clientes", fields: 8, relations: 2, detail: true), Crud("Produtos", fields: 3) };
        var first = InterfaceLayoutAnalyzer.Analyze(Signals(resources));
        var second = InterfaceLayoutAnalyzer.Analyze(Signals(resources));

        Assert.Equal(first.ToJson().ToJsonString(), second.ToJson().ToJsonString());
        var read = InterfaceLayout.Parse("{\"layout\": " + first.ToJson().ToJsonString() + "}");
        Assert.NotNull(read);
        Assert.Equal(first.ToJson().ToJsonString(), read!.ToJson().ToJsonString());
    }

    // ---- O contrato da API: contagem de campos, filtros, paginação, relações, subcoleções e autenticação ----

    private static string OpenApi(int resources, bool secured = true)
    {
        var paths = new JsonObject();
        for (var index = 0; index < resources; index++)
        {
            var name = $"recurso{index}";
            var body = new JsonObject
            {
                ["content"] = new JsonObject { ["application/json"] = new JsonObject { ["schema"] = new JsonObject { ["properties"] = Properties(index) } } }
            };
            paths[$"/api/v1/{name}"] = new JsonObject
            {
                ["get"] = new JsonObject
                {
                    ["parameters"] = new JsonArray(Query("page"), Query("pageSize"), Query("search"), Query("status"), Query("sort")),
                },
                ["post"] = new JsonObject { ["requestBody"] = body }
            };
            paths[$"/api/v1/{name}/{{id}}"] = new JsonObject
            {
                ["get"] = new JsonObject(),
                ["put"] = new JsonObject { ["requestBody"] = body.DeepClone() },
                ["delete"] = new JsonObject()
            };
            if (index == 0) paths[$"/api/v1/{name}/{{id}}/anexos"] = new JsonObject { ["get"] = new JsonObject() };
        }
        paths["/health"] = new JsonObject { ["get"] = new JsonObject() };
        var root = new JsonObject { ["openapi"] = "3.0.1", ["paths"] = paths };
        if (secured) root["components"] = new JsonObject { ["securitySchemes"] = new JsonObject { ["bearer"] = new JsonObject { ["type"] = "http" } } };
        return root.ToJsonString();
    }

    private static JsonNode Query(string name) => new JsonObject { ["in"] = "query", ["name"] = name };

    private static JsonObject Properties(int index)
    {
        var properties = new JsonObject { ["id"] = new JsonObject { ["readOnly"] = true }, ["createdAt"] = new JsonObject() };
        for (var field = 0; field < 3 + index; field++) properties[$"campo{field}"] = new JsonObject();
        if (index % 3 == 0) properties["empresaId"] = new JsonObject();
        return properties;
    }

    [Fact]
    public void Contrato_grande_conta_recursos_campos_filtros_paginacao_subcolecoes_e_autenticacao()
    {
        var surface = OpenApiSurface.Read(OpenApi(10));

        Assert.NotNull(surface);
        Assert.True(surface!.Authenticated);
        Assert.Equal(10, surface.Resources.Count);
        Assert.DoesNotContain(surface.Resources, resource => resource.Name.Contains("health", StringComparison.OrdinalIgnoreCase));
        var first = surface.Resources[0];
        Assert.Equal("Recurso0", first.Name);
        Assert.True(first.List && first.Detail && first.FullCrud);
        Assert.True(first.Paginated);
        Assert.Equal(2, first.Filters);
        Assert.Equal(4, first.Fields);
        Assert.Equal(1, first.Relations);
        Assert.Equal(1, first.ChildCollections);
        Assert.Equal(SignalSources.Contract, first.Source);
        Assert.Equal(13, surface.Resources[9].Fields);

        var layout = InterfaceLayoutAnalyzer.Analyze(Signals(surface.Resources));
        Assert.Equal(NavigationKinds.Sidebar, layout.Navigation.Kind);
        Assert.True(layout.Navigation.Collapsible);
        Assert.Equal(InteractionPatterns.Page, layout.Find("Recurso9")!.Create);
        Assert.Equal(InteractionPatterns.Page, layout.Find("Recurso0")!.Detail);
        Assert.False(layout.Find("Recurso1")!.Assumed);
        Assert.DoesNotContain(layout.Questions, question => question.Id == "fields");
    }

    [Fact]
    public void Contrato_em_yaml_vira_os_mesmos_sinais_e_texto_que_nao_e_contrato_e_ignorado()
    {
        const string yaml = """
            openapi: 3.0.1
            paths:
              /clientes:
                get:
                  parameters:
                    - { in: query, name: busca }
                    - { in: query, name: page }
                post:
                  requestBody:
                    content:
                      application/json:
                        schema:
                          properties:
                            nome: {}
                            email: {}
              /clientes/{id}:
                delete: {}
            """;
        var surface = OpenApiSurface.Read(yaml);

        var clients = Assert.Single(surface!.Resources);
        Assert.True(clients.List && clients.Create && clients.Delete);
        Assert.Equal((2, 1, true), (clients.Fields, clients.Filters, clients.Paginated));
        Assert.Null(OpenApiSurface.Read("isto não é um contrato"));
        Assert.Null(OpenApiSurface.Read("{\"openapi\": \"3.0.1\"}"));
        Assert.Null(OpenApiSurface.Read("{ quebrado"));
        Assert.Null(OpenApiSurface.Read(null));
    }

    [Fact]
    public void As_regras_citam_o_proprio_limite_no_texto_da_justificativa()
    {
        var layout = InterfaceLayoutAnalyzer.Analyze(Signals([Crud("Clientes", fields: 4)]));
        var text = new StringBuilder(layout.Find("Clientes")!.Why).ToString();

        Assert.Contains($"de {InterfaceLayoutRules.ModalMaxFields + 1} a {InterfaceLayoutRules.DrawerMaxFields} campos", text);
    }
}
