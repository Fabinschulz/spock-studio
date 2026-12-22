using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// EP-4 com o git, o Python e o índice de verdade: a evidência do recorte vem do índice, quem usa o arquivo e os testes vêm do mapa estrutural,
// e a entrega fica registrada com a execução e a tarefa. Os dois lados do mapa (índice e dependentes) saem do mesmo índice da pasta de dados.
public class TaskContextEndToEndTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
    private const string Frete = "namespace Loja.Frete;\n\npublic class CalculadoraDeFrete\n{\n    // Calcula o valor do frete por região de entrega.\n    public int Valor(int peso) => peso * 2;\n}\n";
    private const string Pedido = "using Loja.Frete;\n\nnamespace Loja.Pedidos;\n\npublic class FechamentoDoPedido\n{\n    public int Total(int peso) => new CalculadoraDeFrete().Valor(peso) + 1;\n}\n";
    private const string Teste = "using Loja.Frete;\n\nnamespace Loja.Tests;\n\npublic class FreteTests\n{\n    public void Calcula() { new CalculadoraDeFrete().Valor(3); }\n}\n";

    private const string Relatorio = "using Loja.Pedidos;\n\nnamespace Loja.Relatorios;\n\npublic class RelatorioDeVendas\n{\n    public int Soma(int peso) => new FechamentoDoPedido().Total(peso);\n}\n";
    private const string TesteDoPedido = "using Loja.Pedidos;\n\nnamespace Loja.Tests;\n\npublic class FechamentoTests\n{\n    public void Fecha() { new FechamentoDoPedido().Total(3); }\n}\n";

    private sealed class Setup : IDisposable
    {
        public TempProject Project { get; } = new();
        public LoopbackAiRuntime Runtime { get; } = new();
        public LocalEngine Engine { get; }
        public string ProjectId { get; }
        public FileContextDeliveryStore Deliveries { get; }
        public TaskContextService Service { get; }
        public ContextEngine Context { get; }

        public Setup()
        {
            Engine = LocalEngine.Create(Project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
            Project.Write("src/Loja/Frete/CalculadoraDeFrete.cs", Frete);
            Project.Write("src/Loja/Pedidos/FechamentoDoPedido.cs", Pedido);
            Project.Write("tests/Loja.Tests/FreteTests.cs", Teste);
            Project.Write("src/Loja/Relatorios/RelatorioDeVendas.cs", Relatorio);
            Project.Write("tests/Loja.Tests/FechamentoTests.cs", TesteDoPedido);
            Project.Git("init", "-q", "-b", "main");
            Project.Git("config", "core.autocrlf", "false");
            Project.Git("add", "-A");
            Project.Git("-c", "user.name=Fulano", "-c", "user.email=fulano@example.com", "-c", "commit.gpgsign=false", "commit", "-q", "-m", "inicio");
            ProjectId = Engine.Workspace.Authorize(Project.Root).Project!.ProjectId;

            var clock = new FakeClock { UtcNow = Now };
            var store = new FileKnowledgeRefreshStore(Project.DataDir);
            new KnowledgeRefreshService(Engine.Workspace, new KnowledgeFeed(Engine.Files), Runtime, Runtime, store, Project.DataDir, clock)
                .RefreshAsync(ProjectId, CancellationToken.None).GetAwaiter().GetResult();

            var search = new ProjectIndexSearch(Engine.Files, new FileDecisionStore(Project.DataDir), Runtime, Project.DataDir);
            Deliveries = new FileContextDeliveryStore(Project.DataDir);
            Context = new ContextEngine(Engine.Workspace, new HarnessStatusService(Engine.Workspace, Engine.Files, clock), new FileTechnologyProfileStore(Project.DataDir),
                new TiktokenTokenizers(), clock, sources: new ContextSources(Search: search, Files: Engine.Files), index: store, deliveries: Deliveries);
            Service = new TaskContextService(Engine.Workspace, Context, new ProjectImpact(Engine.Files, Runtime, Project.DataDir, search));
        }

        public void Dispose()
        {
            Runtime.ShutdownAsync().GetAwaiter().GetResult();
            Project.Dispose();
        }
    }

    [ToolFact("git")]
    public async Task O_recorte_traz_a_evidencia_do_indice_quem_usa_o_arquivo_e_os_testes_e_a_entrega_fica_registrada_com_a_execucao()
    {
        using var s = new Setup();

        var context = await s.Service.ComposeAsync(s.ProjectId, "ex-0123456789ab", "APP-123", "Calcular o valor do frete por região de entrega", ContextRole.Implementer,
            CancellationToken.None);

        // A chave não está sincronizada (sem integração), então a busca usa o texto do pedido: o foco segue sendo a chave.
        Assert.Contains(context.Evidence, item => item.Path == "src/Loja/Frete/CalculadoraDeFrete.cs" && item.Line >= 1);
        Assert.Equal("APP-123", context.TaskKey);
        Assert.False(context.TicketFound);
        Assert.True(context.ImpactChecked);
        Assert.Contains(context.Dependents, item => item.Path == "src/Loja/Pedidos/FechamentoDoPedido.cs" && item.Of == "src/Loja/Frete/CalculadoraDeFrete.cs");
        Assert.Contains(context.Tests, item => item.Path == "tests/Loja.Tests/FreteTests.cs");
        Assert.True(context.Evidence.Count <= TaskContextService.MaxEvidence);
        Assert.True(context.UsedTokens <= context.BudgetTokens);
        GoldenFixtures.Check("context-task-context", GoldenFixtures.Normalize(TaskContextService.ToJson(context), s.ProjectId, s.Project.Root));

        var record = Assert.Single(s.Deliveries.List(s.ProjectId));
        Assert.Equal(("ex-0123456789ab", "APP-123", "implementer"), (record.RunId, record.TaskKey, record.Role));
        Assert.Equal((ContextChannels.Handoff, TaskContextService.Client), (record.Destination.Channel, record.Destination.Client));
        Assert.Equal(context.ContextVersion, record.ContextVersion);
    }

    [ToolFact("git")]
    public async Task Sem_a_chave_e_so_com_o_texto_o_recorte_sai_do_pedido_e_o_revisor_nao_leva_a_evidencia()
    {
        using var s = new Setup();

        var implementer = await s.Service.ComposeAsync(s.ProjectId, null, null, "Calcular o valor do frete por região de entrega", ContextRole.Implementer, CancellationToken.None);
        var reviewer = await s.Service.ComposeAsync(s.ProjectId, null, null, "Calcular o valor do frete por região de entrega", ContextRole.Reviewer, CancellationToken.None);

        Assert.NotEmpty(implementer.Evidence);
        Assert.Empty(reviewer.Evidence);
        Assert.Contains(reviewer.Omitted, item => item.Code == OmissionCodes.OutsideRole && item.Section == "evidence");
        Assert.NotEqual(implementer.ContextVersion, reviewer.ContextVersion);
    }

    [ToolFact("git")]
    public async Task O_recorte_segue_dois_saltos_com_distancia_e_forca_e_poe_os_testes_dos_dependentes_na_lista_de_testes_sem_misturar()
    {
        using var s = new Setup();

        var context = await s.Service.ComposeAsync(s.ProjectId, null, "APP-123", "Calcular o valor do frete por região de entrega", ContextRole.Implementer, CancellationToken.None);

        var direct = Assert.Single(context.Dependents, item => item.Path == "src/Loja/Pedidos/FechamentoDoPedido.cs");
        Assert.Equal(1, direct.Distance);
        Assert.Contains(direct.Strength, ImpactStrength.All);
        Assert.All(context.Dependents, item => Assert.Contains(item.Strength, ImpactStrength.All));
        Assert.DoesNotContain(context.Dependents, item => item.Kind == MapKinds.Tests);
        Assert.All(context.Tests, item => Assert.Equal(MapKinds.Tests, item.Kind));
        Assert.Contains(context.Tests, item => item.Path == "tests/Loja.Tests/FreteTests.cs" && item.Of == "src/Loja/Frete/CalculadoraDeFrete.cs");
        Assert.Contains(context.Tests, item => item.Path == "tests/Loja.Tests/FechamentoTests.cs" && item.Of == "src/Loja/Pedidos/FechamentoDoPedido.cs");
        Assert.Equal(TaskImpactReader.Depth, context.ImpactDepth);
    }

    [ToolFact("git")]
    public async Task O_recorte_leva_os_pontos_cegos_o_corte_e_o_stale_em_toda_resposta_e_nunca_um_numero_de_probabilidade()
    {
        using var s = new Setup();

        var context = await s.Service.ComposeAsync(s.ProjectId, null, "APP-123", "Calcular o valor do frete por região de entrega", ContextRole.Implementer, CancellationToken.None);
        var json = TaskContextService.ToJson(context);

        Assert.NotEmpty(context.BlindSpots);
        Assert.True(context.Stale.Checked);
        Assert.Empty(context.Stale.Files);
        Assert.Equal(new TaskImpactCut(0, 0, 0), context.Cut);
        Assert.NotEmpty(json["blindSpots"]!.AsArray());
        Assert.Equal(new[] { "checked", "files" }, json["stale"]!.AsObject().Select(pair => pair.Key).Order());
        Assert.DoesNotContain("probab", json.ToJsonString().Replace("\"probable\"", ""), StringComparison.OrdinalIgnoreCase);
    }

    [ToolFact("git")]
    public async Task Com_o_arquivo_mudado_depois_da_indexacao_o_recorte_diz_qual_e_nao_finge_que_esta_tudo_certo()
    {
        using var s = new Setup();
        s.Project.Write("src/Loja/Relatorios/RelatorioDeVendas.cs", Relatorio.Replace("Total(peso)", "Total(peso + 1)"));

        var context = await s.Service.ComposeAsync(s.ProjectId, null, "APP-123", "Calcular o valor do frete por região de entrega", ContextRole.Implementer, CancellationToken.None);

        Assert.True(context.ImpactChecked);
        Assert.Contains("src/Loja/Relatorios/RelatorioDeVendas.cs", context.Stale.Files);
    }

    [ToolFact("git")]
    public async Task Sem_indice_o_recorte_devolve_o_estado_de_antes_sem_impacto_e_com_o_ponto_cego_no_lugar_do_erro()
    {
        using var s = new Setup();
        var semMapa = new TaskContextService(s.Engine.Workspace, s.Context, impact: null);

        var context = await semMapa.ComposeAsync(s.ProjectId, null, "APP-123", "Calcular o valor do frete por região de entrega", ContextRole.Implementer, CancellationToken.None);

        Assert.False(context.ImpactChecked);
        Assert.Empty(context.Dependents);
        Assert.Empty(context.Tests);
        Assert.Equal(0, context.ImpactDepth);
        var spot = Assert.Single(context.BlindSpots);
        Assert.Equal(BlindSpotKinds.NotIndexed, spot.Kind);
        Assert.False(context.Stale.Checked);
        Assert.Contains(context.Limitations, text => text.Contains("spock_impact"));
    }
}
