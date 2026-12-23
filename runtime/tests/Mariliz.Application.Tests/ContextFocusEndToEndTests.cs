using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// context.focus pelo protocolo, com o git, o Python e o índice de verdade: o mesmo pedido que a tela faz ao abrir "Perguntar ao Spock".
public class ContextFocusEndToEndTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private const string Frete = "namespace Loja.Frete;\n\npublic class CalculadoraDeFrete\n{\n    // CORPO-DO-ARQUIVO\n    public int Valor(int peso) => peso * 2;\n}\n";
    private const string Pedido = "using Loja.Frete;\n\nnamespace Loja.Pedidos;\n\npublic class FechamentoDoPedido\n{\n    public int Total(int peso) => new CalculadoraDeFrete().Valor(peso) + 1;\n}\n";
    private const string Teste = "using Loja.Pedidos;\n\nnamespace Loja.Tests;\n\npublic class FechamentoTests\n{\n    public void Fecha() { new FechamentoDoPedido().Total(3); }\n}\n";

    private sealed class Setup : IDisposable
    {
        public TempProject Project { get; } = new();
        public LoopbackAiRuntime Runtime { get; } = new();
        public string ProjectId { get; }
        public EngineSession Session { get; }
        public KnowledgeRefreshService Refresh { get; }

        /// <param name="extraUsers">Arquivos a mais que usam a calculadora, com um teste direto dela, para o teto por salto cortar.</param>
        public Setup(int extraUsers = 0)
        {
            var engine = LocalEngine.Create(Project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
            Project.Write("src/Loja/Frete/CalculadoraDeFrete.cs", Frete);
            Project.Write("src/Loja/Pedidos/FechamentoDoPedido.cs", Pedido);
            Project.Write("tests/Loja.Tests/FechamentoTests.cs", Teste);
            for (var number = 0; number < extraUsers; number++)
                Project.Write($"src/Loja/Usos/Uso{number:000}.cs",
                    $"using Loja.Frete;\n\nnamespace Loja.Usos;\n\npublic class Uso{number:000}\n{{\n    public int Valor() => new CalculadoraDeFrete().Valor(1);\n}}\n");
            if (extraUsers > 0)
                Project.Write("tests/Loja.Tests/CalculadoraDeFreteTests.cs",
                    "using Loja.Frete;\n\nnamespace Loja.Tests;\n\npublic class CalculadoraDeFreteTests\n{\n    public void Calcula() { new CalculadoraDeFrete().Valor(3); }\n}\n");
            Project.Git("init", "-q", "-b", "main");
            Project.Git("config", "core.autocrlf", "false");
            Project.Git("add", "-A");
            Project.Git("-c", "user.name=Fulano", "-c", "user.email=fulano@example.com", "-c", "commit.gpgsign=false", "commit", "-q", "-m", "inicio");
            ProjectId = engine.Workspace.Authorize(Project.Root).Project!.ProjectId;

            var clock = new FakeClock { UtcNow = Now };
            var store = new FileKnowledgeRefreshStore(Project.DataDir);
            Refresh = new KnowledgeRefreshService(engine.Workspace, new KnowledgeFeed(engine.Files), Runtime, Runtime, store, Project.DataDir, clock);

            var search = new ProjectIndexSearch(engine.Files, new FileDecisionStore(Project.DataDir), Runtime, Project.DataDir);
            var context = new ContextEngine(engine.Workspace, new HarnessStatusService(engine.Workspace, engine.Files, clock), new FileTechnologyProfileStore(Project.DataDir),
                new TiktokenTokenizers(), clock, sources: new ContextSources(Search: search, Files: engine.Files, Map: new ProjectStructureMap(Runtime, Project.DataDir)), index: store);
            Session = new EngineSession("test", contextFocus: new ContextFocusService(engine.Workspace, Runtime, context));
        }

        public JsonObject Focus(string kind, string target) =>
            Session.Handle(new JsonObject
            {
                ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = ProtocolMethods.ContextFocus,
                ["params"] = new JsonObject { ["projectId"] = ProjectId, ["kind"] = kind, ["target"] = target }
            }.ToJsonString()).Response;

        public void Dispose()
        {
            Runtime.ShutdownAsync().GetAwaiter().GetResult();
            Project.Dispose();
        }
    }

    [ToolFact("git")]
    public async Task O_texto_do_foco_sai_do_indice_de_verdade_com_o_impacto_de_um_arquivo_e_de_um_modulo()
    {
        using var s = new Setup();
        await s.Refresh.RefreshAsync(s.ProjectId, CancellationToken.None);

        var file = s.Focus(FocusRegionKinds.File, "src/Loja/Frete/CalculadoraDeFrete.cs")["result"]!.AsObject();

        Assert.Equal("read", file["state"]!.GetValue<string>());
        var text = file["text"]!.GetValue<string>();
        Assert.Contains("- src/Loja/Pedidos/FechamentoDoPedido.cs [", text);
        Assert.Contains("- tests/Loja.Tests/FechamentoTests.cs [", text);
        Assert.DoesNotContain("CORPO-DO-ARQUIVO", text);
        Assert.Equal(text.Length, file["characters"]!.GetValue<int>());
        Assert.True(file["characters"]!.GetValue<int>() <= file["maxCharacters"]!.GetValue<int>());
        Assert.NotEmpty(file["blindSpots"]!.AsArray());
        GoldenFixtures.Check("context-focus", GoldenFixtures.Normalize(file, s.ProjectId, s.Project.Root));

        // O módulo (aqui o da pasta) e o que ele usa saem do mesmo mapa.
        var module = s.Focus(FocusRegionKinds.Module, "src/Loja")["result"]!.AsObject();
        Assert.Equal("read", module["state"]!.GetValue<string>());
        Assert.StartsWith("Sobre o módulo `src/Loja` (2 arquivos no índice).", module["text"]!.GetValue<string>());
        Assert.Contains("tests/Loja.Tests/FechamentoTests.cs", module["text"]!.GetValue<string>());

        Assert.Equal("INVALID_ARGUMENT", s.Focus(FocusRegionKinds.File, "../fora.cs")["error"]!["code"]!.GetValue<string>());
    }

    // O teste ordena depois de todo "src/": sem vaga guardada no motor ele caía no teto por salto, e sem vaga no texto os diretos tomavam o lugar.
    [ToolFact("git")]
    public async Task Num_foco_cortado_pelo_teto_por_salto_o_texto_ainda_lista_o_teste()
    {
        using var s = new Setup(extraUsers: 120);
        await s.Refresh.RefreshAsync(s.ProjectId, CancellationToken.None);

        var text = s.Focus(FocusRegionKinds.File, "src/Loja/Frete/CalculadoraDeFrete.cs")["result"]!["text"]!.GetValue<string>();

        Assert.Contains("pelos tetos por salto", text);
        Assert.Contains("\nTestes a rodar:\n- tests/Loja.Tests/CalculadoraDeFreteTests.cs [", text);
        Assert.DoesNotContain("nenhum teste apareceu antes do corte", text);
    }

    [Fact]
    public void Sem_a_inteligencia_local_o_metodo_diz_indisponivel_sem_texto_e_nao_liga_o_python()
    {
        using var s = new Setup();

        var result = s.Focus(FocusRegionKinds.File, "src/Loja/Frete/CalculadoraDeFrete.cs")["result"]!.AsObject();

        Assert.Equal("unavailable", result["state"]!.GetValue<string>());
        Assert.Null(result["text"]);
        Assert.NotEqual("ready", s.Runtime.Probe());
    }
}
