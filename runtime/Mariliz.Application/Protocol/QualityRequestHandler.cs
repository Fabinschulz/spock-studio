using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Conformance;

namespace Mariliz.Application.Protocol;

internal sealed class QualityRequestHandler(CodeReviewService service, ReviewDecisionService decisions, ReviewItemService? items = null, Pipeline.PipelineService? pipeline = null) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Quality;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.QualityReviewStart => await Start(p, ct),
        ProtocolMethods.QualityReviewDetail => Wrap(decisions.View(p.Str("projectId"), service.Detail(p.Str("projectId"), p.Str("reviewId")))),
        ProtocolMethods.QualityReviewList => new JsonObject
        {
            ["reviews"] = new JsonArray([.. service.List(p.Str("projectId"), p.OptionalInt("limit") ?? 20).Select(Summary)])
        },
        ProtocolMethods.QualityGatesList => new JsonObject { ["gates"] = new JsonArray([.. service.Gates(p.Str("projectId")).Select(gate => IntegrationJson.Node(new { gate.Id, gate.Kind, gate.Tool, gate.Command, gate.Directory, gate.Origin }))]), ["modelAvailable"] = service.ModelAvailable },
        ProtocolMethods.QualityReviewBrief => new JsonObject { ["brief"] = IntegrationJson.Node(decisions.Brief(p.Str("projectId"), p.Str("reviewId"))) },
        ProtocolMethods.QualityFindingDecide => Wrap(decisions.DecideFinding(p.Str("projectId"), p.Str("reviewId"), p.Str("findingId"), p.Str("decision"), p.OptionalStr("justification"))),
        ProtocolMethods.QualityDeliveryDecide => Wrap(decisions.DecideDelivery(p.Str("projectId"), p.Str("reviewId"), p.Str("decision"), p.OptionalStr("justification"))),
        ProtocolMethods.QualityItemList => new JsonObject { ["result"] = IntegrationJson.Node(Items().Search(p.Str("projectId"), p.OptionalStr("query"))) },
        ProtocolMethods.QualityItemCriteria => new JsonObject
        {
            ["result"] = IntegrationJson.Node(Items().Criteria(p.Str("projectId"), p.Str("integrationId"), p.Str("key")))
        },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private ReviewItemService Items() => items ?? throw new InvalidOperationException("Os itens sincronizados não estão disponíveis nesta sessão.");

    // O item de origem vem como {integrationId, key}: o motor relê título e tipo do que sincronizou.
    private ReviewOrigin? ReadOrigin(RequestParams p, string projectId)
    {
        if (!p.Has("item")) return null;
        if (p.Values?["item"] is not JsonObject node) throw new ParamException("'item' precisa ser um objeto com integrationId e key.");
        var fields = new RequestParams(node);
        return Items().Origin(projectId, fields.Str("integrationId"), fields.Str("key"));
    }

    // Sem "mode" é a revisão das alterações locais (o que o Boot pede); a branch exige a base explícita e o commit, o hash.
    private async Task<JsonObject> Start(RequestParams p, CancellationToken ct)
    {
        var projectId = p.Str("projectId");
        var mode = p.OptionalStr("mode") ?? ReviewModes.WorkingTree;
        if (!ReviewModes.IsKnown(mode)) throw new ParamException("'mode' precisa ser working_tree, branch ou commit.");
        var options = new ReviewOptions(p.Flag("useModel"), p.OptionalStr("requirements"), p.StringList("gates"), p.Flag("gatesApproved"), p.Flag("scanDependencies"), ReadOrigin(p, projectId), p.Flag("checkConformance"));
        var review = mode switch
        {
            ReviewModes.Branch => await ReviewBranchAsync(p, projectId, options, ct),
            ReviewModes.Commit => await service.ReviewCommitAsync(projectId, p.Str("commit"), options, ct),
            _ => await service.ReviewWorkingTreeAsync(projectId, options, ct)
        };
        return Wrap(decisions.View(projectId, review));
    }

    // Com "taskId" a branch revisada é a do ambiente da tarefa (a ponta é a "head" informada, ou a branch da tarefa) e as verificações do projeto
    // podem rodar nele; o motor confere pelo git que a pasta é worktree do projeto, está limpa e na ponta revisada.
    private async Task<ReviewRecord> ReviewBranchAsync(RequestParams p, string projectId, ReviewOptions options, CancellationToken ct)
    {
        var head = p.OptionalStr("head");
        string? worktree = null;
        if (p.OptionalStr("taskId") is { } taskId)
        {
            var task = (pipeline ?? throw new InvalidOperationException("O ciclo da tarefa não está ligado neste motor.")).Get(projectId, taskId, null).Task;
            worktree = task.WorktreePath ?? throw new ParamException("A tarefa ainda não tem ambiente (worktree): prepare o ambiente antes de rodar as verificações nele.");
            head ??= task.Branch;
        }
        return await service.ReviewBranchAsync(projectId, p.Str("base"), head, worktree, options, ct);
    }

    // A revisão do motor, as decisões da pessoa que valem para ela e o que ainda bloqueia.
    private static JsonObject Wrap(ReviewView view) => new()
    {
        ["review"] = IntegrationJson.Node(view.Review),
        ["decisions"] = IntegrationJson.Node(view.Decisions),
        ["status"] = IntegrationJson.Node(view.Status),
        // O texto da linha de conformidade vem do motor: a tela, o MCP e a conferência da entrega dizem a mesma coisa.
        ["conformanceLine"] = IntegrationJson.Node(ConformanceLine.Of(view.Review)),
        ["harnessFollow"] = IntegrationJson.Node(HarnessFollowLine.Of(view.Review))
    };

    private static JsonNode? Summary(ReviewRecord record) => IntegrationJson.Node(new
    {
        record.Id,
        record.Mode,
        record.Branch,
        record.Base,
        record.Head,
        record.CreatedAt,
        record.Verdict,
        record.Summary,
        record.Counts
    });
}
