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

    private static IntentResult Clarify(params string[] ids) =>
        new(IntentResolution.NeedsClarification, null, "text", "management", [.. ids.Select(id => new IntentCandidate(id, 5, 0.5, []))], "Qual delas?", "pedido");

    private static BootFacts WithoutIntegration(bool harness = true) =>
        new("p-1", true, "loja", new HashSet<string>(new CapabilityRegistry().All.SelectMany(capability => capability.Methods)), true, 0, 0, 0, harness,
            DateTimeOffset.UtcNow, []);

    [Fact]
    public void Esclarecimento_com_todas_as_opcoes_bloqueadas_pela_mesma_falta_mostra_o_bloqueio()
    {
        var registry = new CapabilityRegistry();
        var facts = WithoutIntegration();
        var result = BootResults.Unresolved(Clarify("management.risks", "management.tracking"), registry, facts, registry.Resolve(facts));

        Assert.Equal(BootOutcomes.NeedsInput, result.Outcome);
        Assert.Empty(result.Alternatives);
        Assert.Contains("Riscos do projeto e Andamento do projeto", result.Headline, StringComparison.Ordinal);
        Assert.Equal("/integracoes", result.Route);
        Assert.Equal("Abrir Serviços", result.RouteLabel);
    }

    [Fact]
    public void Esclarecimento_com_uma_opcao_disponivel_continua_perguntando()
    {
        var registry = new CapabilityRegistry();
        var facts = WithoutIntegration();
        var result = BootResults.Unresolved(Clarify("management.risks", "engineering.knowledge"), registry, facts, registry.Resolve(facts));

        Assert.Equal(BootOutcomes.NeedsClarification, result.Outcome);
        Assert.Equal(2, result.Alternatives.Count);
    }
}
