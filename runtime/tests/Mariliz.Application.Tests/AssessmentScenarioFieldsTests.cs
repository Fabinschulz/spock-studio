using System.Text.Json;
using Mariliz.Application.Integrations;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Tests;

// Os campos que dizem por que um cenário existe (objetivo, criticidade, risco, critérios de aceite, origem) são opcionais: o plano
// escrito antes deles continua lendo e mantém o mesmo hash, e o que vem fora da regra é recusado com o campo certo.
public sealed class AssessmentScenarioFieldsTests
{
    private static readonly PlanStep[] Steps = [new(StepKinds.Open, Path: "/"), new(StepKinds.ConsoleClean)];

    private static PlanCheck Check(PlanScenario scenario, ValueRedactor? secrets = null) =>
        PlanValidator.Check(new AssessmentPlan(PlanContract.Version, [scenario]), secrets);

    private static PlanScenario With(
        string? objective = null, string? criticality = null, string? risk = null, IReadOnlyList<string>? acceptance = null, string? origin = null) =>
        new("home", "Abrir o painel", Steps, null, objective, criticality, risk, acceptance, origin);

    [Fact]
    public void Plano_sem_os_campos_novos_segue_aceito_e_a_escrita_dele_nao_ganha_chaves()
    {
        var check = Check(With());

        Assert.True(check.Accepted);
        var json = JsonSerializer.Serialize(check.Plan, IntegrationJson.Options);
        foreach (var key in new[] { "objective", "criticality", "risk", "acceptance", "origin" })
            Assert.DoesNotContain($"\"{key}\"", json);
    }

    [Fact]
    public void Campos_dados_sao_guardados_aparados_e_mudam_o_hash()
    {
        var plain = Check(With());
        var full = Check(With("  Abrir o painel  ", "Critical", " Ninguém vê o painel ", ["  Mostra o título  ", "", "Sem erro no console"], "GET /painel"));

        Assert.True(full.Accepted);
        var scenario = Assert.Single(full.Plan!.Scenarios);
        Assert.Equal(("Abrir o painel", "critical", "Ninguém vê o painel", "GET /painel"), (scenario.Objective, scenario.Criticality, scenario.Risk, scenario.Origin));
        Assert.Equal(["Mostra o título", "Sem erro no console"], scenario.Acceptance);
        Assert.NotEqual(plain.Hash, full.Hash);
    }

    [Fact]
    public void Campos_em_branco_saem_do_plano_e_o_hash_volta_ao_do_plano_sem_eles()
    {
        var plain = Check(With());
        var blank = Check(With("  ", " ", "", [" ", ""], null));

        Assert.True(blank.Accepted);
        Assert.Equal(plain.Hash, blank.Hash);
    }

    [Fact]
    public void Criticidade_fora_da_lista_e_recusada_com_o_campo()
    {
        var problem = Assert.Single(Check(With(criticality: "urgent")).Problems);

        Assert.Equal((PlanProblems.ScenarioField, "scenarios[0].criticality"), (problem.Code, problem.Where));
    }

    [Fact]
    public void Texto_longo_demais_e_recusado_com_o_campo()
    {
        var problem = Assert.Single(Check(With(objective: new string('x', PlanValidator.MaxScenarioText + 1))).Problems);

        Assert.Equal((PlanProblems.ScenarioField, "scenarios[0].objective"), (problem.Code, problem.Where));
    }

    [Fact]
    public void Criterios_demais_ou_com_quebra_de_linha_sao_recusados()
    {
        var tooMany = Check(With(acceptance: [.. Enumerable.Range(0, PlanValidator.MaxAcceptance + 1).Select(i => $"c{i}")]));
        var multiline = Check(With(acceptance: ["linha 1\nlinha 2"]));

        Assert.Equal(PlanProblems.ScenarioField, Assert.Single(tooMany.Problems).Code);
        Assert.Equal("scenarios[0].acceptance[0]", Assert.Single(multiline.Problems).Where);
    }

    [Fact]
    public void A_senha_de_teste_escrita_em_um_dos_campos_e_recusada()
    {
        var secrets = new ValueRedactor(["s3nh4-de-teste"]);

        var check = Check(With(risk: "Entrar com s3nh4-de-teste falha"), secrets);

        var problem = Assert.Single(check.Problems);
        Assert.Equal((PlanProblems.SecretInText, "scenarios[0].risk"), (problem.Code, problem.Where));
    }
}
