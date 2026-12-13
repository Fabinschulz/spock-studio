using Mariliz.Application.Boot;

namespace Mariliz.Application.Tests;

/// <summary>Sinais tools/model no BootResult: só o que o registro e os fatos já sabem.</summary>
public class BootObservabilityTests
{
    [Fact]
    public void Build_lista_metodos_concluidos_e_nao_inventa_modelo()
    {
        var facts = new BootFacts("p-1", true, "loja", new HashSet<string>(), true, 1, 1, 0, true,
            DateTimeOffset.UtcNow, [], null, "openai");
        var intent = new IntentResult(IntentResolution.Resolved, "engineering.project_overview", "text", "engineering", [], null,
            "quais tecnologias", ModelStages.Skipped);
        var record = new BootRecord
        {
            Mode = BootMode.Request,
            Intent = intent,
            Steps =
            [
                new BootStep
                {
                    Id = "context", Kind = StepKinds.Context, Title = "Reunir o contexto", Status = StepStatuses.Completed,
                    Summary = "ok"
                },
                new BootStep
                {
                    Id = "cap", Kind = StepKinds.Capability, Title = "Consultar", CapabilityId = "engineering.project_overview",
                    Method = "engineering.profile", Status = StepStatuses.Completed, Summary = "Perfil lido."
                },
                new BootStep
                {
                    Id = "skip", Kind = StepKinds.Capability, Title = "Pulada", Method = "management.milestones",
                    Status = StepStatuses.Skipped, Summary = "sem vínculo"
                }
            ]
        };

        var result = BootResults.Build(record, facts, new CapabilityRegistry(), null, null, null);

        Assert.Equal(["boot.context", "engineering.profile"], result.ToolsConsulted);
        Assert.Equal(ModelStages.Skipped, result.Model!.Stage);
        Assert.Equal("openai", result.Model.Provider);
        Assert.Null(result.Model.ModelId);
    }

    [Fact]
    public void Build_traz_id_do_modelo_so_quando_o_gasto_gravou()
    {
        var facts = new BootFacts("p-1", true, "loja", new HashSet<string>(), true, 0, 0, 0, true, DateTimeOffset.UtcNow, [],
            null, "anthropic");
        var intent = new IntentResult(IntentResolution.Resolved, "engineering.project_overview", "model", "engineering", [], null,
            "pedido", ModelStages.Used);
        var record = new BootRecord
        {
            Mode = BootMode.Request,
            Intent = intent,
            ModelUsage = new BootModelUsage(1, 100, 20, "claude-sonnet-4"),
            Steps =
            [
                new BootStep
                {
                    Id = "cap", Kind = StepKinds.Capability, Title = "Consultar", Method = "engineering.profile",
                    Status = StepStatuses.Completed, Summary = "ok"
                }
            ]
        };

        var result = BootResults.Build(record, facts, new CapabilityRegistry(), null, null, null);

        Assert.Equal(ModelStages.Used, result.Model!.Stage);
        Assert.Equal("anthropic", result.Model.Provider);
        Assert.Equal("claude-sonnet-4", result.Model.ModelId);
    }

    [Fact]
    public void Sem_gateway_de_modelo_o_provedor_fica_nulo()
    {
        var facts = new BootFacts("p-1", true, "loja", new HashSet<string>(), false, 0, 0, 0, false, null, ["model"]);
        var intent = new IntentResult(IntentResolution.NeedsClarification, null, "text", null,
            [new IntentCandidate("management.risks", 1, 0.5, [])], "Qual delas?", "pedido");
        var result = BootResults.Unresolved(intent, new CapabilityRegistry(), facts, new CapabilityRegistry().Resolve(facts));

        Assert.Empty(result.ToolsConsulted!);
        Assert.Equal(ModelStages.Skipped, result.Model!.Stage);
        Assert.Null(result.Model.Provider);
        Assert.Null(result.Model.ModelId);
    }
}