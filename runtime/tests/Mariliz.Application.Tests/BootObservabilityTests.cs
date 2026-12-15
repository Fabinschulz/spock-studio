using Mariliz.Application.Boot;

namespace Mariliz.Application.Tests;

/// <summary>Sinais tools/model/juízes no BootResult: só o que o registro e os fatos já sabem.</summary>
public class BootObservabilityTests
{
    [Fact]
    public void Build_lista_metodos_concluidos_e_nao_inventa_modelo_nem_juizes()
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
        Assert.NotNull(result.Judges);
        Assert.Null(result.Judges.CapabilityId);
        Assert.Null(result.Judges.Summary);
        Assert.Empty(result.Judges.Notes);
    }

    [Fact]
    public void Build_traz_juizes_so_quando_quality_review_concluiu()
    {
        var facts = new BootFacts("p-1", true, "loja", new HashSet<string>(), true, 0, 0, 0, true, DateTimeOffset.UtcNow, [],
            null, "openai");
        var intent = new IntentResult(IntentResolution.Resolved, "quality.review_changes", "text", "engineering", [], null,
            "revisar alterações", ModelStages.Skipped);
        var record = new BootRecord
        {
            Mode = BootMode.Request,
            Intent = intent,
            Steps =
            [
                new BootStep
                {
                    Id = "review", Kind = StepKinds.Capability, Title = "Revisar", CapabilityId = "quality.review_changes",
                    Method = "quality.review.start", Status = StepStatuses.Completed,
                    Summary = "Revisão concluída: nenhum problema encontrado pelas verificações determinísticas.",
                    Evidence =
                    [
                        "1 de 1 arquivo alterado analisado linha a linha.",
                        "Não rodaram: Conformidade.",
                        "Só leitura: nada no projeto foi alterado e nenhum comando do projeto foi executado."
                    ]
                },
                // Handoff de outra revisão não inventa parecer: só Capability concluída conta.
                new BootStep
                {
                    Id = "branch", Kind = StepKinds.Handoff, Title = "Abrir branch", CapabilityId = "quality.review_branch",
                    Method = "quality.review.start", Status = StepStatuses.Completed, Summary = "Pronto."
                }
            ]
        };

        var result = BootResults.Build(record, facts, new CapabilityRegistry(), null, null, null);

        Assert.Equal("quality.review_changes", result.Judges!.CapabilityId);
        Assert.Equal("Revisão concluída: nenhum problema encontrado pelas verificações determinísticas.", result.Judges.Summary);
        Assert.Equal(["Não rodaram: Conformidade."], result.Judges.Notes);
    }

    [Fact]
    public void Build_traz_o_veredito_de_cada_juiz_e_a_serializacao_os_omite_sem_revisao()
    {
        var facts = new BootFacts("p-1", true, "loja", new HashSet<string>(), true, 0, 0, 0, true, DateTimeOffset.UtcNow, [], null, "openai");
        var intent = new IntentResult(IntentResolution.Resolved, "quality.review_changes", "text", "engineering", [], null, "revisar alterações", ModelStages.Skipped);
        var record = new BootRecord
        {
            Mode = BootMode.Request,
            Intent = intent,
            Steps =
            [
                new BootStep
                {
                    Id = "review", Kind = StepKinds.Capability, Title = "Revisar", CapabilityId = "quality.review_changes",
                    Method = "quality.review.start", Status = StepStatuses.Completed, Summary = "Revisão parcial.",
                    Judges = [new JudgeVerdictLine("requirements", "Requisitos", "approved"), new JudgeVerdictLine("model", "Revisão por modelo de IA", "not_run")]
                }
            ]
        };

        var result = BootResults.Build(record, facts, new CapabilityRegistry(), null, null, null);
        var json = System.Text.Json.JsonSerializer.SerializeToNode(result.Judges, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;

        Assert.Equal(["Requisitos", "Revisão por modelo de IA"], result.Judges!.Verdicts!.Select(v => v.Name));
        Assert.Equal("not_run", json["verdicts"]![1]!["verdict"]!.GetValue<string>());
        var withoutReview = System.Text.Json.JsonSerializer.SerializeToNode(new BootJudgesObservability(), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        Assert.Null(withoutReview["verdicts"]);
    }

    [Fact]
    public void Build_poe_a_avaliacao_incompleta_no_pendente_e_nao_em_um_resultado_limpo()
    {
        var facts = new BootFacts("p-1", true, "loja", new HashSet<string>(), true, 0, 0, 0, true, DateTimeOffset.UtcNow, [], null, "openai");
        var intent = new IntentResult(IntentResolution.Resolved, "quality.review_changes", "text", "engineering", [], null, "revisar alterações", ModelStages.Skipped);
        BootRecord Record(params string[] evidence) => new()
        {
            Mode = BootMode.Request,
            Intent = intent,
            Steps =
            [
                new BootStep
                {
                    Id = "review", Kind = StepKinds.Capability, Title = "Revisar", CapabilityId = "quality.review_changes",
                    Method = "quality.review.start", Status = StepStatuses.Completed, Summary = "Revisão parcial.", Evidence = [.. evidence]
                }
            ]
        };

        var partial = BootResults.Build(Record("1 de 1 arquivo analisado.", "Não rodaram: Conformidade, Requisitos."), facts, new CapabilityRegistry(), null, null, null);
        var complete = BootResults.Build(Record("1 de 1 arquivo analisado."), facts, new CapabilityRegistry(), null, null, null);

        Assert.Equal(["Avaliação incompleta. Não rodaram: Conformidade, Requisitos."], partial.Pending);
        Assert.Empty(complete.Pending);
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
        Assert.NotNull(result.Judges);
        Assert.Null(result.Judges.CapabilityId);
        Assert.Null(result.Judges.Summary);
        Assert.Empty(result.Judges.Notes);
    }
}