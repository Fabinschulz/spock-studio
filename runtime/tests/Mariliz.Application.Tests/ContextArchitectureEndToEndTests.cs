using System.Diagnostics;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;

namespace Mariliz.Application.Tests;

// 6.5 de ponta a ponta, com o Python de verdade: o índice é montado pelo motor e a intenção architecture lê o grafo dele pelo mesmo caminho da análise de arquitetura.
public sealed class ContextArchitectureEndToEndTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    private readonly ITestOutputHelper _output;
    private readonly TempProject _project = new();
    private readonly LoopbackAiRuntime _runtime = new();
    private readonly LocalEngine _engine;
    private readonly string _projectId;

    public ContextArchitectureEndToEndTests(ITestOutputHelper output)
    {
        _output = output;
        _engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        Csproj("Svc.Domain/Svc.Domain.csproj");
        Csproj("Svc.Application/Svc.Application.csproj", "<ProjectReference Include=\"..\\Svc.Domain\\Svc.Domain.csproj\" />");
        Csproj("Svc.Infrastructure/Svc.Infrastructure.csproj", "<ProjectReference Include=\"..\\Svc.Application\\Svc.Application.csproj\" />");
        _project.Write("Svc.Domain/Pedido.cs", "using Svc.Application;\n\nnamespace Svc.Domain;\n\npublic class Pedido\n{\n    public PedidoServico Servico { get; set; } = new();\n}\n");
        _project.Write("Svc.Application/PedidoServico.cs", "using Svc.Domain;\n\nnamespace Svc.Application;\n\npublic class PedidoServico\n{\n    public Pedido? Atual { get; set; }\n}\n");
        _project.Write("Svc.Infrastructure/PedidoRepo.cs", "using Svc.Application;\n\nnamespace Svc.Infrastructure;\n\npublic class PedidoRepo\n{\n    public PedidoServico? Servico { get; set; }\n}\n");
        _project.Git("init", "-b", "main");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
        _projectId = _engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
    }

    public void Dispose()
    {
        _runtime.ShutdownAsync().GetAwaiter().GetResult();
        _project.Dispose();
    }

    private void Csproj(string path, string items = "") => _project.Write(path, $"<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup>{items}</ItemGroup></Project>");

    private Task Index() => new KnowledgeRefreshService(_engine.Workspace, new KnowledgeFeed(_engine.Files), _runtime, _runtime, new FileKnowledgeRefreshStore(_project.DataDir),
        _project.DataDir, new FakeClock { UtcNow = Now }).RefreshAsync(_projectId, CancellationToken.None);

    private ContextEngine Engine() => new(_engine.Workspace, new HarnessStatusService(_engine.Workspace, _engine.Files, new FakeClock { UtcNow = Now }),
        new FileTechnologyProfileStore(_project.DataDir), new TiktokenTokenizers(), new FakeClock { UtcNow = Now },
        sources: new ContextSources(Map: new ProjectStructureMap(_runtime, _project.DataDir), Files: _engine.Files), index: new FileKnowledgeRefreshStore(_project.DataDir));

    [ToolFact("git")]
    public async Task Sem_indice_o_pacote_diz_o_estado_e_nao_da_erro()
    {
        var package = await Engine().ComposeAsync(_projectId, ContextIntents.Architecture, null, null);

        Assert.Contains(package.Limitations, text => text.Contains("índice do projeto ainda não foi montado", StringComparison.Ordinal));
        Assert.Contains(package.Items, item => item.Section == "identity");
        Assert.DoesNotContain(package.Items, item => item.Section is "map" or "boundaries" or "cycles");
    }

    [ToolFact("git")]
    public async Task Com_o_indice_real_o_pacote_traz_o_ciclo_a_fronteira_com_a_classe_e_os_pontos_cegos_e_mede_o_tamanho_e_o_tempo()
    {
        await Index();
        var engine = Engine();

        var cold = Stopwatch.StartNew();
        var first = await engine.ComposeAsync(_projectId, ContextIntents.Architecture, null, null);
        cold.Stop();
        var warm = Stopwatch.StartNew();
        var second = await engine.ComposeAsync(_projectId, ContextIntents.Architecture, 4001, null);
        warm.Stop();

        _output.WriteLine($"arquitetura com mapa: {first.UsedTokens} tokens de {first.BudgetTokens}, {first.Text.Length} caracteres, {first.Items.Count} itens, " +
                          $"frio {cold.ElapsedMilliseconds} ms, quente {warm.ElapsedMilliseconds} ms");
        Assert.Contains(first.Items, item => item.Section == "map" && item.Text.Contains("3 módulos", StringComparison.Ordinal));
        var cycle = Assert.Single(first.Items, item => item.Section == "cycles");
        Assert.Contains("Svc.Domain", cycle.Text);
        Assert.Contains("Svc.Application", cycle.Text);
        var link = Assert.Single(first.Items, item => item.Section == "boundaries" && item.Ref.StartsWith("Svc.Domain>", StringComparison.Ordinal));
        Assert.Matches("(extracted|inferred) 1", link.Text);
        Assert.Contains("Exemplo: Svc.Domain/Pedido.cs:", link.Text);
        Assert.NotEmpty(first.Items.Where(item => item.Section == "blindspots"));
        Assert.Empty(first.Omitted);
        Assert.InRange(first.UsedTokens, 1, first.BudgetTokens);
        Assert.Equal(first.Items.Count, second.Items.Count);
    }
}
