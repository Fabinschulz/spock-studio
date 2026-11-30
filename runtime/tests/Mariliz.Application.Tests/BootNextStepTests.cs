using Mariliz.Application.Boot;

namespace Mariliz.Application.Tests;

// O "próximo passo" do preparo do projeto é uma ação, não a repetição de uma pendência.
public class BootNextStepTests
{
    private static string NextStep(bool harnessApplied, int integrationLinks, bool modelConfigured)
    {
        var facts = new BootFacts("p-1", true, "loja", new HashSet<string>(), modelConfigured, integrationLinks, 0, 0, harnessApplied,
            DateTimeOffset.UtcNow, []);
        var record = new BootRecord { Mode = BootMode.Project, Autonomy = AutonomyLevel.Preparation };
        return BootResults.Build(record, facts, new CapabilityRegistry(), null, null, null).NextStep!;
    }

    [Fact]
    public void Sem_Harness_o_passo_e_configurar_o_ambiente() =>
        Assert.StartsWith("Configure o ambiente", NextStep(harnessApplied: false, integrationLinks: 0, modelConfigured: false), StringComparison.Ordinal);

    [Fact]
    public void Sem_integracao_o_passo_manda_para_Servicos() =>
        Assert.Contains("Serviços", NextStep(harnessApplied: true, integrationLinks: 0, modelConfigured: false), StringComparison.Ordinal);

    [Fact]
    public void Com_integracao_e_sem_modelo_o_passo_manda_para_Modelos_de_IA() =>
        Assert.Contains("Modelos de IA", NextStep(harnessApplied: true, integrationLinks: 1, modelConfigured: false), StringComparison.Ordinal);

    [Fact]
    public void Com_tudo_pronto_o_passo_e_pedir_ou_consultar() =>
        Assert.StartsWith("O projeto está preparado", NextStep(harnessApplied: true, integrationLinks: 1, modelConfigured: true), StringComparison.Ordinal);
}
