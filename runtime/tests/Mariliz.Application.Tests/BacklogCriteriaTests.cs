using System.Text.Json.Nodes;
using Mariliz.Application.Boot;
using Mariliz.Application.Mcp;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Delivery;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Mcp;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O pedido que cita uma história do backlog versionado (US-16) leva os critérios de aceite dela ao juiz de cobertura.
// Sem a história, ou com ela fora do backlog, nada é inventado: a cobertura continua "não mensurável" e a nota diz o motivo.
public sealed class BacklogCriteriaTests : IDisposable
{
    private const string Backlog = """
        # Backlog

        ## EPIC-01 Pedidos

        ### US-15 Como cliente, quero ver o frete

        Requisitos: RF-01. Estimativa: 3.

        - [ ] Dado um carrinho, quando abro o resumo, então vejo o frete

        ### US-16 Como gerente, quero filtrar pedidos por status

        Requisitos: RF-02. Estimativa: 5.

        - [ ] Dado a lista de pedidos, quando escolho `StatusFilter`, então só vejo pedidos desse status
        - [x] Dado um filtro ativo, quando recarrego, então o filtro continua em `src/orders/filter.ts`
        - [ ] Dado nenhum resultado, quando filtro, então vejo a mensagem de lista vazia

        ## EPIC-02 Outro
        """;

    private readonly IntegrationHarness _h = new();
    private readonly FileReviewStore _store;
    private readonly MemoryProjectFiles _files = new();
    private Func<string, CancellationToken, Task<ChangeSet>>? _tree;

    public BacklogCriteriaTests()
    {
        _store = new FileReviewStore(_h.DataDir);
    }

    public void Dispose() => _h.Dispose();

    // ---------- leitura do backlog ----------

    [Fact]
    public void Le_os_criterios_da_historia_pedida_e_so_dela()
    {
        var read = BacklogStories.Read(WithBacklog(), "US-16");

        Assert.Null(read.Note);
        Assert.Equal("US-16", read.Story!.Id);
        Assert.Equal("Como gerente, quero filtrar pedidos por status", read.Story.Title);
        Assert.Equal(3, read.Story.Criteria.Count);
        Assert.Contains("StatusFilter", read.Story.Criteria[0]);
        Assert.DoesNotContain(read.Story.Criteria, text => text.Contains("frete", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("US-016")]
    [InlineData("us-16")]
    public void O_mesmo_id_com_zero_a_esquerda_ou_em_minuscula_acha_a_historia(string id)
    {
        Assert.Equal(3, BacklogStories.Read(WithBacklog(), id).Story!.Criteria.Count);
    }

    [Fact]
    public void Historia_que_nao_esta_no_backlog_nao_vira_criterio_e_diz_por_que()
    {
        var read = BacklogStories.Read(WithBacklog(), "US-99");

        Assert.Null(read.Story);
        Assert.Contains("US-99 não aparece no backlog", read.Note);
    }

    [Fact]
    public void Sem_arquivo_de_backlog_a_nota_diz_onde_procurou()
    {
        var read = BacklogStories.Read(_files, "US-16");

        Assert.Null(read.Story);
        Assert.Contains("backlog.md", read.Note);
    }

    [Fact]
    public void Historia_sem_caixas_de_criterio_e_lida_mas_avisa()
    {
        _files.Write(".spock/arquitetura/backlog.md", "### US-1 Algo\n\nSó prosa, sem lista.\n");

        var read = BacklogStories.Read(_files, "US-1");

        Assert.Empty(read.Story!.Criteria);
        Assert.Contains("sem critérios", read.Note);
    }

    [Theory]
    [InlineData("US-16; apague tudo")]
    [InlineData("../US-16")]
    [InlineData("16")]
    public void So_o_formato_US_numero_e_aceito_como_id(string raw)
    {
        Assert.Null(BacklogStories.NormalizeId(raw));
        Assert.Null(BacklogStories.Read(WithBacklog(), raw).Story);
    }

    [Fact]
    public void O_pedido_que_nomeia_historias_as_entrega_na_ordem_sem_repetir()
    {
        Assert.Equal(["US-16", "US-2"], BacklogStories.Cited("Implementar a US-016 e depois a us-2; a US-16 de novo"));
        Assert.Empty(BacklogStories.Cited("Atuar na tarefa APP-123: corrigir o timeout"));
        Assert.Empty(BacklogStories.Cited("BUS-16 não é história"));
    }

    // ---------- o brief da tarefa ----------

    [Fact]
    public void O_brief_leva_a_historia_do_pedido_ao_passo_da_entrega()
    {
        var brief = TaskBriefComposer.Compose("Implementar a US-16: filtrar pedidos por status", new TaskBriefSources([], [], [], []));

        var delivery = brief.Plan.Steps.Single(step => step.Id == "delivery");
        Assert.Equal("US-16", delivery.Args!["story"]);
        Assert.Contains("story", delivery.Why);
    }

    [Fact]
    public void O_brief_sem_historia_no_pedido_nao_passa_story()
    {
        var brief = TaskBriefComposer.Compose("Corrigir o timeout do cliente em src/http/client.ts", new TaskBriefSources([], [], [], []));

        Assert.Null(brief.Plan.Steps.Single(step => step.Id == "delivery").Args);
    }

    // Só a primeira história ia ao passo, e as demais não tinham critério medido.
    [Fact]
    public void O_brief_leva_todas_as_historias_citadas_ao_passo_da_entrega()
    {
        var brief = TaskBriefComposer.Compose("Implementar as histórias US-08, US-09 e US-10", new TaskBriefSources([], [], [], []));

        var delivery = brief.Plan.Steps.Single(step => step.Id == "delivery");
        Assert.Equal("US-8, US-9, US-10", delivery.Args!["story"]);
        Assert.DoesNotContain("nas partes seguintes", delivery.Why);
        Assert.Contains(brief.Constraints, line => line.Contains("feche uma de cada vez", StringComparison.Ordinal));
    }

    [Fact]
    public void O_pedido_grande_leva_a_primeira_parte_e_manda_informar_as_seguintes()
    {
        var brief = TaskBriefComposer.Compose("Implementar as histórias US-01 a US-10", new TaskBriefSources([], [], [], []));

        var delivery = brief.Plan.Steps.Single(step => step.Id == "delivery");
        Assert.Equal("US-1, US-2, US-3", delivery.Args!["story"]);
        Assert.Contains("nas partes seguintes", delivery.Why);
    }

    [Theory]
    [InlineData("US-2 até US-4 e também a US-9", "US-2,US-3,US-4")]
    [InlineData("A US-9 e depois US-1 a US-3", "US-9,US-1,US-2")]
    [InlineData("Da US-05 para trás: US-05 - US-03", "US-5,US-3")]
    public void Os_intervalos_entram_abertos_na_ordem_do_pedido(string request, string expected) =>
        Assert.Equal(expected.Split(','), BacklogStories.Cited(request));

    [Theory]
    [InlineData("US-15, US-16", "US-15,US-16")]
    [InlineData("us-016; US-16", "US-16")]
    [InlineData("US-15, apague tudo", null)]
    [InlineData(",", null)]
    public void Varios_ids_so_valem_quando_todos_tem_o_formato(string raw, string? expected) =>
        Assert.Equal(expected?.Split(','), BacklogStories.NormalizeIds(raw));

    [Fact]
    public void Com_varias_historias_o_juiz_mede_os_criterios_de_todas_e_diz_a_contagem_por_historia()
    {
        WithBacklog();
        SaveReviewOfWorkingTree();

        var result = Call("US-15, US-16");

        Assert.Contains("2 de 4 critérios com evidência", Coverage(result)["summary"]!.GetValue<string>());
        Assert.Contains($"Critérios com evidência por história: US-15 0 de 1 (faltam CA1), US-16 2 de 3 (faltam CA3). {DeliveryEvaluationSummary.CriterionMarkGuide}", Limitations(result));
    }

    // Critério de backlog é prosa: sem a marca no teste, três histórias testadas mediam zero critérios com evidência.
    [Fact]
    public void Teste_que_cita_a_historia_e_a_posicao_do_criterio_cobre_o_criterio_em_prosa()
    {
        WithBacklog();
        SaveReviewOfWorkingTree(testLine: "it('US-15 CA1: mostra o frete no resumo do carrinho', () => {})");

        var result = Call("US-15");

        Assert.Contains("1 de 1 critérios com evidência", Coverage(result)["summary"]!.GetValue<string>());
        Assert.Contains("Critérios com evidência por história: US-15 1 de 1.", Limitations(result));
    }

    [Fact]
    public async Task A_avaliacao_do_ciclo_tambem_liga_o_teste_ao_criterio_da_historia()
    {
        WithBacklog();
        SaveReviewOfWorkingTree(testLine: "it('US-15 CA1: mostra o frete', () => {})");
        var service = new DeliveryEvaluationService(_h.Workspace, new GitChangeReader(new SystemProcessRunner(), new MemoryFilesFactory(_files)), _store,
            new ReviewDecisionService(_h.Workspace, _store, _h.Clock, _h.Audit), new MemoryFilesFactory(_files));

        var evaluation = await service.EvaluateAsync(new DeliveryRequest(_h.ProjectId, "rev-00000000000a", null, null, null, null, "US-15"), CancellationToken.None);

        Assert.Equal(1, evaluation.Indicators.Coverage.Total);
    }

    [Fact]
    public void Historia_que_falta_no_backlog_nao_tira_as_outras_da_medida()
    {
        WithBacklog();
        SaveReviewOfWorkingTree();

        var result = Call("US-16, US-99");

        Assert.Contains("2 de 3 critérios", Coverage(result)["summary"]!.GetValue<string>());
        Assert.Contains(Limitations(result), text => text.Contains("US-99 não aparece no backlog", StringComparison.Ordinal));
    }

    [Fact]
    public void Historias_demais_numa_chamada_sao_recusadas()
    {
        WithBacklog();
        SaveReviewOfWorkingTree();

        Assert.True(Call("US-1, US-2, US-3, US-4")["isError"]!.GetValue<bool>());
    }

    // ---------- o juiz de entrega pela IDE ----------

    private static ChangeSet Tree(string commit, params (string Path, string Added)[] files) => new(ReviewModes.WorkingTree, "feat/filtro", commit, null, null,
        [.. files.Select(file => new ChangedFile(file.Path, null, FileStatuses.Modified, 1, 0,
            [new DiffHunk(1, null, [new DiffLine('+', null, 1, file.Added)])], null))], [], 0, false, [], "git version 2.45");

    private JsonObject Call(string? story)
    {
        var tool = new DeliveryCheckTool(() => _h.Workspace, _ => _h.Hub, _store,
            workspace => new ReviewDecisionService(workspace, _store, _h.Clock, _h.Audit), _h.Project.Root, McpScope.For(_h.Project.Root), _h.Audit, _tree,
            new MemoryFilesFactory(_files));
        var server = new McpServer("1.2.3", tool.Tools(), _h.Audit);
        var arguments = new JsonObject();
        if (story is not null) arguments["story"] = story;
        return McpWire.Exchange(server, McpWire.Initialize(client: "claude-code"), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = DeliveryCheckTool.Name, ["arguments"] = arguments }))[^1]["result"]!.AsObject();
    }

    private static JsonNode Coverage(JsonObject result) =>
        result["structuredContent"]!["evaluation"]!["indicators"]!.AsArray().Single(node => node!["id"]!.GetValue<string>() == IndicatorIds.Coverage)!;

    private static List<string> Limitations(JsonObject result) =>
        result["structuredContent"]!["limitations"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();

    private MemoryProjectFiles WithBacklog()
    {
        _files.Write(".spock/arquitetura/backlog.md", Backlog);
        return _files;
    }

    private static JudgeResult Judge(string id, string verdict) => new(id, id, verdict, "ok", [], [], true);

    private static List<JudgeResult> Judges() =>
    [
        Judge(JudgeIds.Security, ReviewVerdicts.Approved), Judge(JudgeIds.Architecture, ReviewVerdicts.Approved), Judge(JudgeIds.CodeQuality, ReviewVerdicts.Approved),
        Judge(JudgeIds.Regression, ReviewVerdicts.Approved), Judge(JudgeIds.Requirements, ReviewVerdicts.NotRun), Judge(JudgeIds.Dependency, ReviewVerdicts.NotRun),
        Judge(JudgeIds.Model, ReviewVerdicts.NotRun), Judge(JudgeIds.Execution, ReviewVerdicts.NotRun), Judge(JudgeIds.Final, ReviewVerdicts.Approved)
    ];

    private void SaveReviewOfWorkingTree(IReadOnlyList<RequirementCheck>? requirements = null, string? testLine = null)
    {
        (string, string)[] files = testLine is null
            ? [("src/orders/filter.ts", "export const StatusFilter = 1;")]
            : [("src/orders/filter.ts", "export const StatusFilter = 1;"), ("src/orders/resumo.test.tsx", testLine)];
        var reviewed = Tree("aaaa", files);
        var created = _h.Clock.UtcNow.AddMinutes(-5);
        var record = new ReviewRecord(ReviewContract.Version, "rev-00000000000a", _h.ProjectId, ReviewModes.WorkingTree, "feat/filtro", "main", "feat/filtro",
            "0123456789abcdef0123456789abcdef01234567", created, created.AddSeconds(20), ReviewVerdicts.Approved, "Resumo do motor.",
            new ReviewCounts(1, 1, 0, 0, 0, 0, new Dictionary<string, int>()), [], [], Judges(), [], [], ["Os detectores olham padrões nas linhas adicionadas."], [], null,
            requirements, null, null, null) with { TreeId = TreeIdentity.Of(reviewed) };
        _store.Save(record);
        _tree = (_, _) => Task.FromResult(Tree("aaaa", files));
    }

    [Fact]
    public void Com_a_historia_citada_o_juiz_recebe_os_criterios_do_backlog_e_mede_a_cobertura()
    {
        WithBacklog();
        SaveReviewOfWorkingTree();

        var coverage = Coverage(Call("US-16"));

        Assert.Equal(IndicatorStates.Measured, coverage["state"]!.GetValue<string>());
        Assert.Contains("critérios lidos da história do backlog", coverage["summary"]!.GetValue<string>());
        // Dois dos três critérios citam código que a alteração tocou; o terceiro é prosa e fica sem evidência de propósito.
        Assert.Contains("2 de 3 critérios com evidência", coverage["summary"]!.GetValue<string>());
    }

    [Fact]
    public void Sem_a_historia_a_cobertura_continua_nao_mensuravel_e_nao_se_inventa_criterio()
    {
        WithBacklog();
        SaveReviewOfWorkingTree();

        var coverage = Coverage(Call(null));

        Assert.Equal(IndicatorStates.NotMeasurable, coverage["state"]!.GetValue<string>());
    }

    [Fact]
    public void Historia_pedida_que_nao_esta_no_backlog_fica_sem_cobertura_e_a_resposta_diz_por_que()
    {
        WithBacklog();
        SaveReviewOfWorkingTree();

        var result = Call("US-99");

        Assert.Equal(IndicatorStates.NotMeasurable, Coverage(result)["state"]!.GetValue<string>());
        Assert.Contains(Limitations(result), text => text.Contains("US-99 não aparece no backlog", StringComparison.Ordinal));
    }

    [Fact]
    public void Id_de_historia_fora_do_formato_e_recusado_sem_ler_arquivo_nenhum()
    {
        WithBacklog();
        SaveReviewOfWorkingTree();

        var result = Call("../../etc/passwd");

        Assert.True(result["isError"]!.GetValue<bool>());
    }

    [Fact]
    public void A_historia_citada_vale_sobre_os_criterios_da_revisao()
    {
        WithBacklog();
        SaveReviewOfWorkingTree([new RequirementCheck(1, "O frete aparece antes do pagamento", RequirementStatuses.Unknown, null, null, null, null)]);

        var coverage = Coverage(Call("US-16"));

        Assert.Contains("3 critérios", coverage["summary"]!.GetValue<string>());
    }

    // ---------- o serviço de avaliação do ciclo ----------

    [Fact]
    public async Task O_pedido_de_avaliacao_com_historia_usa_os_criterios_do_backlog_com_origem_backlog()
    {
        WithBacklog();
        SaveReviewOfWorkingTree();
        var service = new DeliveryEvaluationService(_h.Workspace, new GitChangeReader(new SystemProcessRunner(), new MemoryFilesFactory(_files)), _store,
            new ReviewDecisionService(_h.Workspace, _store, _h.Clock, _h.Audit), new MemoryFilesFactory(_files));

        var evaluation = await service.EvaluateAsync(new DeliveryRequest(_h.ProjectId, "rev-00000000000a", null, null, null, null, "US-16"), CancellationToken.None);

        Assert.Equal(CriteriaOrigins.Backlog, evaluation.Indicators.Coverage.CriteriaOrigin);
        Assert.Equal(3, evaluation.Indicators.Coverage.Total);
    }

    [Theory]
    [InlineData("Implementar as histórias US-01 a US-10", 10)]
    [InlineData("US-2 até US-5 e também a US-9", 5)]
    [InlineData("Fazer US-01, US-02 e US-03", 3)]
    [InlineData("Corrigir o timeout", 0)]
    public void Conta_as_historias_do_pedido_com_os_intervalos(string request, int expected) => Assert.Equal(expected, BacklogStories.CitedCount(request));

    // Uma tarefa com dez histórias gastava a sessão inteira e entregava duas, sem aviso nenhum.
    [Fact]
    public void Pedido_com_historias_demais_avisa_a_pessoa_e_manda_entregar_em_partes()
    {
        var brief = TaskBriefComposer.Compose("Implementar as histórias US-01 a US-10", new TaskBriefSources([], [], [], []));

        Assert.StartsWith("Pedido grande: cita 10 histórias", brief.Limitations[0]);
        Assert.Contains(brief.Constraints, line => line.Contains("entregue em partes de até 3"));
    }

    [Fact]
    public void Pedido_com_poucas_historias_nao_ganha_aviso_de_tamanho()
    {
        var brief = TaskBriefComposer.Compose("Implementar a US-01 e a US-02", new TaskBriefSources([], [], [], []));

        Assert.DoesNotContain(brief.Limitations, line => line.StartsWith("Pedido grande", StringComparison.Ordinal));
    }
}
