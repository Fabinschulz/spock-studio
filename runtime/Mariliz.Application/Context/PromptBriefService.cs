using System.Text.Json.Nodes;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Management;
using Mariliz.Application.Models;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Context;

/// <summary>
/// Prompt Intelligence App: brief determinístico + expansão por modelo sob <see cref="ContextConsumer.App"/>.
/// <see cref="ContextConsumer.Ide"/> (MCP) não passa por aqui: permanece na v1 sem modelo.
/// </summary>
public sealed class PromptBriefService(
    WorkspaceAuthorizer workspace,
    IProjectFilesFactory files,
    IDecisionStore decisions,
    IKnowledgeSearchRuntime? search,
    string? indexRoot,
    ModelGateway? models = null,
    Func<string, IReadOnlyList<string>>? stacks = null,
    TimeSpan? modelTimeout = null,
    Registry.IKnowledgeStore? registry = null,
    Registry.SharedKnowledgeAccess? shared = null,
    SearchExecutionRecorder? executions = null)
{
    public async Task<PromptBrief> ComposeAsync(
        string projectId,
        string request,
        ContextConsumer consumer,
        int limit = PromptBriefComposer.DefaultLimit,
        CancellationToken ct = default)
    {
        if (!workspace.IsAuthorized(projectId)) throw EngineErrors.ProjectNotAuthorized();
        var original = PromptBriefComposer.NormalizeRequest(request);
        if (search is null || indexRoot is null)
            throw new EngineException("CONTEXT_UNAVAILABLE", "O índice de conhecimento não está disponível nesta sessão do motor.");

        var found = await new ProjectIndexSearch(files, decisions, search, indexRoot, registry, shared, executions)
            .SearchAsync(workspace, projectId, original, limit, stacks?.Invoke(projectId) ?? [], ct,
                origin: new SearchOrigin(consumer == ContextConsumer.App ? SearchOrigins.AppPromptBrief : SearchOrigins.IdePromptBrief));
        var brief = PromptBriefComposer.Compose(projectId, workspace.DisplayNameOf(projectId), original, found);

        // Política F4: Ide nunca chama modelo (MCP e hooks).
        if (consumer != ContextConsumer.App) return brief;

        if (models is null || models.Connection() is not { Configured: true })
            return PromptBriefComposer.ApplyModel(brief, PromptBriefModelResult.Skip(PromptBriefModelResult.Unavailable));

        var expansion = await new PromptBriefModelStage(models, modelTimeout).ExpandAsync(brief, ct);
        return PromptBriefComposer.ApplyModel(brief, expansion);
    }

    public static JsonObject ToJson(PromptBrief brief)
    {
        var json = EvidenceJson(brief);
        json["modelState"] = brief.ModelState;
        json["modelReading"] = brief.ModelReading;
        json["modelFailureCode"] = brief.ModelFailureCode;
        json["claims"] = new JsonArray((brief.Claims ?? []).Select(claim => (JsonNode)new JsonObject
        {
            ["text"] = claim.Text,
            ["evidenceIndexes"] = new JsonArray(claim.EvidenceIndexes.Select(index => (JsonNode)index).ToArray())
        }).ToArray());
        json["openQuestions"] = new JsonArray((brief.OpenQuestions ?? []).Select(question => (JsonNode)question).ToArray());
        return json;
    }

    // O que o MCP devolve, sem a leitura do modelo: a IDE nunca chama modelo.
    public static JsonObject EvidenceJson(PromptBrief brief) => new()
    {
        ["projectId"] = brief.ProjectId,
        ["name"] = brief.ProjectName,
        ["originalText"] = brief.OriginalText,
        ["clarifiedBrief"] = brief.ClarifiedBrief,
        ["indexed"] = brief.Indexed,
        ["evidence"] = new JsonArray(brief.Evidence.Select(item => (JsonNode)new JsonObject
        {
            ["path"] = item.Path,
            ["startLine"] = item.StartLine,
            ["heading"] = item.Heading,
            ["stale"] = item.Stale,
            ["excerpt"] = item.Excerpt
        }).ToArray()),
        ["withheld"] = brief.Withheld,
        ["limitations"] = new JsonArray(brief.Limitations.Select(limitation => (JsonNode)limitation).ToArray())
    };
}
