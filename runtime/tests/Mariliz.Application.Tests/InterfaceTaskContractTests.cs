using System.Text.Json.Nodes;
using Mariliz.Application.Design;
using Mariliz.Application.Harness;
using Mariliz.Application.Ideas;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// Contrato orientado a tarefa, não a cadastro: rotas como /api/orders/not-imported (consulta), /api/tenants/{id}/enable (ação) e /api/reference-data/x/sync.
// O contrato aqui é sintético, com a mesma forma de rotas e nomes genéricos. O caso de cadastro clássico (REST) segue provado em InterfaceLayoutAnalyzerTests.
public sealed class InterfaceTaskContractTests
{
    // ---- Montagem do contrato ----

    private static JsonNode Query(string name) => new JsonObject { ["in"] = "query", ["name"] = name };

    private static JsonObject Body(int fields, bool relation = false)
    {
        var properties = new JsonObject { ["id"] = new JsonObject { ["readOnly"] = true } };
        for (var index = 0; index < fields; index++) properties[$"campo{index}"] = new JsonObject();
        if (relation) properties["groupId"] = new JsonObject();
        return new JsonObject { ["content"] = new JsonObject { ["application/json"] = new JsonObject { ["schema"] = new JsonObject { ["properties"] = properties } } } };
    }

    private static void Route(JsonObject paths, string path, string verb, string[]? query = null, int? body = null, bool secured = true, bool relation = false)
    {
        var operation = new JsonObject { ["security"] = secured ? new JsonArray(new JsonObject { ["adminKey"] = new JsonArray() }) : new JsonArray() };
        if (query is not null) operation["parameters"] = new JsonArray(query.Select(Query).ToArray());
        if (body is { } fields) operation["requestBody"] = Body(fields, relation);
        if (paths[path] is not JsonObject item) paths[path] = item = new JsonObject();
        item[verb] = operation;
    }

    private static string TaskContract()
    {
        var paths = new JsonObject();
        string[] orderFilters = ["tenantId", "reason", "page", "size"];
        Route(paths, "/api/orders/not-imported", "get", orderFilters);
        Route(paths, "/api/orders/cancel-refusals", "get", ["tenantId", "page", "size"]);
        Route(paths, "/api/orders/status-blocked", "get", orderFilters);
        Route(paths, "/api/catalog/unlinked-skus", "get", ["tenantId", "page", "size"]);
        Route(paths, "/api/catalog/unmatched-skus", "get", ["tenantId", "page", "size"]);
        Route(paths, "/api/catalog/products/link", "post", body: 3);
        Route(paths, "/api/catalog/products/link-all", "post", body: 2);
        Route(paths, "/api/tenants", "post", body: 6, relation: true);
        Route(paths, "/api/tenants/{tenantId}/onboarding-checklist", "get");
        Route(paths, "/api/tenants/{tenantId}/onboarding-checklist/{item}/confirmation", "put");
        Route(paths, "/api/tenants/{tenantId}/onboarding-checklist/{item}/confirmation", "delete");
        foreach (var action in new[] { "enable", "disable", "marketplace-callback", "dead-letters/redrive" }) Route(paths, $"/api/tenants/{{tenantId}}/{action}", "post");
        Route(paths, "/api/tenants/{tenantId}/dedicated-queues", "put", body: 2);
        Route(paths, "/api/tenants/{tenantId}/reconciliation-schedule", "put", body: 1);
        Route(paths, "/api/tenants/{tenantId}/deadline-settings", "get");
        Route(paths, "/api/tenants/{tenantId}/deadline-settings", "put", body: 4);
        Route(paths, "/api/reference-data/brands/sync", "post", body: 1);
        Route(paths, "/api/reference-data/categories/sync", "post", body: 1);
        Route(paths, "/api/reference-data/categories/{localKey}", "delete", ["tenantId"]);
        Route(paths, "/api/reference-data/onboarding", "post", body: 3);
        // Entradas de outros sistemas: sem chave de acesso e sem leitura de lista.
        Route(paths, "/v1/events", "post", body: 4, secured: false);
        Route(paths, "/v1/shipments/{key}/label", "get", secured: false);
        Route(paths, "/api/partner/webhook/{tenantId}", "post", body: 2, secured: false);

        var root = new JsonObject
        {
            ["openapi"] = "3.0.1",
            ["paths"] = paths,
            ["components"] = new JsonObject { ["securitySchemes"] = new JsonObject { ["adminKey"] = new JsonObject { ["type"] = "apiKey", ["name"] = "X-Admin-Key", ["in"] = "header" } } }
        };
        return root.ToJsonString();
    }

    private static InterfaceSignals Signals(IReadOnlyList<ResourceSignal> resources, IReadOnlyList<string>? integrations = null, bool contractRead = true) =>
        new(resources, [], 1, true, false, false, contractRead, true, false, resources.Count * 2, null, integrations);

    private static (OpenApiSurface.Surface Surface, InterfaceLayout Layout) Analyzed(DeclaredLayout? declared = null)
    {
        var surface = OpenApiSurface.Read(TaskContract())!;
        return (surface, InterfaceLayoutAnalyzer.Analyze(Signals(surface.Resources, surface.Integrations), declared));
    }

    // ---- O contrato: áreas de trabalho, leituras, ações e rotas de integração ----

    [Fact]
    public void Rotas_de_tarefa_viram_um_recurso_por_area_e_os_segmentos_de_acao_nao_viram_recurso()
    {
        var surface = OpenApiSurface.Read(TaskContract())!;

        Assert.Equal(["Orders", "Catalog", "Tenants", "Reference data"], surface.Resources.Select(resource => resource.Name));
        Assert.DoesNotContain(surface.Resources, resource => resource.Name is "Not imported" or "Enable" or "Sync" or "Reprocess");
        var orders = surface.Resources[0];
        Assert.True(orders.List && orders.Detail && orders.ReadOnly);
        Assert.Equal((3, 2, true), (orders.ReadViews, orders.Filters, orders.Paginated));
        Assert.False(orders.Create || orders.Update || orders.Delete);
        Assert.Equal(0, orders.Actions);
    }

    [Fact]
    public void Acao_sem_corpo_e_acao_de_impacto_e_a_que_pede_dados_traz_o_numero_de_campos()
    {
        var surface = OpenApiSurface.Read(TaskContract())!;
        var catalog = surface.Resources[1];
        var tenants = surface.Resources[2];
        var reference = surface.Resources[3];

        // Catálogo: duas consultas e vínculo (individual e em lote), as duas ações de impacto.
        Assert.Equal((2, 2, 2), (catalog.ReadViews, catalog.Actions, catalog.ImpactActions));
        Assert.True(catalog.List && !catalog.HasForm);
        // Locatário: sem lista, a área é a página do item; POST /api/tenants sem item nem lista é ação com formulário, não cadastro.
        Assert.True(tenants.Workspace);
        Assert.False(tenants.List || tenants.Create);
        Assert.Equal(2, tenants.ChildCollections);
        Assert.Equal((10, 5, 6 + 1), (tenants.Actions, tenants.ImpactActions, tenants.ActionFields));
        // Dados de referência: só ações (sincronizar, apagar uma chave, onboarding).
        Assert.True(reference.Workspace);
        Assert.Equal((4, 3), (reference.Actions, reference.ImpactActions));
    }

    [Fact]
    public void Area_so_de_entrada_de_outro_sistema_nao_vira_tela_e_vira_pergunta()
    {
        var (surface, layout) = Analyzed();

        Assert.Equal(["Events", "Shipments", "Partner"], surface.Integrations);
        // A outra pergunta é a dos nomes: o contrato os dá em inglês e nenhum texto do projeto os nomeia.
        Assert.Equal(["integration", "names"], layout.Questions.Select(item => item.Id));
        Assert.Contains("Events", layout.Questions[0].Text);
    }

    [Fact]
    public void Lista_so_de_leitura_nao_tem_criar_nem_apagar_e_abre_detalhe_em_gaveta()
    {
        var (_, layout) = Analyzed();

        var orders = layout.Find("Orders")!;
        Assert.Equal(ListPresentations.Table, orders.List);
        Assert.Equal(FilterForms.Inline, orders.FilterForm);
        Assert.True(orders.Paginated);
        Assert.Null(orders.Create);
        Assert.Null(orders.Edit);
        Assert.False(orders.ConfirmDelete);
        Assert.Equal(InteractionPatterns.Drawer, orders.Detail);
        Assert.Contains("Somente leitura", orders.Why);
        Assert.Contains("3 consultas de leitura", orders.Why);
        Assert.DoesNotContain("Criar e editar", orders.Why);
    }

    [Fact]
    public void Acoes_de_impacto_abrem_confirmacao_em_janela_e_a_area_sem_lista_vira_pagina_do_item()
    {
        var (_, layout) = Analyzed();

        var catalog = layout.Find("Catalog")!;
        Assert.Equal(2, catalog.ConfirmActions);
        Assert.Null(catalog.Create);
        Assert.Contains("confirmação", catalog.Why);
        var tenants = layout.Find("Tenants")!;
        Assert.True(tenants.Workspace);
        Assert.Equal(ListPresentations.None, tenants.List);
        Assert.Equal(InteractionPatterns.Page, tenants.Detail);
        Assert.Equal((10, 5), (tenants.Actions, tenants.ConfirmActions));
        Assert.Contains("Sem lista no contrato", tenants.Why);
        Assert.Contains("a que pede dados tem 7 campo(s) e abre em página própria", tenants.Why);
        Assert.Equal(4, layout.Signals.Destinations);
        Assert.Equal(["Orders", "Catalog", "Tenants", "Reference data"], layout.Navigation.Areas.SelectMany(area => area.Items));
    }

    [Fact]
    public void A_analise_de_tarefa_grava_e_le_de_volta_com_as_acoes_e_a_area_de_trabalho()
    {
        var (_, layout) = Analyzed();

        var read = InterfaceLayout.Parse("{\"layout\": " + layout.ToJson().ToJsonString() + "}")!;
        Assert.Equal((10, 5, true), (read.Find("Tenants")!.Actions, read.Find("Tenants")!.ConfirmActions, read.Find("Tenants")!.Workspace));
        Assert.Equal(layout.ToJson().ToJsonString(), read.ToJson().ToJsonString());
    }

    [Fact]
    public void Contrato_de_cadastro_e_de_tarefa_juntos_mantem_o_cadastro_completo_e_a_leitura_so_leitura()
    {
        var paths = new JsonObject();
        Route(paths, "/api/customers", "get", ["name", "page", "size"]);
        Route(paths, "/api/customers", "post", body: 4);
        Route(paths, "/api/customers/{id}", "get");
        Route(paths, "/api/customers/{id}", "put", body: 4);
        Route(paths, "/api/customers/{id}", "delete");
        Route(paths, "/api/orders/not-imported", "get", ["page", "size"]);
        var surface = OpenApiSurface.Read(new JsonObject { ["openapi"] = "3.0.1", ["paths"] = paths }.ToJsonString())!;

        var customers = surface.Resources.Single(resource => resource.Name == "Customers");
        Assert.True(customers.FullCrud && customers.List && customers.Detail);
        Assert.Equal((4, 0, 1), (customers.Fields, customers.Actions, customers.ReadViews));
        var orders = surface.Resources.Single(resource => resource.Name == "Orders");
        Assert.True(orders.ReadOnly);
        Assert.False(orders.Create);
        var layout = InterfaceLayoutAnalyzer.Analyze(Signals(surface.Resources));
        Assert.NotNull(layout.Find("Customers")!.Create);
        Assert.True(layout.Find("Customers")!.ConfirmDelete);
        Assert.Null(layout.Find("Orders")!.Create);
    }

    [Fact]
    public void Contrato_em_yaml_de_tarefa_vira_os_mesmos_sinais()
    {
        const string yaml = """
            openapi: 3.0.1
            components:
              securitySchemes:
                adminKey: { type: apiKey, in: header, name: X-Admin-Key }
            security:
              - adminKey: []
            paths:
              /api/invoices/overdue:
                get:
                  parameters:
                    - { in: query, name: customerId }
                    - { in: query, name: page }
                    - { in: query, name: size }
              /api/invoices/{invoiceId}/reissue:
                post: {}
              /api/invoices/{invoiceId}/void:
                delete: {}
              /api/invoices/{invoiceId}/notes:
                put:
                  requestBody:
                    content:
                      application/json:
                        schema:
                          properties:
                            text: {}
              /v1/notifications:
                post:
                  security: []
                  requestBody:
                    content:
                      application/json:
                        schema:
                          properties:
                            kind: {}
            """;
        var surface = OpenApiSurface.Read(yaml)!;

        var invoices = Assert.Single(surface.Resources);
        Assert.Equal("Invoices", invoices.Name);
        Assert.True(invoices.List && invoices.ReadOnly && invoices.Paginated);
        Assert.Equal((1, 1), (invoices.Filters, invoices.ReadViews));
        Assert.Equal((3, 2, 1), (invoices.Actions, invoices.ImpactActions, invoices.ActionFields));
        Assert.Equal(["Notifications"], surface.Integrations);
        var layout = InterfaceLayoutAnalyzer.Analyze(Signals(surface.Resources, surface.Integrations));
        Assert.Null(layout.Find("Invoices")!.Create);
        Assert.Equal(2, layout.Find("Invoices")!.ConfirmActions);
    }

    // ---- O nome que o desenho dá ao recurso ----

    [Theory]
    [InlineData("Pedido com atenção", "Orders")]
    [InlineData("pedidos", "Orders")]
    [InlineData("SKU sem vínculo e vínculo de produto", "Catalog")]
    [InlineData("Item do checklist de onboarding", "Tenants")]
    [InlineData("Prazos e alertas do tenant", "Tenants")]
    [InlineData("Agenda de reconciliação", "Tenants")]
    [InlineData("Sincronização dos dados de referência", "Reference data")]
    public void O_nome_do_desenho_e_reconhecido_sem_acento_caixa_plural_e_pelas_palavras_do_caminho(string declared, string expected)
    {
        var surface = OpenApiSurface.Read(TaskContract())!;

        var index = ResourceNames.Match(declared, surface.Resources);

        Assert.True(index >= 0, $"\"{declared}\" não foi reconhecido");
        Assert.Equal(expected, surface.Resources[index].Name);
    }

    [Fact]
    public void Nome_sem_nada_em_comum_com_os_recursos_nao_e_reconhecido()
    {
        var surface = OpenApiSurface.Read(TaskContract())!;

        Assert.Equal(-1, ResourceNames.Match("Relatório financeiro", surface.Resources));
        Assert.Equal(-1, ResourceNames.Match("de com sem", surface.Resources));
    }

    [Fact]
    public void Escolha_do_desenho_com_nome_diferente_vale_no_recurso_reconhecido_e_a_que_o_contrato_nao_permite_e_dita()
    {
        var declared = new DeclaredLayout(null, null, "O painel só lê pedidos.", [new("Pedido com atenção", InteractionPatterns.Drawer, null, InteractionPatterns.Page)]);
        var (_, layout) = Analyzed(declared);

        Assert.DoesNotContain(layout.Divergences, divergence => divergence.Contains("não é um recurso reconhecido"));
        var orders = layout.Find("Orders")!;
        Assert.Equal(InteractionPatterns.Page, orders.Detail);
        Assert.Null(orders.Create);
        Assert.Contains(layout.Divergences, divergence => divergence.Contains("reconhecido como Orders") && divergence.Contains("criar não se aplica") && divergence.Contains("A escolha foi ignorada"));
        Assert.Contains(layout.Divergences, divergence => divergence.StartsWith("Orders: o desenho decidiu detalhe em página própria"));
        Assert.Equal(InterfaceLayout.DeclaredOrigin, layout.Origin);
    }

    [Fact]
    public void Recurso_declarado_sem_rota_correspondente_entra_como_declarado_e_o_aviso_diz_o_que_fazer()
    {
        var declared = new DeclaredLayout(null, null, "A equipe pediu um relatório.", [new("Relatório financeiro", InteractionPatterns.Page, null, InteractionPatterns.Page)]);
        var (_, layout) = Analyzed(declared);

        var report = layout.Find("Relatório financeiro")!;
        Assert.True(report.Assumed);
        Assert.Equal(InteractionPatterns.Page, report.Create);
        Assert.Equal("/relatorio-financeiro", report.Route);
        Assert.Contains("sem rota correspondente", report.Why);
        var warning = Assert.Single(layout.Divergences);
        Assert.Contains("sem rota correspondente", warning);
        Assert.Contains("a API precisa expor a rota", warning);
        Assert.Contains("repita a escolha com o nome de um deles", warning);
        Assert.Contains("Orders, Catalog, Tenants, Reference data", warning);
    }

    [Fact]
    public void Recurso_declarado_sem_contrato_lido_diz_que_nenhum_recurso_foi_lido()
    {
        var declared = new DeclaredLayout(null, null, "Decidido no desenho.", [new("Pedidos", InteractionPatterns.Drawer, null, null)]);
        var layout = InterfaceLayoutAnalyzer.Analyze(Signals([], contractRead: false), declared);

        Assert.Contains("nenhum recurso lido do contrato", Assert.Single(layout.Divergences));
        Assert.NotNull(layout.Find("Pedidos"));
    }

    // ---- O sinal de conteúdo público ----

    private static InterfaceSignals FromIdea(string idea, string? contract = null) => InterfaceSignalReader.FromDesign(new IdeaArtifacts(idea, null, null, null), contract);

    [Fact]
    public void Catalogo_de_produtos_num_painel_autenticado_por_chave_nao_e_conteudo_publico()
    {
        var signals = FromIdea("Painel de administração do catálogo de produtos e dos pedidos, acessado com a chave de administração da equipe.", TaskContract());
        var layout = InterfaceLayoutAnalyzer.Analyze(signals);

        Assert.False(signals.PublicContent);
        Assert.True(signals.Authenticated);
        Assert.Equal(InterfaceKinds.Spa, layout.Kind);
        Assert.Contains(signals.IntegrationRoutes!, route => route == "Events");
    }

    [Theory]
    [InlineData("Painel do catálogo de produtos com login para a equipe.")]
    [InlineData("Painel interno do catálogo, de uso interno da equipe.")]
    [InlineData("É uma SPA sem SSR nem SEO, pois é um painel autenticado por login.")]
    [InlineData("O painel não tem área pública nem visitantes: só a equipe entra, com senha.")]
    [InlineData("O painel consome a API pública do marketplace e a documentação pública dela, com autenticação por chave.")]
    public void Texto_que_nega_ou_so_cita_o_publico_de_outro_sistema_nao_vira_conteudo_publico(string idea) =>
        Assert.False(FromIdea(idea).PublicContent);

    [Theory]
    [InlineData("Site com o catálogo de produtos da loja, para quem passa na rua.")]
    [InlineData("Vitrine de produtos aberta a todos, com páginas indexadas por buscadores.")]
    [InlineData("Páginas públicas com as vagas abertas.")]
    public void Site_publico_continua_sendo_reconhecido(string idea) => Assert.True(FromIdea(idea).PublicContent);

    [Fact]
    public void Vitrine_publica_e_painel_do_lojista_com_login_continuam_hibridos()
    {
        var layout = InterfaceLayoutAnalyzer.Analyze(FromIdea("Vitrine pública de produtos e painel do lojista com login."));

        Assert.Equal(InterfaceKinds.Hybrid, layout.Kind);
    }

    [Fact]
    public void O_bloco_que_o_proprio_spock_grava_na_arquitetura_nao_realimenta_o_sinal_publico()
    {
        var files = new MemoryProjectFiles();
        var path = IdeaDocuments.ArchitectureFile(files.Naming());
        files.Write(path, """
            # Arquitetura

            ## Stack

            - **frontend**: React com Vite, painel autenticado por login para a equipe.

            ## Formato da interface

            - **Tipo:** Híbrido (área pública e painel). Há conteúdo público e uma área autenticada.
            - **Pergunta em aberto (seo):** O conteúdo público precisa aparecer em buscadores? SEO e catálogo público.

            ## Dados

            - Pedidos (tabela orders)
            """);

        var signals = InterfaceSignalReader.FromProject(files);

        Assert.False(signals.PublicContent);
        Assert.True(signals.Authenticated);
    }
}
