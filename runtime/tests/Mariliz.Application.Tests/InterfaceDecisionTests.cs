using System.Text.Json.Nodes;
using Mariliz.Application.Design;
using Mariliz.Application.Ideas;
using Xunit;

namespace Mariliz.Application.Tests;

// A decisão de design system é bloqueante: um projeto com interface web não aprova a arquitetura sem ela, e a decisão fica gravada
// para o prompt, a regra do Harness, o esqueleto e o juiz de interface lerem.
public sealed class InterfaceDecisionTests
{
    private const string Kit = """{"choice": "@mariliz/ui-kit", "reason": "Design system da organização.", "requirements": ["NFR-02"], "verification": "Teste de acessibilidade por tela."}""";

    private static JsonObject Spec(bool quality = true, string? openQuestion = null) => JsonNode.Parse($$"""
        {"title": "Painel", "problem": "p", "users": ["u"], "goals": ["g"],
         "requirements": [{"id": "REQ-01", "text": "O sistema deve listar pedidos.", "priority": "must"}],
         "nonFunctional": [{"id": "NFR-01", "text": "O sistema deve responder em dois segundos."}{{(quality ? """, {"id": "NFR-02", "text": "O painel deve ser responsivo, acessível por teclado e ter contraste adequado."}""" : "")}}],
         "openQuestions": [{{(openQuestion is null ? "" : $"\"{openQuestion}\"")}}]}
        """)!.AsObject();

    private static JsonObject Architecture(string? designSystem, string frontend = "React com Vite", string area = "frontend")
    {
        var architecture = JsonNode.Parse($$"""
            {"style": "SPA", "summary": "s", "components": [], "stack": [{"area": "{{area}}", "choice": "{{frontend}}", "reason": "r"}]}
            """)!.AsObject();
        if (designSystem is not null) architecture["designSystem"] = JsonNode.Parse(designSystem);
        return architecture;
    }

    private static IdeaCheck? Check(JsonObject architecture, JsonObject spec, ProjectScope? scope = null) =>
        InterfaceChecks.For(architecture, spec, scope).SingleOrDefault();

    [Fact]
    public void Interface_web_sem_a_decisao_de_design_system_nao_passa_e_diz_como_decidir()
    {
        var check = Check(Architecture(null), Spec())!;

        Assert.False(check.Passed);
        Assert.Contains("falta \"designSystem\"", check.Detail);
        Assert.Contains("@mariliz/ui-kit", check.Detail);
    }

    [Fact]
    public void A_pergunta_em_aberto_sobre_identidade_visual_nao_substitui_a_decisao()
    {
        var spec = Spec(openQuestion: "Existe identidade visual ou design system a seguir (por exemplo @mariliz/ui-kit)?");

        var check = Check(Architecture(null), spec)!;

        Assert.False(check.Passed);
        Assert.Contains("a pergunta em aberto da especificação", check.Detail);
        Assert.True(Check(Architecture(Kit), spec)!.Passed);
    }

    [Fact]
    public void O_kit_com_motivo_e_o_requisito_de_qualidade_passa()
    {
        Assert.True(Check(Architecture(Kit), Spec())!.Passed);
    }

    [Theory]
    [InlineData("""{"choice": "talvez", "reason": "x"}""", "precisa ser @mariliz/ui-kit, outra identidade ou nenhum")]
    [InlineData("""{"choice": "@mariliz/ui-kit", "reason": "", "requirements": ["NFR-02"]}""", "reason")]
    [InlineData("""{"choice": "outra identidade", "reason": "Guia de marca do cliente.", "requirements": ["NFR-02"]}""", "identity")]
    [InlineData("""{"choice": "@mariliz/ui-kit", "reason": "x", "requirements": ["NFR-09"]}""", "NFR-09")]
    [InlineData("""{"choice": "@mariliz/ui-kit", "reason": "x", "requirements": ["NFR-01"]}""", "qualidade de interface (NFR-02)")]
    public void Decisao_incompleta_ou_solta_do_requisito_de_qualidade_nao_passa(string designSystem, string expected)
    {
        var check = Check(Architecture(designSystem), Spec())!;

        Assert.False(check.Passed);
        Assert.Contains(expected, check.Detail);
    }

    [Fact]
    public void Outra_identidade_e_nenhum_design_system_passam_quando_dizem_o_motivo()
    {
        Assert.True(Check(Architecture("""{"choice": "outra identidade", "identity": "Guia de marca do cliente", "reason": "O cliente exige a marca dele.", "requirements": ["NFR-02"]}"""), Spec())!.Passed);
        Assert.True(Check(Architecture("""{"choice": "nenhum", "reason": "Protótipo descartável.", "requirements": ["NFR-02"]}"""), Spec())!.Passed);
    }

    [Fact]
    public void O_kit_e_de_React_e_nao_serve_a_Angular()
    {
        var check = Check(Architecture(Kit, "Angular"), Spec())!;

        Assert.False(check.Passed);
        Assert.Contains("é para React", check.Detail);
    }

    [Fact]
    public void Sem_requisito_de_qualidade_na_especificacao_a_decisao_nao_precisa_citar_nenhum()
    {
        Assert.True(Check(Architecture("""{"choice": "@mariliz/ui-kit", "reason": "Padrão da organização."}"""), Spec(quality: false))!.Passed);
    }

    [Fact]
    public void Sem_interface_web_a_decisao_nao_e_exigida()
    {
        Assert.Null(Check(Architecture(null, "ASP.NET Core", "backend"), Spec()));
        var backendOnly = ProjectScope.Parse(JsonNode.Parse("""{"create": "backend"}""")).Scope;
        Assert.Null(Check(Architecture(null), Spec(), backendOnly));
    }

    [Fact]
    public void A_arquitetura_inteira_so_passa_com_a_decisao()
    {
        var spec = Spec();
        var without = IdeaChecks.Architecture(Architecture(null), spec);
        var with = IdeaChecks.Architecture(Architecture(Kit), spec);

        Assert.Contains(without, check => check.Id == "design-system" && !check.Passed);
        Assert.Contains(with, check => check.Id == "design-system" && check.Passed);
    }

    [Fact]
    public void A_decisao_vai_para_o_documento_e_para_o_arquivo_que_os_outros_leem()
    {
        var documents = IdeaDocuments.Render(new IdeaArtifacts("ideia", Spec(), Architecture(Kit), JsonNode.Parse("""{"epics": []}""")!.AsObject()), Mariliz.Core.Policy.HarnessNaming.Spock);

        var architecture = documents.Single(document => document.Path.EndsWith("arquitetura.md", StringComparison.Ordinal)).Content;
        Assert.Contains("## Design system", architecture);
        Assert.Contains("**@mariliz/ui-kit**", architecture);
        Assert.Contains("Atende a NFR-02.", architecture);

        var file = documents.Single(document => document.Path == ".spock/arquitetura/interface.json").Content;
        var decision = InterfaceDecision.Parse(file)!;
        Assert.True(decision.UsesKit);
        Assert.True(decision.AccessibilityRequired);
        Assert.Equal(["NFR-02"], decision.Requirements);
        Assert.Contains("\"package\": \"@mariliz/ui-kit\"", file);
    }

    [Fact]
    public void Sem_a_decisao_nenhum_arquivo_de_interface_e_gravado()
    {
        var documents = IdeaDocuments.Render(new IdeaArtifacts("ideia", Spec(), Architecture(null, "ASP.NET Core", "backend"), JsonNode.Parse("""{"epics": []}""")!.AsObject()), Mariliz.Core.Policy.HarnessNaming.Spock);

        Assert.DoesNotContain(documents, document => document.Path.EndsWith("interface.json", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("@mariliz/ui-kit", DesignSystemChoices.Kit)]
    [InlineData("Outra identidade", DesignSystemChoices.Other)]
    [InlineData("outro: Material puro", DesignSystemChoices.Other)]
    [InlineData("Nenhum", DesignSystemChoices.None)]
    [InlineData("sem design system", DesignSystemChoices.None)]
    [InlineData("kit", DesignSystemChoices.Kit)]
    public void A_opcao_e_lida_do_texto_que_a_pessoa_ou_o_agente_escreveu(string text, string expected) =>
        Assert.Equal(expected, DesignSystemChoices.Normalize(text));

    [Fact]
    public void Texto_que_nao_e_uma_opcao_nao_vira_decisao() =>
        Assert.Null(DesignSystemChoices.Normalize("depois a gente vê"));

    [Fact]
    public void Arquivo_quebrado_ou_sem_opcao_conhecida_nao_vira_decisao()
    {
        Assert.Null(InterfaceDecision.Parse("{"));
        Assert.Null(InterfaceDecision.Parse("""{"designSystem": {"choice": "talvez"}}"""));
        Assert.Null(InterfaceDecision.Parse(null));
    }
}
