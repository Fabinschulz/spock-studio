using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Mcp;
using Mariliz.Application.Registry;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;
using Mariliz.Infrastructure.Mcp;

namespace Mariliz.Application.Tests;

// De ponta a ponta, com o Python de verdade: a regra aprovada no Registro ligada ao grafo que o motor montou (dependentes e revisão).
public class BrainKnowledgeEndToEndTests
{
    private const string Frete = "src/Loja.Domain/Frete.cs";
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

    [ToolFact("git")]
    public async Task A_regra_aprovada_ganha_os_dependentes_e_a_revisao_do_indice_de_verdade()
    {
        using var project = new TempProject();
        var runtime = new LoopbackAiRuntime();
        try
        {
            var engine = LocalEngine.Create(project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
            project.Write("src/Loja.Domain/Loja.Domain.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>""");
            project.Write(Frete, "namespace Loja.Domain;\n\npublic class Frete\n{\n    public int Valor() => 1;\n}\n");
            project.Write("src/Loja.App/Loja.App.csproj",
                """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup><ItemGroup><ProjectReference Include="..\Loja.Domain\Loja.Domain.csproj" /></ItemGroup></Project>""");
            project.Write("src/Loja.App/Pedido.cs", "using Loja.Domain;\n\nnamespace Loja.App;\n\npublic class Pedido\n{\n    public int Total(Frete frete) => frete.Valor();\n}\n");
            project.Git("init", "-b", "main");
            project.Git("add", "-A");
            project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
            var projectId = engine.Workspace.Authorize(project.Root).Project!.ProjectId;
            var clock = new FakeClock { UtcNow = Now };
            var store = new FileKnowledgeStore(project.DataDir);
            var registry = new KnowledgeRegistryService(engine.Workspace, store, engine.Files, new MemoryAudit(), clock);
            var proposed = registry.Propose(projectId, KnowledgeKinds.BusinessRule, "Valor do frete", "O frete nunca é negativo.", [Frete], new KnowledgeOrigin("person", null, null));
            registry.Approve(projectId, proposed.Id, null, null, null);

            JsonObject Ask()
            {
                WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(project.DataDir));
                Workspace().Authorize(project.Root);
                var server = new McpServer("1.2.3", new ProjectContextTools(
                    Workspace, new TestFilesFactory(), clock, new FileTechnologyProfileStore(project.DataDir),
                    new FileDecisionStore(project.DataDir), project.Root, McpScope.For(project.Root), runtime, project.DataDir, new MemoryAudit(), registry: store).Tools());
                var result = McpWire.Exchange(server, McpWire.Initialize(), McpWire.Initialized, McpWire.Request(1, "tools/call",
                    new JsonObject { ["name"] = BrainKnowledgeTools.FindRuleName, ["arguments"] = new JsonObject { ["query"] = "valor do frete" } }))[^1]["result"]!.AsObject();
                Assert.False(result["isError"]!.GetValue<bool>(), result["content"]![0]!["text"]!.GetValue<string>());
                McpContracts.AssertValid(BrainKnowledgeTools.FindRuleName, result["structuredContent"]);
                return result["structuredContent"]!.AsObject();
            }

            var before = Ask();
            await new KnowledgeRefreshService(engine.Workspace, new KnowledgeFeed(engine.Files), runtime, runtime, new FileKnowledgeRefreshStore(project.DataDir),
                project.DataDir, clock).RefreshAsync(projectId, CancellationToken.None);
            var after = Ask();

            // Sem índice a regra sai do mesmo jeito: o Registro não depende dele.
            Assert.Equal(proposed.Id, before["result"]!["rules"]![0]!["id"]!.GetValue<string>());
            Assert.Null(before["graphRevision"]);
            Assert.Null(before["result"]!["rules"]![0]!["anchors"]![0]!["dependents"]);
            Assert.Contains(before["blindSpots"]!.AsArray(), spot => spot!["kind"]!.GetValue<string>() == "no_map");

            var anchor = after["result"]!["rules"]![0]!["anchors"]![0]!;
            Assert.True(after["graphRevision"]!.GetValue<int>() >= 1);
            Assert.Equal("fresh", anchor["state"]!.GetValue<string>());
            Assert.True(anchor["dependents"]!.GetValue<int>() >= 1);
            Assert.Contains(after["blindSpots"]!.AsArray(), spot => spot!["kind"]!.GetValue<string>() == "anchor_link");
        }
        finally
        {
            await runtime.ShutdownAsync();
        }
    }
}
