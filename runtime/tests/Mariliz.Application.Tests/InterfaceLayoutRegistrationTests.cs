using System.Text.Json.Nodes;
using Mariliz.Application.Design;
using Mariliz.Application.Ideas;
using Mariliz.Application.Tests.Support;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Tests;

// A análise do formato roda sozinha com o desenho, vira parte do documento de arquitetura e do interface.json (ao lado da decisão de design system),
// aceita a correção da pessoa com motivo e nunca volta da tela como decisão.
public sealed class InterfaceLayoutRegistrationTests
{
    private const string Kit = """{"choice": "@mariliz/ui-kit", "reason": "Design system da organização.", "requirements": ["NFR-02"], "verification": "Teste de acessibilidade por tela."}""";

    private static JsonObject Spec() => JsonNode.Parse("""
        {"title": "Painel de pedidos", "problem": "A equipe controla pedidos em planilhas.", "users": ["Atendente autenticado por login"], "goals": ["g"],
         "requirements": [
           {"id": "REQ-01", "text": "O atendente deve listar, cadastrar, editar e remover clientes, filtrando a lista por nome e status.", "priority": "must"},
           {"id": "REQ-02", "text": "O atendente deve listar e cadastrar pedidos, consultar o detalhe do pedido e filtrar por período e situação.", "priority": "must"}],
         "nonFunctional": [{"id": "NFR-02", "text": "O painel deve ser responsivo, acessível por teclado e ter contraste adequado."}], "openQuestions": []}
        """)!.AsObject();

    private static JsonObject Architecture(string? layout = null)
    {
        var architecture = JsonNode.Parse("""
            {"style": "SPA", "summary": "Painel interno.", "components": [], "data": ["Clientes (tabela customers)", "Pedidos (tabela orders)"],
             "stack": [{"area": "frontend", "choice": "React com Vite", "reason": "r"}], "designSystem": 
            """ + Kit + "}")!.AsObject();
        if (layout is not null) architecture["interfaceLayout"] = JsonNode.Parse(layout);
        return architecture;
    }

    private static JsonObject Backlog() => JsonNode.Parse("""
        {"epics": [{"title": "Cadastros", "stories": [{"title": "Listar e cadastrar clientes", "acceptance": ["A lista mostra os clientes com filtro por nome."]}]},
                   {"title": "Atendimento", "stories": [{"title": "Acompanhar pedidos", "acceptance": ["A tela de pedidos lista e filtra por situação."]}]}]}
        """)!.AsObject();

    private static IdeaArtifacts Artifacts(string? layout = null) => new("Painel de pedidos", Spec(), Architecture(layout), Backlog());

    [Fact]
    public void A_analise_sai_do_desenho_sozinha_com_os_recursos_o_crud_e_a_justificativa()
    {
        var layout = InterfaceAnalysis.For(Artifacts(), null)!;

        Assert.Equal(InterfaceKinds.Spa, layout.Kind);
        var clients = layout.Find("Clientes")!;
        Assert.Equal(ListPresentations.Table, clients.List);
        Assert.NotNull(clients.Create);
        Assert.True(clients.ConfirmDelete);
        Assert.True(clients.Assumed);
        Assert.NotNull(layout.Find("Pedidos")!.Detail);
        Assert.Contains(layout.Questions, question => question.Id == "fields");
        Assert.True(layout.Signals.Authenticated);
    }

    [Fact]
    public void Projeto_sem_interface_web_nao_tem_analise()
    {
        var backend = Artifacts() with { Architecture = JsonNode.Parse("""{"style": "API", "summary": "s", "components": [], "stack": [{"area": "backend", "choice": "ASP.NET Core", "reason": "r"}]}""")!.AsObject() };

        Assert.Null(InterfaceAnalysis.For(backend, null));
    }

    [Fact]
    public void A_analise_vai_para_o_arquivo_de_interface_e_para_o_documento_de_arquitetura_para_a_pessoa_conferir_antes_de_aprovar()
    {
        var artifacts = Artifacts();
        var layout = InterfaceAnalysis.For(artifacts, null);

        var documents = IdeaDocuments.Render(artifacts, HarnessNaming.Spock, layout);

        var architecture = documents.Single(document => document.Path.EndsWith("arquitetura.md", StringComparison.Ordinal)).Content;
        Assert.Contains("## Formato da interface", architecture);
        Assert.Contains("**Tipo:** SPA", architecture);
        Assert.Contains("**Navegação:**", architecture);
        var file = documents.Single(document => document.Path == ".spock/arquitetura/interface.json").Content;
        Assert.True(InterfaceDecision.Parse(file)!.UsesKit);
        var stored = InterfaceLayout.Parse(file)!;
        Assert.Equal(layout!.ToJson().ToJsonString(), stored.ToJson().ToJsonString());
        Assert.Equal(layout.Questions.Select(question => question.Id), stored.Questions.Select(question => question.Id));
    }

    [Fact]
    public void O_arquivo_antigo_so_com_a_decisao_continua_valido_e_sem_analise()
    {
        Assert.Null(InterfaceLayout.Parse("""{"designSystem": {"choice": "kit", "package": "@mariliz/ui-kit", "reason": "x"}}"""));
        Assert.Null(InterfaceLayout.Parse(null));
        Assert.Null(InterfaceLayout.Parse("{ quebrado"));
    }

    [Fact]
    public void A_analise_acompanha_a_arquitetura_e_o_backlog_para_a_tela_e_nao_volta_como_decisao()
    {
        var approved = Artifacts();
        var architecture = InterfaceAnalysis.Attach((JsonObject)approved.Architecture!.DeepClone(), IdeaStages.Architecture, approved, null)!;
        var specification = InterfaceAnalysis.Attach(approved.Specification, IdeaStages.Specification, approved, null)!;

        Assert.NotNull(architecture[InterfaceAnalysis.DerivedKey]);
        Assert.Null(specification[InterfaceAnalysis.DerivedKey]);
        var stripped = InterfaceAnalysis.Strip(architecture)!;
        Assert.Null(stripped[InterfaceAnalysis.DerivedKey]);
        Assert.NotNull(architecture[InterfaceAnalysis.DerivedKey]);
    }

    [Fact]
    public void A_correcao_com_motivo_vale_e_fica_registrada_a_sem_motivo_e_recusada_pela_conferencia()
    {
        const string declared = """{"navigation": "sidebar", "reason": "A equipe já usa menu lateral nos outros sistemas.", "resources": [{"name": "Clientes", "create": "page"}]}""";
        var layout = InterfaceAnalysis.For(Artifacts(declared), null)!;

        Assert.Equal(NavigationKinds.Sidebar, layout.Navigation.Kind);
        Assert.Equal(InterfaceLayout.DeclaredOrigin, layout.Origin);
        Assert.Equal(InteractionPatterns.Page, layout.Find("Clientes")!.Create);
        Assert.Contains(layout.Divergences, text => text.Contains("A equipe já usa menu lateral", StringComparison.Ordinal));
        var stored = InterfaceLayout.Parse("{\"layout\": " + layout.ToJson().ToJsonString() + "}")!;
        Assert.Equal("A equipe já usa menu lateral nos outros sistemas.", stored.Declared!.Reason);

        var checks = IdeaChecks.Architecture(Architecture("""{"navigation": "sidebar"}"""), Spec());
        var check = Assert.Single(checks, item => item.Id == "interface-layout");
        Assert.False(check.Passed);
        Assert.Contains("reason", check.Detail);
        Assert.Contains(IdeaChecks.Architecture(Architecture("""{"navigation": "gaveta", "reason": "x"}"""), Spec()), item => item.Id == "interface-layout" && !item.Passed);
        Assert.Contains(IdeaChecks.Architecture(Architecture(declared), Spec()), item => item.Id == "interface-layout" && item.Passed);
        Assert.DoesNotContain(IdeaChecks.Architecture(Architecture(), Spec()), item => item.Id == "interface-layout");
    }

    [Fact]
    public void A_correcao_que_a_pessoa_gravou_no_arquivo_sobrevive_a_uma_nova_revisao_do_desenho()
    {
        using var project = new TempProject();
        const string declared = """{"navigation": "sidebar", "reason": "Decisão da equipe."}""";
        var first = InterfaceAnalysis.For(Artifacts(declared), null)!;
        project.Write(".spock/arquitetura/interface.json", "{\"layout\": " + first.ToJson().ToJsonString() + "}");

        var revised = InterfaceAnalysis.For(Artifacts(), new TestFilesFactory().Open(project.Root))!;

        Assert.Equal(NavigationKinds.Sidebar, revised.Navigation.Kind);
        Assert.Equal("Decisão da equipe.", revised.Declared!.Reason);
    }

    [Fact]
    public void Sem_o_desenho_a_analise_sai_do_projeto_com_o_contrato_da_api_lido_do_disco()
    {
        using var project = new TempProject();
        project.Write(".spock/arquitetura/arquitetura.md", "# Arquitetura\n\n## Stack\n\n- **frontend**: React com Vite. Painel interno.\n");
        project.Write("docs/openapi.json", """
            {"openapi": "3.0.1", "components": {"securitySchemes": {"bearer": {"type": "http"}}},
             "paths": {"/clientes": {"get": {"parameters": [{"in": "query", "name": "page"}, {"in": "query", "name": "busca"}]},
                                      "post": {"requestBody": {"content": {"application/json": {"schema": {"properties": {"nome": {}, "email": {}}}}}}}},
                       "/clientes/{id}": {"put": {"requestBody": {"content": {"application/json": {"schema": {"properties": {"nome": {}, "email": {}}}}}}}, "delete": {}}}}
            """);

        var resolved = InterfaceLayouts.Resolve(new TestFilesFactory().Open(project.Root));

        Assert.False(resolved.Stored);
        var clients = resolved.Layout.Find("Clientes")!;
        Assert.False(clients.Assumed);
        Assert.Equal(InteractionPatterns.Modal, clients.Create);
        Assert.True(resolved.Layout.Signals.ContractRead);
        Assert.True(resolved.Layout.Signals.Authenticated);
    }
}
