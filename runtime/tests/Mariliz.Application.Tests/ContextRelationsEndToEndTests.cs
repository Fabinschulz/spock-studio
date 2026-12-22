using System.Diagnostics;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// 6.6 de ponta a ponta, com o Python de verdade: a seção relations do foco sai da mesma travessia de spock_impact sobre o índice montado pelo motor.
public sealed class ContextRelationsEndToEndTests : IDisposable
{
    private const string Focus = "Svc.Domain/Pedido.cs";
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

    private readonly ITestOutputHelper _output;
    private readonly TempProject _project = new();
    private readonly LoopbackAiRuntime _runtime = new();
    private readonly LocalEngine _engine;
    private readonly string _projectId;

    public ContextRelationsEndToEndTests(ITestOutputHelper output)
    {
        _output = output;
        _engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        _project.Write(Focus, "namespace Svc.Domain;\n\npublic class Pedido\n{\n    public int Total { get; set; }\n}\n");
        _project.Write("Svc.Application/PedidoServico.cs", "using Svc.Domain;\n\nnamespace Svc.Application;\n\npublic class PedidoServico\n{\n    public Pedido? Atual { get; set; }\n}\n");
        _project.Write("Svc.Infrastructure/PedidoRepo.cs", "using Svc.Application;\n\nnamespace Svc.Infrastructure;\n\npublic class PedidoRepo\n{\n    public PedidoServico? Servico { get; set; }\n}\n");
        _project.Write("Svc.Tests/PedidoTests.cs", "using Svc.Domain;\n\nnamespace Svc.Tests;\n\npublic class PedidoTests\n{\n    public void Total() => new Pedido();\n}\n");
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

    private ContextEngine Engine() => new(_engine.Workspace, new HarnessStatusService(_engine.Workspace, _engine.Files, new FakeClock { UtcNow = Now }),
        new FileTechnologyProfileStore(_project.DataDir), new TiktokenTokenizers(), new FakeClock { UtcNow = Now },
        sources: new ContextSources(Search: new ProjectIndexSearch(_engine.Files, new FileDecisionStore(_project.DataDir), _runtime, _project.DataDir),
            Files: _engine.Files, Map: new ProjectStructureMap(_runtime, _project.DataDir)),
        index: new FileKnowledgeRefreshStore(_project.DataDir));

    [ToolFact("git")]
    public async Task Com_o_indice_real_o_foco_traz_quem_depende_em_dois_saltos_os_testes_e_os_pontos_cegos()
    {
        await new KnowledgeRefreshService(_engine.Workspace, new KnowledgeFeed(_engine.Files), _runtime, _runtime, new FileKnowledgeRefreshStore(_project.DataDir),
            _project.DataDir, new FakeClock { UtcNow = Now }).RefreshAsync(_projectId, CancellationToken.None);
        var engine = Engine();

        var cold = Stopwatch.StartNew();
        var file = await engine.ComposeAsync(_projectId, ContextIntents.Development, null, Focus);
        cold.Stop();
        var folder = await engine.ComposeAsync(_projectId, ContextIntents.Investigation, null, "Svc.Domain");

        _output.WriteLine($"relações: {file.UsedTokens} tokens de {file.BudgetTokens}, {file.Text.Length} caracteres, frio {cold.ElapsedMilliseconds} ms");
        _output.WriteLine(file.Text);
        var relations = file.Items.Where(item => item.Section == "relations").Select(item => item.Text).ToList();
        Assert.StartsWith("Impacto do foco (até 2 saltos): 2 arquivos dependem dele e 1 teste a rodar; aqui: 2 e 1.", relations[0]);
        Assert.Contains(relations, text => text.StartsWith("Ponto cego: ", StringComparison.Ordinal));
        Assert.Contains(relations, text => text.StartsWith("Svc.Application/PedidoServico.cs [", StringComparison.Ordinal));
        Assert.Contains(relations, text => text.StartsWith("Svc.Infrastructure/PedidoRepo.cs [", StringComparison.Ordinal) && text.Contains("2 saltos"));
        Assert.Contains(relations, text => text.StartsWith("Svc.Tests/PedidoTests.cs [", StringComparison.Ordinal));
        Assert.DoesNotContain(file.Limitations, text => text.Contains("Sem o resumo de impacto"));
        Assert.StartsWith("Impacto do foco", folder.Items.First(item => item.Section == "relations").Text);
    }
}
