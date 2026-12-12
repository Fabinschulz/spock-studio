using System.Globalization;
using System.Text.Json;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Planning;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Delivery;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Core.Text;

namespace Mariliz.Application.Pipeline;

/// <summary>O que um adaptador leu: o passo que ele alimenta, o artefato (tipo, hash e referência, sem conteúdo) e o que o registro liga à tarefa.</summary>
public sealed record PipelineEvidence(
    string StepId,
    string Kind,
    string Hash,
    string Ref,
    IReadOnlyDictionary<string, string> Facts,
    string? Branch = null,
    string? WorktreePath = null,
    int? PullRequestNumber = null,
    string? PullRequestUrl = null);

/// <param name="SourceId">O id do registro a ler (entrega, revisão, plano); nulo deixa o adaptador achar o da tarefa.</param>
public sealed record EvidenceQuery(string? SourceId, int? Version, string? Branch);

/// <summary>Lê o que o Spock já guarda e devolve como artefato do ciclo. Só lê: nenhum adaptador cria, altera ou apaga registro de outro domínio.</summary>
public interface IPipelineEvidence
{
    Task<PipelineEvidence> ReadAsync(PipelineTask task, string source, EvidenceQuery query, CancellationToken ct);
}

/// <summary>
/// Os adaptadores de leitura do ciclo: a entrega de contexto do EP-4 (chave e execução da tarefa), a revisão da Qualidade, a avaliação da entrega do
/// EP-6 (indicadores e gates), o ambiente da tarefa (branch e worktree) e o plano aprovado do EP-3. Não criam mecanismo novo: cada um lê o registro
/// que o serviço dono dele já grava e calcula o hash sobre ele, e confere que o registro é desta tarefa. Um registro de outra tarefa é recusado.
/// </summary>
public sealed class PipelineEvidenceReader(
    IContextDeliveryStore? deliveries = null,
    IReviewStore? reviews = null,
    DeliveryEvaluationService? delivery = null,
    TaskEnvironmentService? environments = null,
    IPlanStore? plans = null) : IPipelineEvidence
{
    public Task<PipelineEvidence> ReadAsync(PipelineTask task, string source, EvidenceQuery query, CancellationToken ct) => source switch
    {
        ArtifactSources.ContextDelivery => Task.FromResult(ReadContext(task, query)),
        ArtifactSources.Review => Task.FromResult(ReadReview(task, query)),
        ArtifactSources.DeliveryEvaluation => ReadDeliveryAsync(task, query, ct),
        ArtifactSources.TaskEnvironment => ReadEnvironmentAsync(task, query, ct),
        ArtifactSources.Plan => Task.FromResult(ReadPlan(task, query)),
        _ => throw new EngineException("INVALID_PARAMS", $"Fonte desconhecida: {source}.")
    };

    private PipelineEvidence ReadContext(PipelineTask task, EvidenceQuery query)
    {
        if (deliveries is null) throw Unavailable("as entregas de contexto");
        ContextDeliveryRecord? found;
        if (query.SourceId is { } id)
        {
            if (!ContextDeliveryIds.IsValid(id)) throw NotFound("A entrega de contexto não existe.");
            found = deliveries.Find(task.ProjectId, id);
        }
        else
        {
            found = deliveries.List(task.ProjectId).FirstOrDefault(item => item.TaskKey is not null && HasKey(task, item.TaskKey));
        }
        if (found is null) throw NotFound("Nenhuma entrega de contexto partiu desta tarefa: peça o contexto com a chave da tarefa (spock_context_bootstrap com taskKey).");
        if (found.TaskKey is null || !HasKey(task, found.TaskKey))
            throw new EngineException(PipelineErrors.SourceMismatch, "A entrega de contexto é de outra tarefa (ou de nenhuma): só entra a que traz a chave desta tarefa.");

        return new(StepIds.Context, ArtifactKinds.ContextPackage, found.PackageHash, found.Id,
            Facts(("role", found.Role ?? "implementer"), ("sources", found.Sources.Count), ("omitted", found.Omitted)));
    }

    private PipelineEvidence ReadReview(PipelineTask task, EvidenceQuery query)
    {
        var review = FindReview(task, query.SourceId);
        return new(StepIds.CodeReview, ArtifactKinds.ReviewReport, Digest(review), review.Id,
            Facts(("verdict", Token(review.Verdict)), ("findings", review.Counts.Findings)));
    }

    private ReviewRecord FindReview(PipelineTask task, string? id)
    {
        if (reviews is null) throw Unavailable("as revisões da Qualidade");
        ReviewRecord? review;
        if (id is not null)
        {
            if (!ReviewIds.IsValid(id)) throw NotFound("A revisão não existe.");
            review = reviews.Find(task.ProjectId, id);
        }
        else
        {
            review = reviews.List(task.ProjectId).FirstOrDefault(item => Belongs(task, item));
        }
        if (review is null) throw NotFound("Nenhuma revisão da Qualidade partiu desta tarefa: rode a revisão escolhendo o item (ou na branch da tarefa).");
        return Belongs(task, review) ? review : throw new EngineException(PipelineErrors.SourceMismatch, "A revisão não partiu do item desta tarefa nem da branch dela.");
    }

    // A revisão é da tarefa quando partiu do item dela ou quando leu a branch que o ciclo ligou à tarefa.
    private static bool Belongs(PipelineTask task, ReviewRecord review) =>
        (review.Origin is { } origin && HasKey(task, origin.Key.TrimStart('#')))
        || (task.Branch is not null && string.Equals(review.Branch, task.Branch, StringComparison.Ordinal));

    private async Task<PipelineEvidence> ReadDeliveryAsync(PipelineTask task, EvidenceQuery query, CancellationToken ct)
    {
        if (delivery is null) throw Unavailable("a avaliação da entrega");
        // A revisão que o ciclo já registrou vale mais do que achar uma pela chave: é a que o passo anterior apontou.
        var reviewId = query.SourceId ?? PipelineGuard.LatestOf(task, ArtifactKinds.ReviewReport)?.Ref;
        if (reviewId is not null) FindReview(task, reviewId);
        DeliveryEvaluation evaluation;
        try
        {
            evaluation = await delivery.EvaluateAsync(new DeliveryRequest(task.ProjectId, reviewId, null, reviewId is null ? task.Key : null, null, null), ct);
        }
        catch (EngineException ex) when (ex.Code is "REVIEW_NOT_FOUND" or "DELIVERY_REVIEW_NOT_FOUND")
        {
            throw NotFound(ex.Message);
        }

        return new(StepIds.Evidence, ArtifactKinds.DeliveryEvaluation, Digest(evaluation), evaluation.ReviewId,
            Facts((FactKeys.Gates, Token(evaluation.Gates.Outcome)), ("blocks_completion", evaluation.Gates.BlocksAutomaticCompletion ? "true" : "false"),
                ("freshness", Token(evaluation.Freshness))));
    }

    private async Task<PipelineEvidence> ReadEnvironmentAsync(PipelineTask task, EvidenceQuery query, CancellationToken ct)
    {
        if (environments is null) throw Unavailable("o ambiente da tarefa");
        var branch = query.Branch ?? task.Branch ?? throw new EngineException("INVALID_PARAMS", "'branch' é obrigatório para ler o ambiente da tarefa.");
        var environment = await environments.StatusAsync(task.ProjectId, branch, ct);
        if (environment.State != "ready" || environment.WorktreePath is null)
            throw NotFound("A worktree desta branch não existe: prepare o ambiente da tarefa antes.");

        return new(StepIds.Workspace, ArtifactKinds.TaskEnvironment, Hashing.Sha256($"{task.ProjectId}\n{environment.Branch}\n{environment.WorktreePath}\n{environment.Base}"),
            environment.Branch, Facts(("state", "ready")), environment.Branch, environment.WorktreePath);
    }

    private PipelineEvidence ReadPlan(PipelineTask task, EvidenceQuery query)
    {
        if (plans is null) throw Unavailable("os planos aprovados");
        var planId = query.SourceId ?? task.Plan?.PlanId ?? throw new EngineException("INVALID_PARAMS", "'sourceId' é obrigatório: o id do plano a ler.");
        if (!PlanIds.IsValid(planId)) throw NotFound("O plano não existe.");
        var versions = plans.Versions(task.ProjectId, planId);
        var record = query.Version is { } wanted ? versions.FirstOrDefault(item => item.Version == wanted) : versions.LastOrDefault();
        if (record is null) throw NotFound("O plano (ou a versão pedida) não existe.");
        if (record.Version != versions[^1].Version || record.Status != PlanStatuses.Approved)
            throw new EngineException(PipelineErrors.SourceMismatch, "Só a versão mais recente do plano, e aprovada, vale como aprovação.");
        if (!record.Content.Selection.Any(key => HasKey(task, key)))
            throw new EngineException(PipelineErrors.PlanMismatch, "A tarefa não está na seleção desta versão do plano.");

        return new(StepIds.PlanValidation, ArtifactKinds.PlanApproval, record.ApprovedHash ?? record.ContentHash, $"{record.PlanId}@v{record.Version}",
            Facts((FactKeys.Decision, "approved")));
    }

    private static bool HasKey(PipelineTask task, string key) => task.Keys.Contains(key, StringComparer.OrdinalIgnoreCase);

    private static string Digest<T>(T value) => Hashing.Sha256(JsonSerializer.Serialize(value, IntegrationJson.Options));

    // O vocabulário dos registros é de letras minúsculas e '_': o que fugir disso sai do fato em vez de entrar no registro.
    private static string Token(string? value) =>
        value is { Length: > 0 and <= PipelineLimits.MaxFactValueChars } && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.') ? value : "unknown";

    private static IReadOnlyDictionary<string, string> Facts(params (string Key, object Value)[] facts) =>
        facts.ToDictionary(fact => fact.Key, fact => Convert.ToString(fact.Value, CultureInfo.InvariantCulture) ?? "", StringComparer.Ordinal);

    private static EngineException NotFound(string message) => new(PipelineErrors.SourceNotFound, message);

    private static EngineException Unavailable(string what) => new(PipelineErrors.SourceUnavailable, $"Este motor não tem {what} ligados ao ciclo: registre o artefato pelo tipo e hash.");
}
