using Mariliz.Application.Planning;

namespace Mariliz.Application.Tests;

// EP-3: o cálculo do plano de várias tarefas. É função pura da entrada e dos sinais de código, então aqui os sinais entram prontos; o que lê
// o projeto de verdade (arquivo citado, git, índice) fica em PlanningServiceTests.
public sealed class PlanningAnalyzerTests
{
    internal const string Criteria = "Implementar o que o título pede.\n\nCritérios de aceite\n- o valor sai correto\n- o caso limite é coberto\n";

    internal static PlanItemInput Item(
        string key, string text = Criteria, string priority = "Medium", string type = "Task", string status = "To Do", string category = StatusCategories.Todo,
        IReadOnlyList<PlanLinkInput>? links = null, IReadOnlyList<string>? components = null, string? parent = null, IReadOnlyList<string>? subtasks = null) =>
        new(key, $"Título de {key}", type, priority, status, category, text, [], components ?? [], parent, subtasks ?? [], links ?? [], []);

    internal static PlanLinkInput Blocks(string key) => new(PlanLinkKinds.Blocks, PlanLinkKinds.Outward, key, null, StatusCategories.Unknown);

    internal static PlanLinkInput BlockedBy(string key, string? status = null, string category = StatusCategories.Unknown) =>
        new(PlanLinkKinds.Blocks, PlanLinkKinds.Inward, key, status, category);

    internal static ItemCodeSignals Files(params string[] cited) => new(cited, [], [], []);

    internal static PlanCodeSignals Signals(bool isolation = true, bool index = true, params (string Key, ItemCodeSignals Code)[] byItem) =>
        new(index, new PlanIsolation(isolation, isolation ? "Repositório git: worktree por tarefa." : "Sem repositório git."),
            byItem.ToDictionary(entry => entry.Key, entry => entry.Code, StringComparer.Ordinal), []);

    internal static PlanContent Analyze(IReadOnlyList<PlanItemInput> items, PlanCodeSignals signals, int maxParallel = 2, IReadOnlyList<EffortSample>? history = null) =>
        PlanAnalyzer.Analyze(new PlanInput(items, new PlanOptions(maxParallel, history ?? [])), signals, "hash-de-teste");

    private static PlanItem Of(PlanContent plan, string key) => plan.Items.Single(item => item.Key == key);

    [Fact]
    public void Tarefas_sem_ligacao_e_com_arquivos_distintos_sao_independentes_e_andam_em_paralelo()
    {
        var plan = Analyze([Item("ABC-1"), Item("ABC-2")], Signals(true, true, ("ABC-1", Files("src/Billing/Invoice.cs")), ("ABC-2", Files("web/Checkout/Cart.tsx"))));

        Assert.All(plan.Items, item => Assert.Equal(PlanClasses.Independent, item.Classification));
        var step = Assert.Single(plan.Schedule.Steps);
        Assert.Equal(StepModes.Parallel, step.Mode);
        Assert.Equal(["ABC-1", "ABC-2"], step.Items);
        Assert.All(plan.Items, item => Assert.True(item.Parallel.Allowed));
        Assert.Contains(step.Checks, check => check.Contains("nenhuma aresta", StringComparison.Ordinal));
        Assert.Empty(plan.Edges);
        var phase = Assert.Single(plan.Phases);
        Assert.Equal(["src/Billing", "web/Checkout"], phase.Groups.Select(group => group.Area));
    }

    [Fact]
    public void Uma_dependencia_declarada_vira_aresta_com_evidencia_e_as_duas_pontas_dizem_o_mesmo()
    {
        // A mesma ligação declarada pelos dois lados (bloqueia / é bloqueada por) é uma aresta só.
        var plan = Analyze([Item("ABC-1", links: [Blocks("ABC-2")]), Item("ABC-2", links: [BlockedBy("ABC-1")])], Signals());

        var edge = Assert.Single(plan.Edges);
        Assert.Equal(("ABC-1", "ABC-2", EdgeKinds.Dependency, true), (edge.From, edge.To, edge.Kind, edge.Ordered));
        var evidence = Assert.Single(edge.Evidence);
        Assert.Equal((EvidenceKinds.TrackerLink, EvidenceBasis.Declared), (evidence.Kind, evidence.Basis));
        Assert.Equal(PlanClasses.Dependent, Of(plan, "ABC-2").Classification);
        Assert.Equal(["ABC-1"], Of(plan, "ABC-2").DependsOn);
        Assert.Equal(["ABC-2"], Of(plan, "ABC-1").Enables);
        Assert.Equal(PlanClasses.Independent, Of(plan, "ABC-1").Classification);
    }

    [Fact]
    public void As_fases_nascem_das_camadas_do_grafo_e_mudam_com_o_conteudo()
    {
        var chain = Analyze([Item("ABC-1", links: [Blocks("ABC-2")]), Item("ABC-2", links: [Blocks("ABC-3")]), Item("ABC-3"), Item("ABC-4")], Signals());
        var flat = Analyze([Item("ABC-1"), Item("ABC-2")], Signals());

        Assert.Equal([1, 2, 3], chain.Phases.Select(phase => phase.Index));
        Assert.Equal(["ABC-1", "ABC-4"], chain.Phases[0].Items);
        Assert.Equal(["ABC-2"], chain.Phases[1].Items);
        Assert.Equal(["ABC-3"], chain.Phases[2].Items);
        Assert.Contains("ABC-2 depende de ABC-1", chain.Phases[1].Reason, StringComparison.Ordinal);
        Assert.Equal(Enumerable.Range(1, 3), chain.Schedule.Steps.Select(step => step.Phase).Distinct());
        // Sem dependência nenhuma só há uma fase: nada de uma lista de fases igual para todo projeto.
        Assert.Single(flat.Phases);
        Assert.NotEqual(chain.Phases.Count, flat.Phases.Count);
    }

    [Fact]
    public void Dentro_da_fase_os_itens_se_agrupam_pela_area_declarada_ou_detectada()
    {
        var plan = Analyze(
            [Item("ABC-1", components: ["Pagamentos"]), Item("ABC-2", components: ["Pagamentos"]), Item("ABC-3", components: ["Catálogo"])], Signals());

        var groups = Assert.Single(plan.Phases).Groups;
        Assert.Equal(["Catálogo", "Pagamentos"], groups.Select(group => group.Area));
        Assert.Equal(["ABC-1", "ABC-2"], groups[1].Items);
    }

    [Fact]
    public void Duas_tarefas_que_citam_o_mesmo_arquivo_sao_conflitantes_e_nunca_andam_juntas()
    {
        var plan = Analyze([Item("ABC-1"), Item("ABC-2")], Signals(true, true, ("ABC-1", Files("web/Checkout/Cart.tsx")), ("ABC-2", Files("web/Checkout/Cart.tsx"))));

        Assert.All(plan.Items, item => Assert.Equal(PlanClasses.Conflicting, item.Classification));
        Assert.Equal(["ABC-2"], Of(plan, "ABC-1").ConflictsWith);
        var edge = Assert.Single(plan.Edges, edge => edge.Kind == EdgeKinds.SharedFile);
        Assert.True(edge.Conflict);
        Assert.Equal(EvidenceBasis.Observed, edge.Evidence[0].Basis);
        Assert.Equal(2, plan.Schedule.Steps.Count);
        Assert.All(plan.Schedule.Steps, step => Assert.Equal(StepModes.Sequence, step.Mode));
        Assert.Contains("conflita com ABC-2", plan.Schedule.Steps[0].Reason, StringComparison.Ordinal);
        Assert.Contains(Of(plan, "ABC-1").Risks, risk => risk.Kind == RiskKinds.SharedFile && risk.Level == RiskLevels.High);
        Assert.All(plan.Items, item => Assert.False(item.Parallel.Allowed));
    }

    [Fact]
    public void Arquivo_em_comum_so_por_palpite_do_indice_tambem_e_conflito_mas_marcado_como_palpite()
    {
        var plan = Analyze([Item("ABC-1"), Item("ABC-2")], Signals(true, true,
            ("ABC-1", new ItemCodeSignals([], [], ["src/Pricing/Rules.cs"], [])), ("ABC-2", new ItemCodeSignals([], [], ["src/Pricing/Rules.cs"], []))));

        Assert.All(plan.Items, item => Assert.Equal(PlanClasses.Conflicting, item.Classification));
        var evidence = Assert.Single(plan.Edges).Evidence.Single();
        Assert.Equal((EvidenceKinds.IndexFile, EvidenceBasis.Inferred), (evidence.Kind, evidence.Basis));
        Assert.Contains("palpite", evidence.Detail, StringComparison.Ordinal);
        Assert.All(plan.Schedule.Steps, step => Assert.Equal(StepModes.Sequence, step.Mode));
    }

    [Fact]
    public void Dependente_que_tambem_mexe_no_mesmo_arquivo_continua_dependente_porque_o_par_ja_esta_em_ordem()
    {
        var plan = Analyze([Item("ABC-1", links: [Blocks("ABC-2")]), Item("ABC-2")], Signals(true, true, ("ABC-1", Files("src/A.cs")), ("ABC-2", Files("src/A.cs"))));

        Assert.Equal(PlanClasses.Dependent, Of(plan, "ABC-2").Classification);
        Assert.Empty(Of(plan, "ABC-2").ConflictsWith);
        Assert.Equal(PlanClasses.Independent, Of(plan, "ABC-1").Classification);
    }

    [Fact]
    public void Tarefa_que_depende_de_item_aberto_fora_da_selecao_fica_bloqueada_e_nao_entra_no_cronograma()
    {
        var plan = Analyze(
            [Item("ABC-1", links: [BlockedBy("ZZZ-9", "In Progress", StatusCategories.InProgress)]), Item("ABC-2")], Signals(true, true, ("ABC-2", Files("src/B.cs"))));

        var blocked = Of(plan, "ABC-1");
        Assert.Equal(PlanClasses.Blocked, blocked.Classification);
        var blocker = Assert.Single(blocked.Blockers);
        Assert.Equal(BlockerKinds.OpenDependencyOutside, blocker.Kind);
        Assert.Contains("ZZZ-9", blocker.Reason, StringComparison.Ordinal);
        Assert.Equal(["ABC-1"], plan.Blocked);
        Assert.DoesNotContain(plan.Phases.SelectMany(phase => phase.Items), key => key == "ABC-1");
        Assert.DoesNotContain(plan.Schedule.Steps.SelectMany(step => step.Items), key => key == "ABC-1");
        Assert.False(blocked.Parallel.Allowed);
    }

    [Fact]
    public void Dependencia_fora_da_selecao_ja_concluida_nao_bloqueia_e_sem_status_bloqueia()
    {
        var plan = Analyze(
            [Item("ABC-1", links: [BlockedBy("ZZZ-1", "Done", StatusCategories.Done)]), Item("ABC-2", links: [BlockedBy("ZZZ-2")]), Item("ABC-3", links: [BlockedBy("ZZZ-3", "Fechado")])],
            Signals());

        Assert.Empty(Of(plan, "ABC-1").Blockers);
        Assert.Contains("sem status informado", Of(plan, "ABC-2").Blockers.Single().Reason, StringComparison.Ordinal);
        // O texto do status que o tracker deu basta para reconhecer "concluída" quando a categoria não veio.
        Assert.Empty(Of(plan, "ABC-3").Blockers);
    }

    [Fact]
    public void Sem_criterios_de_aceite_ou_sem_descricao_a_tarefa_nunca_entra_como_pronta()
    {
        var plan = Analyze(
            [Item("ABC-1", text: "Descrição longa o bastante, mas sem nenhum critério de aceite escrito."), Item("ABC-2", text: ""), Item("ABC-3", text: "Dado um carrinho\nQuando o frete é calculado\nEntão o valor soma o imposto"),
             Item("ABC-4", text: "Fazer o ajuste.\n- [ ] o botão aparece\n- [x] o teste existe")],
            Signals());

        Assert.Equal([BlockerKinds.NoCriteria], Of(plan, "ABC-1").Blockers.Select(blocker => blocker.Kind));
        Assert.Equal([BlockerKinds.MissingInformation, BlockerKinds.NoCriteria], Of(plan, "ABC-2").Blockers.Select(blocker => blocker.Kind).Order(StringComparer.Ordinal));
        Assert.Empty(Of(plan, "ABC-3").Blockers);
        Assert.Empty(Of(plan, "ABC-4").Blockers);
        Assert.Equal(["ABC-1", "ABC-2"], plan.Blocked);
        Assert.Contains(Of(plan, "ABC-1").Risks, risk => risk.Kind == RiskKinds.NoCriteria && risk.Level == RiskLevels.High);
    }

    [Fact]
    public void Quem_depende_de_uma_tarefa_bloqueada_tambem_fica_bloqueado_e_a_cadeia_inteira_sai_das_fases()
    {
        var plan = Analyze(
            [Item("ABC-1", text: "Sem critérios, mas com descrição suficiente.", links: [Blocks("ABC-2")]), Item("ABC-2", links: [Blocks("ABC-3")]), Item("ABC-3"), Item("ABC-4")], Signals());

        Assert.Equal(["ABC-1", "ABC-2", "ABC-3"], plan.Blocked);
        Assert.Contains(Of(plan, "ABC-2").Blockers, blocker => blocker.Kind == BlockerKinds.DependencyBlocked && blocker.Reason.Contains("ABC-1", StringComparison.Ordinal));
        Assert.Contains(Of(plan, "ABC-3").Blockers, blocker => blocker.Kind == BlockerKinds.DependencyBlocked && blocker.Reason.Contains("ABC-2", StringComparison.Ordinal));
        Assert.Contains(PlanClasses.Dependent, Of(plan, "ABC-2").Also);
        Assert.Equal(["ABC-4"], Assert.Single(plan.Phases).Items);
    }

    [Fact]
    public void Ciclo_de_dependencias_e_reportado_com_as_arestas_e_trava_as_tarefas_dele()
    {
        var plan = Analyze([Item("ABC-1", links: [Blocks("ABC-2")]), Item("ABC-2", links: [Blocks("ABC-1")]), Item("ABC-3")], Signals());

        var cycle = Assert.Single(plan.Cycles);
        Assert.Equal(["ABC-1", "ABC-2"], cycle.Keys);
        Assert.Equal(2, cycle.Evidence.Count);
        Assert.Equal(["ABC-1", "ABC-2"], plan.Blocked);
        Assert.Contains(Of(plan, "ABC-1").Blockers, blocker => blocker.Kind == BlockerKinds.Cycle);
        Assert.Contains(plan.Risks, risk => risk.Kind == RiskKinds.Cycle && risk.Level == RiskLevels.High);
        Assert.Equal(["ABC-3"], Assert.Single(plan.Phases).Items);
    }

    [Fact]
    public void Subtarefa_vem_antes_do_pai_quando_os_dois_estao_na_selecao()
    {
        var plan = Analyze([Item("ABC-1", subtasks: ["ABC-2"]), Item("ABC-2", parent: "ABC-1")], Signals());

        var edge = Assert.Single(plan.Edges);
        Assert.Equal(("ABC-2", "ABC-1", EdgeKinds.Parent), (edge.From, edge.To, edge.Kind));
        Assert.Equal(["ABC-2", "ABC-1"], plan.Phases.SelectMany(phase => phase.Items));
        Assert.Equal(2, plan.Phases.Count);
    }

    [Fact]
    public void Texto_que_diz_depender_de_outra_tarefa_da_selecao_vira_dependencia_por_palpite_e_mencao_solta_so_relaciona()
    {
        var plan = Analyze(
            [Item("ABC-1"), Item("ABC-2", text: Criteria + "\nEsta tarefa depende de ABC-1 para ter a tabela pronta."), Item("ABC-3", text: Criteria + "\nSegue o mesmo padrão visto em ABC-1.")],
            Signals());

        var dependency = Assert.Single(plan.Edges, edge => edge.Kind == EdgeKinds.Dependency);
        Assert.Equal(("ABC-1", "ABC-2"), (dependency.From, dependency.To));
        Assert.Equal(EvidenceBasis.Inferred, dependency.Evidence[0].Basis);
        var mention = Assert.Single(plan.Edges, edge => edge.Kind == EdgeKinds.Related);
        Assert.Equal(("ABC-1", "ABC-3"), (mention.From, mention.To));
        Assert.Equal(PlanClasses.Related, Of(plan, "ABC-3").Classification);
    }

    [Fact]
    public void Mesmo_componente_no_tracker_relaciona_e_poe_em_sequencia_por_cautela()
    {
        var plan = Analyze([Item("ABC-1", components: ["Checkout"]), Item("ABC-2", components: ["Checkout"])],
            Signals(true, true, ("ABC-1", Files("src/A.cs")), ("ABC-2", Files("src/B.cs"))));

        Assert.All(plan.Items, item => Assert.Equal(PlanClasses.Related, item.Classification));
        Assert.Equal(EvidenceBasis.Declared, Assert.Single(plan.Edges).Evidence[0].Basis);
        Assert.All(plan.Schedule.Steps, step => Assert.Equal(StepModes.Sequence, step.Mode));
        Assert.Contains("relação com", plan.Schedule.Steps[0].Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Migracao_nas_duas_tarefas_e_contrato_publico_viram_risco_e_conflito_por_palpite()
    {
        var plan = Analyze(
            [Item("ABC-1", text: Criteria + "\nAdicionar a coluna com uma migração de banco."), Item("ABC-2", text: Criteria + "\nOutra migration para o índice. Também muda o contrato público da API.")],
            Signals(true, true, ("ABC-1", Files("db/migrations/a.sql")), ("ABC-2", Files("api/b.cs"))));

        Assert.All(plan.Items, item => Assert.Equal(PlanClasses.Conflicting, item.Classification));
        Assert.Equal(EdgeKinds.SharedContract, Assert.Single(plan.Edges).Kind);
        Assert.Contains(Of(plan, "ABC-1").Risks, risk => risk.Kind == RiskKinds.Migration);
        Assert.Contains(Of(plan, "ABC-2").Risks, risk => risk.Kind == RiskKinds.PublicContract);
        Assert.All(plan.Schedule.Steps, step => Assert.Equal(StepModes.Sequence, step.Mode));
    }

    [Fact]
    public void Sem_isolamento_por_worktree_nada_anda_em_paralelo()
    {
        var plan = Analyze([Item("ABC-1"), Item("ABC-2")], Signals(false, true, ("ABC-1", Files("src/A.cs")), ("ABC-2", Files("web/B.ts"))));

        Assert.Equal(2, plan.Schedule.Steps.Count);
        Assert.All(plan.Schedule.Steps, step => Assert.Contains("Sem repositório git", step.Reason, StringComparison.Ordinal));
        Assert.All(plan.Items, item => Assert.False(item.Parallel.Allowed));
        Assert.Contains(plan.Limitations, limit => limit.Contains("Sem worktree por tarefa", StringComparison.Ordinal));
    }

    [Fact]
    public void Limite_de_simultaneas_e_respeitado_e_o_motivo_da_sobra_e_o_limite()
    {
        var signals = Signals(true, true, ("ABC-1", Files("a/x.cs")), ("ABC-2", Files("b/y.cs")), ("ABC-3", Files("c/z.cs")));
        var plan = Analyze([Item("ABC-1"), Item("ABC-2"), Item("ABC-3")], signals, maxParallel: 2);

        Assert.Equal([2, 1], plan.Schedule.Steps.Select(step => step.Items.Count));
        Assert.Contains("limite de 2", plan.Schedule.Steps[1].Reason, StringComparison.Ordinal);

        var one = Analyze([Item("ABC-1"), Item("ABC-2")], Signals(true, true, ("ABC-1", Files("a/x.cs")), ("ABC-2", Files("b/y.cs"))), maxParallel: 1);
        Assert.All(one.Schedule.Steps, step => Assert.Equal(StepModes.Sequence, step.Mode));
        Assert.Contains("limite de simultâneas configurado é 1", one.Schedule.Steps[0].Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Tarefa_sem_nenhum_arquivo_identificado_nunca_e_posta_em_paralelo_porque_a_ausencia_de_conflito_nao_esta_provada()
    {
        var plan = Analyze([Item("ABC-1"), Item("ABC-2")], Signals(true, false, ("ABC-1", Files("a/x.cs"))));

        Assert.All(plan.Schedule.Steps, step => Assert.Equal(StepModes.Sequence, step.Mode));
        Assert.Contains("nenhum arquivo identificado", Of(plan, "ABC-2").Parallel.Reason, StringComparison.Ordinal);
        Assert.Contains(Of(plan, "ABC-2").Risks, risk => risk.Kind == RiskKinds.NoCodeSignal);
        Assert.Contains("não está provada", Of(plan, "ABC-2").Reason + string.Join(' ', plan.Limitations), StringComparison.Ordinal);
    }

    [Fact]
    public void Prioridade_e_chave_decidem_a_ordem_dentro_da_fase()
    {
        var plan = Analyze([Item("ABC-1", priority: "Low"), Item("ABC-2", priority: "Highest"), Item("ABC-3", priority: "High")],
            Signals(false, true), maxParallel: 2);

        Assert.Equal(["ABC-2", "ABC-3", "ABC-1"], plan.Schedule.Steps.SelectMany(step => step.Items));
    }

    [Fact]
    public void Ausencia_de_indice_fica_dita_no_plano_e_o_calculo_segue_com_o_que_o_texto_cita()
    {
        var signals = new PlanCodeSignals(false, new PlanIsolation(true, "git"),
            new Dictionary<string, ItemCodeSignals> { ["ABC-1"] = Files("src/A.cs") }, ["O índice do projeto ainda não foi montado: sem ele não há arquivos prováveis nem mapa."]);
        var plan = Analyze([Item("ABC-1")], signals);

        Assert.False(plan.Code.Indexed);
        Assert.Contains(plan.Code.Limitations, limit => limit.Contains("índice", StringComparison.Ordinal));
        Assert.Contains(plan.Limitations, limit => limit.Contains("índice do projeto ainda não foi montado", StringComparison.Ordinal));
        Assert.Equal(PlanClasses.Independent, Of(plan, "ABC-1").Classification);
        Assert.Empty(Of(plan, "ABC-1").Files.Probable);
    }

    [Fact]
    public void Item_ja_concluido_no_tracker_fica_fora_das_fases_e_nao_bloqueia_quem_depende_dele()
    {
        var plan = Analyze([Item("ABC-1", status: "Done", category: StatusCategories.Done, links: [Blocks("ABC-2")]), Item("ABC-2")], Signals());

        Assert.Equal(["ABC-1"], plan.Done);
        Assert.Empty(Of(plan, "ABC-2").Blockers);
        Assert.Equal(PlanClasses.Independent, Of(plan, "ABC-2").Classification);
        Assert.Equal(["ABC-2"], Assert.Single(plan.Phases).Items);
        Assert.Contains(Of(plan, "ABC-1").Risks, risk => risk.Kind == RiskKinds.AlreadyDone);
    }

    [Fact]
    public void Sem_historico_suficiente_o_esforco_nao_e_estimado_e_o_motivo_vem_dito()
    {
        var none = Analyze([Item("ABC-1")], Signals());
        Assert.Equal(EstimateStatus.NotEstimated, Of(none, "ABC-1").Estimate.Status);
        Assert.Contains("Nenhum histórico", Of(none, "ABC-1").Estimate.Reason, StringComparison.Ordinal);
        Assert.Null(Of(none, "ABC-1").Estimate.Hours);
        Assert.Equal(EstimateStatus.NotEstimated, none.Estimate.Status);

        var few = Analyze([Item("ABC-1")], Signals(), history: [.. Enumerable.Range(1, 4).Select(n => new EffortSample("Task", n))]);
        Assert.Equal(EstimateStatus.NotEstimated, Of(few, "ABC-1").Estimate.Status);
        Assert.Contains("4 tarefa(s)", Of(few, "ABC-1").Estimate.Reason, StringComparison.Ordinal);
        Assert.Equal(4, Of(few, "ABC-1").Estimate.Samples);
    }

    [Fact]
    public void Com_historico_do_mesmo_tipo_a_estimativa_e_a_mediana_com_quartis_e_o_total_soma()
    {
        var history = new[] { 2.0, 4, 6, 8, 10 }.Select(hours => new EffortSample("Task", hours)).Append(new EffortSample("Bug", 100)).ToList();
        var plan = Analyze([Item("ABC-1"), Item("ABC-2", type: "Bug")], Signals(), history: history);

        var estimate = Of(plan, "ABC-1").Estimate;
        Assert.Equal(EstimateStatus.Estimated, estimate.Status);
        Assert.Equal(6.0, estimate.Hours);
        Assert.Equal(4.0, estimate.Low);
        Assert.Equal(8.0, estimate.High);
        Assert.Equal(5, estimate.Samples);
        Assert.Contains("tarefas concluídas do tipo", estimate.Reason, StringComparison.Ordinal);
        // Um tipo com uma só amostra não herda o de outro: e com uma tarefa sem estimativa o total não é calculado.
        Assert.Equal(EstimateStatus.NotEstimated, Of(plan, "ABC-2").Estimate.Status);
        Assert.Equal(EstimateStatus.NotEstimated, plan.Estimate.Status);
        Assert.Contains("1 de 2", plan.Estimate.Reason, StringComparison.Ordinal);

        var allKnown = Analyze([Item("ABC-1"), Item("ABC-3")], Signals(), history: history);
        Assert.Equal(EstimateStatus.Estimated, allKnown.Estimate.Status);
        Assert.Equal(12.0, allKnown.Estimate.Hours);
    }

    [Fact]
    public void O_mesmo_conteudo_sai_em_qualquer_ordem_de_entrada_e_o_hash_acompanha()
    {
        var items = new[] { Item("ABC-2", links: [BlockedBy("ABC-1")]), Item("ABC-1"), Item("ABC-3") };
        var signals = Signals(true, true, ("ABC-1", Files("a/x.cs")), ("ABC-3", Files("c/z.cs")));

        var first = Analyze(items, signals);
        var second = Analyze([.. Enumerable.Reverse(items)], signals);

        Assert.Equal(PlanHash.Of(first), PlanHash.Of(second));
        Assert.NotEqual(PlanHash.Of(first), PlanHash.Of(Analyze([.. items, Item("ABC-4")], signals)));
    }

    [Fact]
    public void Chave_de_item_citada_no_texto_so_conta_inteira()
    {
        // ABC-1 não é "ABC-10": a menção ao 10 não liga o item ao 1.
        var plan = Analyze([Item("ABC-1"), Item("ABC-2", text: Criteria + "\nDepende de ABC-10, fora da seleção.")], Signals());

        Assert.Empty(plan.Edges);
        Assert.Contains(Of(plan, "ABC-2").Risks, risk => risk.Kind == RiskKinds.DependencyMention && risk.Detail.Contains("ABC-10", StringComparison.Ordinal));
    }
}
