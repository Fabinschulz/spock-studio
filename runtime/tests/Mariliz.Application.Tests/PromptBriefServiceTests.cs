using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Models;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

public sealed class PromptBriefServiceTests : IDisposable
{
    private const string Frete = "public class Frete\n{\n    // calculo de frete do carrinho\n}\n";
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly ScriptedIntentChat _chat = new();

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private string Authorize() => Workspace().Authorize(_project.Root).Project!.ProjectId;

    private PromptBriefService Service(IKnowledgeSearchRuntime search, ModelGateway? models = null) =>
        new(Workspace(), new TestFilesFactory(), new FileDecisionStore(_project.DataDir), search, _project.DataDir, models);

    private ModelGateway Gateway(bool configured = true) =>
        new(new FakeModelSettings(configured), new UnusedModelTransport(), chat: _chat);

    private static JsonObject Hit(string path, string hash, string body, int line = 1, string heading = "") =>
        new() { ["filePath"] = path, ["hash"] = hash, ["heading"] = heading, ["startLine"] = line, ["kind"] = "code", ["body"] = body };

    [Fact]
    public async Task Ide_nunca_chama_o_chat_mesmo_com_gateway()
    {
        var projectId = Authorize();
        _project.Write("src/Frete.cs", Frete);
        _chat.Reply = _ => """{"reading":"não deve aparecer","claims":[{"text":"x","evidenceIndexes":[0]}],"openQuestions":[]}""";

        var brief = await Service(new FakeSearch(Hit("src/Frete.cs", Hashing.Sha256(Frete), Frete, 3, "Frete")), Gateway())
            .ComposeAsync(projectId, "melhorar frete", ContextConsumer.Ide);

        Assert.Empty(_chat.Seen);
        Assert.Equal(PromptBriefModelResult.Skipped, brief.ModelState);
        Assert.Null(brief.ModelReading);
        Assert.Equal("melhorar frete", brief.OriginalText);
    }

    [Fact]
    public async Task App_com_modelo_scriptado_marca_used()
    {
        var projectId = Authorize();
        _project.Write("src/Frete.cs", Frete);
        _chat.Reply = _ => """{"reading":"Intenção de frete","claims":[{"text":"Classe Frete no índice","evidenceIndexes":[0]}],"openQuestions":[]}""";

        var brief = await Service(new FakeSearch(Hit("src/Frete.cs", Hashing.Sha256(Frete), Frete, 3, "Frete")), Gateway())
            .ComposeAsync(projectId, "melhorar frete", ContextConsumer.App);

        Assert.Single(_chat.Seen);
        Assert.Equal(PromptBriefModelResult.Used, brief.ModelState);
        Assert.Equal("Intenção de frete", brief.ModelReading);
        Assert.Equal("melhorar frete", brief.OriginalText);
        Assert.Contains("Leitura conferida", brief.ClarifiedBrief, StringComparison.Ordinal);
        Assert.Contains(brief.Limitations, line => line.Contains("pedido original permanece inalterado", StringComparison.Ordinal));
    }

    [Fact]
    public async Task App_sem_modelo_fica_unavailable()
    {
        var projectId = Authorize();
        _project.Write("src/Frete.cs", Frete);

        var withoutGateway = await Service(new FakeSearch(Hit("src/Frete.cs", Hashing.Sha256(Frete), Frete, 3, "Frete")))
            .ComposeAsync(projectId, "melhorar frete", ContextConsumer.App);
        var notConfigured = await Service(new FakeSearch(Hit("src/Frete.cs", Hashing.Sha256(Frete), Frete, 3, "Frete")), Gateway(configured: false))
            .ComposeAsync(projectId, "melhorar frete", ContextConsumer.App);

        Assert.Empty(_chat.Seen);
        Assert.Equal(PromptBriefModelResult.Unavailable, withoutGateway.ModelState);
        Assert.Equal(PromptBriefModelResult.Unavailable, notConfigured.ModelState);
        Assert.Contains(withoutGateway.Limitations, line => line.Contains("PROMPT_BRIEF_MODEL_UNAVAILABLE", StringComparison.Ordinal));
        Assert.Equal("melhorar frete", withoutGateway.OriginalText);
    }

    private sealed class FakeSearch(params JsonObject[] hits) : IKnowledgeSearchRuntime
    {
        public bool Indexed { get; init; } = true;

        public Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct) =>
            Task.FromResult(new JsonObject
            {
                ["schema"] = "ai.knowledge.search.ack.v1",
                ["indexed"] = Indexed,
                ["hits"] = new JsonArray(hits.Select(hit => (JsonNode)hit.DeepClone()).ToArray())
            });
    }
}
