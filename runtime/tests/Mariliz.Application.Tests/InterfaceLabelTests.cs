using System.Text.Json.Nodes;
using Mariliz.Application.Design;
using Mariliz.Application.Ideas;
using Mariliz.Application.Scaffold;

namespace Mariliz.Application.Tests;

// Os nomes na tela quando os recursos vêm do contrato: em português quando o projeto os diz ou a pessoa informa, e o grupo do menu só quando diz algo.
public sealed class InterfaceLabelTests
{
    private const string Idea = "Painel interno para a equipe cuidar do catálogo de produtos e dos usuários da plataforma, com chave de acesso.";

    private static string Contract(params string[] resources)
    {
        var paths = new JsonObject();
        foreach (var resource in resources)
            paths[$"/api/{resource}"] = new JsonObject { ["get"] = new JsonObject() };
        return new JsonObject { ["openapi"] = "3.0.1", ["paths"] = paths }.ToJsonString();
    }

    private static InterfaceSignals FromDesign(string contract, string idea = Idea, params string[] epics)
    {
        var backlog = new JsonObject
        {
            ["epics"] = new JsonArray(epics.Select(title => (JsonNode)new JsonObject
            {
                ["title"] = title,
                ["stories"] = new JsonArray(new JsonObject { ["title"] = $"Como equipe, quero a lista de {title}" })
            }).ToArray())
        };
        return InterfaceSignalReader.FromDesign(new IdeaArtifacts(idea, null, null, backlog), contract);
    }

    private static DeclaredLayout Names(params (string Name, string Label)[] names) =>
        DeclaredLayout.From(new JsonObject
        {
            ["resources"] = new JsonArray(names.Select(item => (JsonNode)new JsonObject { ["name"] = item.Name, ["label"] = item.Label }).ToArray())
        })!;

    private static IReadOnlyDictionary<string, string> Files(InterfaceLayout layout) =>
        ScaffoldLayout.Files(layout, null, ScaffoldShell.Plain("Painel")).ToDictionary(file => file.File, file => file.Content);

    [Fact]
    public void O_nome_sai_da_palavra_em_portugues_que_o_projeto_ja_escreve()
    {
        var layout = InterfaceLayoutAnalyzer.Analyze(FromDesign(Contract("catalog", "usuarios", "tenants")));

        Assert.Equal(["Catálogo", "Usuários", "Tenants"], layout.Resources.Select(resource => resource.Title));
        // A rota e o identificador seguem o contrato.
        Assert.Equal(["/catalog", "/usuarios", "/tenants"], layout.Resources.Select(resource => resource.Route));
        var question = Assert.Single(layout.Questions, item => item.Id == "names");
        Assert.Contains("o que o contrato nomeia Tenants?", question.Text);
        Assert.Contains("\"layout.declared.resources\"", question.Text);
    }

    [Theory]
    [InlineData("tenants", "Cada locatário tem um plano; a tela lista os locatários.", "Locatários")]
    [InlineData("tenants", "Cada locatário tem um plano.", "Locatário")]
    [InlineData("orders", "A equipe acompanha os pedidos.", "Pedidos")]
    [InlineData("tenants", "Cada loja tem um plano.", null)]
    [InlineData("data", "Os dados dos clientes ficam no banco.", "Dados")]
    [InlineData("not-imported", "Pedidos não importados.", null)]
    public void Sem_base_no_texto_o_nome_nao_e_inventado(string resource, string text, string? label)
    {
        var signals = FromDesign(Contract(resource), text);

        Assert.Equal(label, Assert.Single(signals.Resources).Label);
    }

    [Theory]
    [InlineData("clientes")]
    [InlineData("pedidos")]
    public void Nome_de_contrato_que_ja_e_portugues_nao_vira_pergunta(string resource)
    {
        var layout = InterfaceLayoutAnalyzer.Analyze(FromDesign(Contract(resource), "Painel interno com chave de acesso."));

        Assert.DoesNotContain(layout.Questions, item => item.Id == "names");
    }

    [Fact]
    public void O_nome_informado_no_desenho_vale_sem_motivo_e_fica_gravado()
    {
        var layout = InterfaceLayoutAnalyzer.Analyze(FromDesign(Contract("catalog", "tenants")), Names(("tenants", "Lojas")));

        Assert.Equal(["Catálogo", "Lojas"], layout.Resources.Select(resource => resource.Title));
        Assert.Equal(["catalog", "tenants"], layout.Resources.Select(resource => resource.Slug));
        Assert.Equal(InterfaceLayout.Recommended, layout.Origin);
        Assert.Empty(layout.Divergences);
        Assert.DoesNotContain(layout.Questions, item => item.Id == "names");

        var read = InterfaceLayout.From(JsonNode.Parse(layout.ToJson().ToJsonString())!.AsObject())!;
        Assert.Equal(["Catálogo", "Lojas"], read.Resources.Select(resource => resource.Title));
        Assert.Equal("Tenants", read.Find("lojas")!.Name);
        Assert.Contains("**Lojas:** (`Tenants` no contrato) Lojas: lista em tabela", string.Join('\n', InterfaceLayoutGuidance.ArchitectureLines(layout)));
        var rule = InterfaceLayoutGuidance.RuleNote(new ResolvedLayout(layout, true));
        Assert.Contains("Tenants, shown to the person as \"Lojas\" (`/tenants`)", rule);
        Assert.Equal("Tenants", InterfaceLayoutGuidance.Mentioned(layout, "Criar a tela de lojas")!.Name);
    }

    [Fact]
    public void O_nome_escrito_no_arquivo_gravado_vale_sem_refazer_o_desenho()
    {
        var saved = InterfaceLayoutAnalyzer.Analyze(FromDesign(Contract("tenants"))).ToJson();
        saved["declared"] = Names(("tenants", "Lojas")).ToJson();

        var read = InterfaceLayout.From(JsonNode.Parse(saved.ToJsonString())!.AsObject())!;

        Assert.Equal("Lojas", Assert.Single(read.Resources).Title);
        Assert.DoesNotContain(read.Questions, item => item.Id == "names");
    }

    [Theory]
    [InlineData("lojistas", "Lojas", "não é um recurso lido")]
    [InlineData("tenants", "Catálogo", "já é o de outro destino")]
    [InlineData("tenants", "Início", "já é o de outro destino")]
    public void Nome_para_recurso_que_nao_existe_ou_repetido_e_dito_e_nao_entra(string resource, string label, string reason)
    {
        var layout = InterfaceLayoutAnalyzer.Analyze(FromDesign(Contract("catalog", "tenants")), Names((resource, label)));

        Assert.Equal(["Catálogo", "Tenants"], layout.Resources.Select(item => item.Title));
        Assert.Contains(reason, Assert.Single(layout.Divergences));
    }

    [Fact]
    public void So_o_nome_de_tela_dispensa_o_motivo_e_a_decisao_de_formato_nao()
    {
        static IdeaCheck Check(string declared) => InterfaceChecks.For(
            new JsonObject
            {
                ["stack"] = new JsonArray(new JsonObject { ["area"] = "frontend", ["choice"] = "React" }),
                ["interfaceLayout"] = JsonNode.Parse(declared)
            }, new JsonObject(), null).Single(check => check.Id == "interface-layout");

        Assert.True(Check("""{"resources": [{"name": "tenants", "label": "Lojas"}]}""").Passed);
        Assert.False(Check("""{"resources": [{"name": "tenants", "label": "Lojas", "create": "modal"}]}""").Passed);
        Assert.False(Check("""{"navigation": "sidebar", "resources": [{"name": "tenants", "label": "Lojas"}]}""").Passed);
        Assert.Contains("até 40 caracteres", Check($$"""{"resources": [{"name": "tenants", "label": "{{new string('a', 41)}}"}]}""").Detail);
    }

    [Fact]
    public void Menu_partida_e_titulos_saem_com_os_nomes_de_tela_e_sem_o_grupo_principal()
    {
        var layout = InterfaceLayoutAnalyzer.Analyze(FromDesign(Contract("catalog", "tenants"), "Painel interno com chave de acesso."),
            Names(("catalog", "Catálogo"), ("tenants", "Lojas")));
        var files = Files(layout);

        var navigation = files[ScaffoldLayout.NavigationFile];
        Assert.Contains("{ label: \"Catálogo\", href: \"/catalog\", icon: LayersIcon }", navigation);
        Assert.Contains("{ label: \"Lojas\", href: \"/tenants\", icon: BriefcaseIcon }", navigation);
        Assert.DoesNotContain("Principal", navigation);
        Assert.DoesNotContain("title: \"", navigation);
        Assert.Contains("title?: string", navigation);
        Assert.Contains("navigation.length > 1 && group.title", files[ScaffoldKit.HomeFile]);
        var screens = files.Where(file => file.Key.EndsWith("/index.tsx", StringComparison.Ordinal) && file.Key != ScaffoldKit.HomeFile).Select(file => file.Value).ToList();
        Assert.Contains(screens, content => content.Contains("title=\"Lojas\"", StringComparison.Ordinal) || content.Contains("title={\"Lojas\"}", StringComparison.Ordinal));
        Assert.All(screens, content => Assert.DoesNotContain("\"Tenants\"", content));
    }

    [Fact]
    public void Com_mais_de_um_grupo_o_que_tem_assunto_leva_titulo_e_o_sem_assunto_vem_antes()
    {
        var signals = FromDesign(Contract("catalog", "tenants"), "Painel interno com chave de acesso.", "Catálogo de produtos");
        var navigation = Files(InterfaceLayoutAnalyzer.Analyze(signals))[ScaffoldLayout.NavigationFile];

        Assert.Contains("title: \"Catálogo de produtos\"", navigation);
        Assert.DoesNotContain("Principal", navigation);
        Assert.True(navigation.IndexOf("\"/tenants\"", StringComparison.Ordinal) < navigation.IndexOf("title: \"Catálogo de produtos\"", StringComparison.Ordinal), navigation);
    }

    [Fact]
    public void A_arquitetura_recebe_os_nomes_do_contrato_para_nomear_as_telas()
    {
        var artifacts = new IdeaArtifacts(Idea, new JsonObject(), null, null);

        var request = IdeaPrompts.Request(IdeaStages.Architecture, artifacts, null, ["Catalog", "Tenants"]);

        Assert.Contains("<contrato>\nRecursos da API existente: Catalog, Tenants\n</contrato>", request.Messages[1].Content);
        Assert.Contains("não traduza por conta própria", request.Messages[0].Content);
    }
}
