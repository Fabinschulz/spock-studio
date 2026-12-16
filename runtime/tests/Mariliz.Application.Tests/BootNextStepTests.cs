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

    private static BootResult TaskResult(bool harness, bool model = true, params string[] agents)
    {
        var registry = new CapabilityRegistry();
        var facts = new BootFacts("p-1", true, "loja", new HashSet<string>(registry.All.SelectMany(capability => capability.Methods)), model, 1, 1, 0, harness,
            DateTimeOffset.UtcNow, [], agents);
        var intent = new IntentResult(IntentResolution.Resolved, "composite.task_to_development", "text", "engineering", [], null, "atue nas tarefas");
        var record = new BootRecord { Mode = BootMode.Request, Autonomy = AutonomyLevel.Preparation, Intent = intent };
        return BootResults.Build(record, facts, registry, null, null, null);
    }

    [Fact]
    public void Tarefa_sem_o_Harness_comeca_por_preparar_o_ambiente_do_projeto()
    {
        var result = TaskResult(harness: false);

        Assert.Equal(BootOutcomes.Handoff, result.Outcome);
        Assert.Equal("/configurar", result.Route);
        Assert.StartsWith("Comece por \"Configurar o ambiente de engenharia\"", result.NextStep, StringComparison.Ordinal);
        Assert.Equal(["Depois: Tarefas abertas, só quando a etapa anterior terminar e você aprovar.",
            "Depois: Pedido de engenharia, só quando a etapa anterior terminar e você aprovar."], result.Pending);
    }

    [Fact]
    public void Tarefa_com_o_ambiente_ja_pronto_pula_a_configuracao_e_vai_direto_a_escolher_a_tarefa()
    {
        var result = TaskResult(harness: true);

        Assert.Null(result.Route);
        Assert.Contains("Pulei \"Configurar o ambiente de engenharia\"", string.Join(" ", result.Done), StringComparison.Ordinal);
        Assert.StartsWith("Escolha a tarefa", result.NextStep, StringComparison.Ordinal);
        Assert.Equal(["Depois: Pedido de engenharia, só quando a etapa anterior terminar e você aprovar."], result.Pending);
    }

    [Fact]
    public void Tarefa_sem_provedor_de_IA_segue_e_nao_manda_configurar_chave()
    {
        var result = TaskResult(harness: true, model: false);

        Assert.Equal(BootOutcomes.Handoff, result.Outcome);
        Assert.Null(result.Route);
        Assert.StartsWith("Escolha a tarefa", result.NextStep, StringComparison.Ordinal);
        var note = Assert.Single(result.Problems, problem => problem.StartsWith("Nenhum provedor de IA configurado", StringComparison.Ordinal));
        Assert.Contains("regras do motor", note, StringComparison.Ordinal);
        Assert.Contains("instale um agente", note, StringComparison.Ordinal);
    }

    [Fact]
    public void Tarefa_sem_provedor_e_com_agente_instalado_diz_qual_agente_trabalha_sem_chave()
    {
        var note = Assert.Single(TaskResult(harness: true, model: false, "Claude Code", "Codex CLI").Problems,
            problem => problem.StartsWith("Nenhum provedor de IA configurado", StringComparison.Ordinal));

        Assert.Contains("Agentes instalados neste computador: Claude Code, Codex CLI", note, StringComparison.Ordinal);
        Assert.Contains("sem chave", note, StringComparison.Ordinal);
    }

    [Fact]
    public void Tarefa_com_provedor_nao_traz_o_aviso_de_modelo() =>
        Assert.DoesNotContain(TaskResult(harness: true).Problems, problem => problem.Contains("provedor de IA", StringComparison.Ordinal));

    private static BootResult Handoff(string capabilityId, bool harness)
    {
        var registry = new CapabilityRegistry();
        var facts = new BootFacts("p-1", true, "loja", new HashSet<string>(registry.All.SelectMany(capability => capability.Methods)), true, 1, 1, 0, harness,
            DateTimeOffset.UtcNow, []);
        var intent = new IntentResult(IntentResolution.Resolved, capabilityId, "text", "engineering", [], null, "pedido");
        var record = new BootRecord { Mode = BootMode.Request, Autonomy = AutonomyLevel.Preparation, Intent = intent };
        return BootResults.Build(record, facts, registry, null, null, null);
    }

    [Fact]
    public void Pedido_de_engenharia_sem_Harness_explica_o_risco_e_oferece_configurar()
    {
        var result = Handoff("engineering.request", harness: false);

        Assert.Contains(result.Problems, problem => problem.Contains("Harness de Engenharia", StringComparison.Ordinal));
        Assert.Equal("engineering.configure", result.Alternatives[0].CapabilityId);
        Assert.Contains("configurar o Harness", result.NextStep, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Pedido_de_engenharia_com_Harness_nao_pede_para_configurar_de_novo()
    {
        var result = Handoff("engineering.request", harness: true);

        Assert.DoesNotContain(result.Problems, problem => problem.Contains("Harness de Engenharia", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Alternatives, alternative => alternative.CapabilityId == "engineering.configure");
        Assert.StartsWith("Abra \"Pedido de engenharia\"", result.NextStep, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("engineering.code_question")]
    [InlineData("engineering.modernization")]
    [InlineData("quality.review_changes")]
    public void Engenharia_e_qualidade_sem_Harness_avisam(string capabilityId) =>
        Assert.Contains(Handoff(capabilityId, harness: false).Problems, problem => problem.Contains("Harness de Engenharia", StringComparison.Ordinal));

    [Theory]
    [InlineData("ideas.idea_to_project")]
    [InlineData("engineering.configure")]
    public void Ideia_e_configurar_o_ambiente_nao_recebem_o_aviso_de_Harness(string capabilityId) =>
        Assert.DoesNotContain(Handoff(capabilityId, harness: false).Problems, problem => problem.Contains("Harness de Engenharia", StringComparison.Ordinal));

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

    private static IntentResult Resolved(string id) =>
        new(IntentResolution.Resolved, id, "text", "management", [new IntentCandidate(id, 20, 1, [])], null, "pedido");

    private static BootResult BlockedOpenItems(BootFacts facts)
    {
        var registry = new CapabilityRegistry();
        var capability = registry.Find("management.open_items")!;
        return BootResults.Blocked(capability, registry.Resolve(capability, facts), Resolved(capability.Id), registry, facts);
    }

    [Fact]
    public void Jira_conectado_sem_vinculo_pede_so_o_vinculo()
    {
        var result = BlockedOpenItems(WithoutIntegration() with { ConnectedIntegrations = 1 });

        Assert.Equal(BootOutcomes.NeedsInput, result.Outcome);
        Assert.Contains(result.Problems, problem => problem.Contains("já está conectado", StringComparison.Ordinal));
        Assert.Equal("Vincular ao projeto", result.RouteLabel);
        Assert.Contains("não é preciso conectar outra vez", result.NextStep, StringComparison.Ordinal);
    }

    [Fact]
    public void Sem_conexao_nenhuma_pede_conectar()
    {
        var result = BlockedOpenItems(WithoutIntegration());

        Assert.Contains(result.Problems, problem => problem.Contains("Nenhum GitHub ou Jira está conectado", StringComparison.Ordinal));
        Assert.Equal("Abrir Serviços", result.RouteLabel);
    }

    [Fact]
    public void Sem_projeto_escolhido_cita_os_projetos_que_tem_a_fonte()
    {
        var facts = WithoutIntegration() with { ProjectId = null, ProjectAuthorized = false, ProjectName = null, LinkedProjects = ["api", "loja"] };

        var result = BlockedOpenItems(facts);

        Assert.Null(result.Route);
        Assert.Contains(result.Problems, problem => problem.EndsWith("Com GitHub ou Jira vinculado: api, loja.", StringComparison.Ordinal));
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
