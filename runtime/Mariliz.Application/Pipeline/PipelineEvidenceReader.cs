using System.Globalization;
using System.Text.Json;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Planning;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Delivery;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Workspace;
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
    string? PullRequestUrl = null,
    ItemImpact? Impact = null);

/// <param name="SourceId">O id do registro a ler (entrega, revisão, plano); nulo deixa o adaptador achar o da tarefa.</param>
public sealed record EvidenceQuery(string? SourceId, int? Version, string? Branch);

/// <summary>
/// Os adaptadores de leitura do ciclo: a entrega de contexto (chave e execução da tarefa), a revisão da Qualidade, a avaliação da entrega
/// (indicadores e gates), o ambiente da tarefa (branch e worktree) e o plano aprovado. Não criam mecanismo novo: cada um lê o registro
/// que o serviço dono dele já grava e calcula o hash sobre ele, e confere que o registro é desta tarefa. Um registro de outra tarefa é recusado.
/// Os produtores do ticket de lacunas (risco, conhecimento, impacto, mudança, testes, juízes e evals) estão em <c>PipelineEvidenceReader.Producers.cs</c>.
/// </summary>
public sealed partial class PipelineEvidenceReader(
    IContextDeliveryStore? deliveries = null,
    IReviewStore? reviews = null,
    DeliveryEvaluationService? delivery = null,
    TaskEnvironmentService? environments = null,
    IPlanStore? plans = null,
    IntegrationHub? hub = null,
    WorkspaceAuthorizer? workspace = null,
    GitChangeReader? git = null,
    ProjectImpact? impact = null,
    HarnessEvalService? harness = null) : IPipelineEvidence
{
    public Task<PipelineEvidence> ReadAsync(PipelineTask task, string source, EvidenceQuery query, CancellationToken ct) => source switch
    {
        ArtifactSources.ContextDelivery => Task.FromResult(ReadContext(task, query)),
        ArtifactSources.Review => Task.FromResult(ReadReview(task, query)),
        ArtifactSources.DeliveryEvaluation => ReadDeliveryAsync(task, query, ct),
        ArtifactSources.TaskEnvironment => ReadEnvironmentAsync(task, query, ct),
        ArtifactSources.Plan => Task.FromResult(ReadPlan(task, query)),
        ArtifactSources.TicketSnapshot => Task.FromResult(ReadTicket(task)),
        ArtifactSources.PullRequest => Task.FromResult(ReadPullRequest(task, query)),
        ArtifactSources.RiskRules => Task.FromResult(ReadRisk(task)),
        ArtifactSources.FeasibilityRules => Task.FromResult(ReadFeasibility(task, query)),
        ArtifactSources.TechPlanRules => Task.FromResult(ReadTechPlan(task, query)),
        ArtifactSources.ContextKnowledge => Task.FromResult(ReadKnowledge(task, query)),
        ArtifactSources.ContextImpact => ReadImpactAsync(task, query, ct),
        ArtifactSources.BranchChanges => ReadChangesAsync(task, ct),
        ArtifactSources.ReviewTests => Task.FromResult(ReadTests(task, query)),
        ArtifactSources.ReviewJudges => Task.FromResult(ReadJudges(task, query)),
        ArtifactSources.HarnessEvals => Task.FromResult(ReadEvals(task)),
        _ => throw new EngineException(ProtocolErrorCodes.InvalidParams, $"Fonte desconhecida: {source}.")
    };

    private PipelineEvidence ReadContext(PipelineTask task, EvidenceQuery query)
    {
        var found = FindDelivery(task, query.SourceId);
        return new(StepIds.Context, ArtifactKinds.ContextPackage, found.PackageHash, found.Id,
            Facts(("role", found.Role ?? "implementer"), ("sources", found.Sources.Count), ("omitted", found.Omitted)));
    }

    private ContextDeliveryRecord FindDelivery(PipelineTask task, string? id)
    {
        if (deliveries is null) throw Unavailable("as entregas de contexto");
        ContextDeliveryRecord? found;
        if (id is not null)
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
        return found;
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

    // A revisão é da tarefa quando partiu do item dela ou quando leu a branch que o ciclo ligou à tarefa. Numa revisão por branch, `Branch` é a
    // da pasta no momento (a tarefa fica noutra pasta de trabalho), e a que foi lida é o `Head`: uma ou outra ligada à tarefa basta.
    private static bool Belongs(PipelineTask task, ReviewRecord review) =>
        (review.Origin is { } origin && HasKey(task, origin.Key.TrimStart('#')))
        || (task.Branch is not null && (string.Equals(review.Branch, task.Branch, StringComparison.Ordinal)
            || (review.Mode == ReviewModes.Branch && string.Equals(review.Head, task.Branch, StringComparison.Ordinal))));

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
        var branch = query.Branch ?? task.Branch ?? throw new EngineException(ProtocolErrorCodes.InvalidParams, "'branch' é obrigatório para ler o ambiente da tarefa.");
        var environment = await environments.StatusAsync(task.ProjectId, branch, ct);
        if (environment.State != "ready" || environment.WorktreePath is null)
            throw NotFound("A worktree desta branch não existe: prepare o ambiente da tarefa antes.");

        return new(StepIds.Workspace, ArtifactKinds.TaskEnvironment, Hashing.Sha256($"{task.ProjectId}\n{environment.Branch}\n{environment.WorktreePath}\n{environment.Base}"),
            environment.Branch, Facts(("state", "ready")), environment.Branch, environment.WorktreePath);
    }

    private PipelineEvidence ReadPlan(PipelineTask task, EvidenceQuery query)
    {
        if (plans is null) throw Unavailable("os planos aprovados");
        var planId = query.SourceId ?? task.Plan?.PlanId
            ?? throw NotFound("Esta tarefa ainda não está num plano aprovado: a validação do plano só avança quando a pessoa aprova o plano de várias tarefas.");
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

    // O retrato do ticket é o que a preparação do item gravou no item sincronizado: sem o detalhe, o item não foi lido por inteiro e nada se registra.
    private PipelineEvidence ReadTicket(PipelineTask task)
    {
        if (hub is null) throw Unavailable("as fontes sincronizadas");
        foreach (var integration in hub.Projects.List(task.ProjectId))
        {
            var item = hub.Projects.Data(integration).Items.Values.Select(stored => stored.Item)
                .FirstOrDefault(candidate => candidate.Kind == DataKinds.Issues && HasKey(task, candidate.ExternalId.TrimStart('#')));
            if (item is null) continue;
            if (item.Detail is not { } detail)
                throw NotFound("O item está sincronizado, mas não foi lido por inteiro (descrição, comentários, anexos): prepare o item antes.");
            return new(StepIds.Intake, ArtifactKinds.TicketSnapshot, Digest(item), $"{integration.Id}:{item.ExternalId}",
                Facts(("comments", detail.Comments?.Count ?? 0), ("attachments", detail.Attachments?.Count ?? 0), ("subtasks", detail.Subtasks?.Count ?? 0)));
        }
        throw NotFound("O item desta tarefa não está entre os sincronizados do projeto: sincronize a fonte na tela Integrações.");
    }

    // O pull request vem do que a sincronização já guardou (só leitura) e só vale se a branch dele é a da tarefa: um PR de outra tarefa não entra.
    private PipelineEvidence ReadPullRequest(PipelineTask task, EvidenceQuery query)
    {
        if (hub is null) throw Unavailable("as fontes sincronizadas");
        var number = query.SourceId?.TrimStart('#');
        foreach (var integration in hub.Projects.List(task.ProjectId))
        {
            foreach (var item in hub.Projects.Data(integration).Items.Values.Select(stored => stored.Item).Where(candidate => candidate.Kind == DataKinds.PullRequests))
            {
                if (number is not null ? item.ExternalId != number : item.PullRequest is null || task.Branch is null || item.PullRequest.HeadBranch != task.Branch) continue;
                if (!int.TryParse(item.ExternalId, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed < 1)
                    throw NotFound("O número do pull request não é válido.");
                if (!BelongsToTask(task, item.PullRequest))
                    throw new EngineException(PipelineErrors.SourceMismatch, "A branch deste pull request não é a da tarefa.");
                return new(StepIds.PullRequest, ArtifactKinds.PullRequest, Digest(new { number = parsed, head = item.PullRequest?.HeadSha ?? "", state = item.Status }), $"#{parsed}",
                    Facts(("state", Token(item.Status)), ("draft", item.PullRequest?.Draft == true ? "true" : "false")),
                    PullRequestNumber: parsed, PullRequestUrl: Uri.TryCreate(item.Url, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps && url.UserInfo.Length == 0 ? item.Url : null);
            }
        }
        throw NotFound("Nenhum pull request sincronizado partiu da branch desta tarefa: sincronize a fonte na tela Integrações depois de o agente abrir o PR.");
    }

    private static bool BelongsToTask(PipelineTask task, PullRequestDetail? detail) =>
        detail is not null && (task.Branch is not null
            ? detail.HeadBranch == task.Branch
            : task.Keys.Any(key => detail.HeadBranch.Contains(key, StringComparison.OrdinalIgnoreCase)));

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
