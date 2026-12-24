using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Quality.Delivery;

/// <param name="ReviewId">A revisão a avaliar. Sem ela, vale a do item (se informado) ou a mais recente do projeto.</param>
/// <param name="Criteria">Critérios informados por quem pediu: valem sobre os inferidos do item e sobre os da revisão.</param>
/// <param name="Plan">Os passos do plano, com os caminhos que cada um toca. O motor não inventa plano.</param>
/// <param name="Story">A história do backlog versionado que o pedido cita (US-16): os critérios dela valem sobre os inferidos do item e sobre os da revisão.</param>
public sealed record DeliveryRequest(string ProjectId, string? ReviewId, string? IntegrationId, string? ItemKey, IReadOnlyList<string>? Criteria, DeliveryPlan? Plan, string? Story = null);

/// <summary>
/// Monta os insumos da avaliação final (revisão gravada, decisões, critérios, plano, diff) e chama <see cref="DeliveryEvaluator"/>. Só lê:
/// do git, só comandos de leitura; não roda revisão, modelo, build nem testes. O diff só entra quando é o que a revisão leu.
/// </summary>
public sealed class DeliveryEvaluationService(WorkspaceAuthorizer workspace, GitChangeReader git, IReviewStore store, ReviewDecisionService decisions,
    IProjectFilesFactory filesFactory, ReviewItemService? items = null)
{
    public const int MaxCriteria = 30;
    public const int MaxSteps = 40;
    public const int MaxPathsPerStep = 25;
    public const int MaxText = ItemCriteriaReader.MaxCriterionChars;

    public async Task<DeliveryEvaluation> EvaluateAsync(DeliveryRequest request, CancellationToken ct)
    {
        if (!workspace.TryGetRoot(request.ProjectId, out var root)) throw EngineErrors.ProjectNotAuthorized();
        var review = Select(request);
        var view = decisions.View(request.ProjectId, review);

        var reading = await ReadAsync(root, review, ct);
        var projectFiles = filesFactory.Open(root);
        var inputs = new DeliveryInputs(view, reading.Freshness.State, Criteria(request, review, projectFiles), Plan(request.Plan), reading.Changes?.Files,
            VisualCheckOffered: QualityGateCatalog.OffersVisualCheck(projectFiles));
        var policy = DeliveryGatePolicyResolver.Resolve(DeliveryGatePolicyReader.Read(projectFiles));
        return DeliveryEvaluator.Evaluate(inputs, policy);
    }

    private ReviewRecord Select(DeliveryRequest request)
    {
        if (request.ReviewId is { } id)
        {
            if (!ReviewIds.IsValid(id)) throw new EngineException("REVIEW_NOT_FOUND", "Revisão não encontrada.");
            return store.Find(request.ProjectId, id) ?? throw new EngineException("REVIEW_NOT_FOUND", "Revisão não encontrada.");
        }

        var all = store.List(request.ProjectId);
        if (request.ItemKey is { } key)
        {
            var wanted = key.Trim().TrimStart('#');
            return all.FirstOrDefault(review => review.Origin is { } origin && string.Equals(origin.Key.TrimStart('#'), wanted, StringComparison.OrdinalIgnoreCase)
                    && (request.IntegrationId is null || origin.IntegrationId == request.IntegrationId))
                ?? throw new EngineException("DELIVERY_REVIEW_NOT_FOUND", $"Nenhuma revisão da Qualidade partiu do item '{key}' neste projeto: rode a revisão escolhendo esse item.");
        }
        return all.FirstOrDefault() ?? throw new EngineException("DELIVERY_REVIEW_NOT_FOUND", "Este projeto ainda não tem revisão da Qualidade: rode uma antes de avaliar a entrega.");
    }

    // O diff só vale como insumo quando é o que a revisão leu: pasta de trabalho igual, ou a mesma ponta do ramo ou do commit.
    private async Task<DeliveryFreshnessReading> ReadAsync(string root, ReviewRecord review, CancellationToken ct)
    {
        if (review.Mode == ReviewModes.WorkingTree)
            return await DeliveryFreshnessReader.ReadAsync(root, review, new FreshnessReaders(git.ReadWorkingTreeAsync, git.ReadWorkingTreeSinceAsync), ct);

        try
        {
            var changes = review.Mode == ReviewModes.Branch && review.Base is { } baseRef
                ? await git.ReadBranchAsync(root, baseRef, review.Head, ct)
                : review.Mode == ReviewModes.Commit && review.HeadCommit is { } commit ? await git.ReadCommitAsync(root, commit, ct) : null;
            if (changes is null) return await DeliveryFreshnessReader.ReadAsync(root, review, (FreshnessReaders?)null, ct);
            if (review.HeadCommit is { } reviewed && changes.HeadCommit is { } current && reviewed != current)
                return new(new(DeliveryFreshnessValues.Stale, reviewed, current, "A ponta do ramo mudou depois da revisão: o que ela apurou não vale para o ramo de agora."), null);
            return new(new(DeliveryFreshnessValues.NotApplicable, review.TreeId, null, "A revisão é de ramo ou de commit: não se compara com a pasta de trabalho de agora."), changes);
        }
        catch (EngineException)
        {
            return new(new(DeliveryFreshnessValues.Unknown, review.TreeId, null, "Não foi possível ler o ramo ou o commit agora: não dá para saber se ele mudou depois da revisão."), null);
        }
    }

    private DeliveryCriteria? Criteria(DeliveryRequest request, ReviewRecord review, IProjectFiles projectFiles)
    {
        if (request.Criteria is { Count: > 0 } given) return new(Clean(given), CriteriaOrigins.Informed);
        // O backlog é lido da pasta autorizada do projeto, nunca da cópia da tarefa: o que o agente edita lá não afrouxa os critérios da própria entrega.
        if (request.Story is { } story && BacklogStories.Read(projectFiles, story).Story is { Criteria.Count: > 0 } found)
            return new(Clean(found.Criteria), CriteriaOrigins.Backlog,
                [.. BacklogStories.Marks([found]).SelectMany(mark => Clean([mark.Text]).Select(text => mark with { Text = text }))]);
        if (request.ItemKey is { } key && request.IntegrationId is { } integrationId && items is not null)
        {
            var read = items.Criteria(request.ProjectId, integrationId, key);
            if (read.Criteria.Count > 0) return new(Clean(read.Criteria), CriteriaOrigins.Inferred);
        }
        // Os critérios que a revisão recebeu já passaram pela pessoa (ela os vê, edita e confirma antes de rodar).
        if (review.Requirements is { Count: > 0 } checks) return new(Clean(checks.Select(check => check.Text).ToList()), CriteriaOrigins.Informed);
        return null;
    }

    private static List<string> Clean(IReadOnlyList<string> texts) =>
        [.. texts.Select(text => text.Trim()).Where(text => text.Length > 0).Select(text => text.Length > MaxText ? text[..MaxText].TrimEnd() : text).Take(MaxCriteria)];

    private static DeliveryPlan? Plan(DeliveryPlan? plan) => plan is null ? null : plan with
    {
        Steps = [.. plan.Steps.Take(MaxSteps).Select(step => step with
        {
            Title = step.Title.Length > MaxText ? step.Title[..MaxText] : step.Title,
            Paths = [.. step.Paths.Where(path => !string.IsNullOrWhiteSpace(path)).Take(MaxPathsPerStep)]
        })]
    };
}
