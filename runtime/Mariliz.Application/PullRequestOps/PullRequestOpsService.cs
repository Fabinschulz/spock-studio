using System.Globalization;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Intelligence;
using Mariliz.Application.Management;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;
using static Mariliz.Application.PullRequestOps.PrInput;
using static Mariliz.Application.PullRequestOps.PrPreconditions;

namespace Mariliz.Application.PullRequestOps;

/// <summary>
/// As operações de pull request no provedor Git: criar, atualizar, comentar, aprovar, pedir alterações e mesclar. Só a pessoa aciona, pela tela, em
/// dois tempos: <see cref="PrepareAsync"/> verifica as pré-condições e mostra o conteúdo exato (com um token de uso único), e <see cref="ConfirmAsync"/> só
/// envia o que o token guarda, depois de verificar tudo de novo. Merge é sempre outra ação, com outra confirmação, e nada aqui encadeia uma ação à outra.
/// A credencial vem do armazenamento de sempre (cofre, login do gh ou conta) e vive só dentro da chamada.
/// </summary>
public sealed class PullRequestOpsService(
    ProjectIntegrationService projects,
    ConnectionService connections,
    PullRequestProviders providers,
    PrConfirmationStore confirmations,
    PrConfirmationPolicy policy,
    IAuditLog audit,
    IClock clock,
    PipelineService? pipeline = null,
    PipelineAttachments? attachments = null,
    Func<string, string, IntelligenceCarry?>? intelligenceOf = null,
    IReviewStore? reviews = null,
    IContextDeliveryStore? deliveries = null,
    Func<string, string, CancellationToken, Task<DraftChanges?>>? changesOf = null,
    Func<string, string, CancellationToken, Task<ExecutionIntelligence?>>? createdIntelligenceOf = null,
    Func<string, string, string?>? baseOf = null)
{
    private sealed record Source(ProjectIntegration Integration, IPullRequestProvider Provider, ConnectorAccess Access, IntegrationConnection Connection);

    private sealed record Evaluation(
        IReadOnlyList<PrPrecondition> Preconditions, RepositoryFacts Repository, PullFacts? Pull, PullGate? Gate, string? TaskId, string? Method, string HeadSha,
        string Base);

    // ------------------------------------------------------------------------------------------------------------------------------
    // Revisar
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Só leitura, sem confirmação e sem gravar nada: o pull request aberto cuja cabeça é a branch, perguntado ao provedor que o projeto já tem ligado. Nulo quando não
    /// há. Falha como as outras leituras (<see cref="PrErrors"/>) quando não há fonte ligada ou o provedor recusa; quem chama decide se isso importa.
    /// </summary>
    public async Task<PullFacts?> FindOpenByHeadAsync(string projectId, string head, CancellationToken ct)
    {
        var source = await ResolveAsync(projectId, null, ct);
        return await source.Provider.FindOpenPullAsync(source.Access, source.Integration.Scope.Resource, head, ct);
    }

    public async Task<PrProposal> PrepareAsync(PrPrepareRequest request, CancellationToken ct)
    {
        RequirePerson(request.Actor);
        var action = Action(request.Action);
        var source = await ResolveAsync(request.ProjectId, request.IntegrationId, ct);
        var repository = source.Integration.Scope.Resource;

        var (operation, generated) = await BuildOperationAsync(request, action, source, repository, ct);
        RejectSecrets(operation, source.Access);
        var evaluation = await EvaluateAsync(source, repository, operation, expectedSha: null, ct);
        operation = operation with { TaskId = evaluation.TaskId, Base = operation.Action == PrActions.Create ? evaluation.Base : operation.Base, MergeMethod = evaluation.Method };

        var sha = ShaBoundTo(action) ? evaluation.HeadSha : null;
        var hash = PrContentHash.Of(request.ProjectId, source.Integration.Id, repository, operation, sha, PipelineActors.Person);
        var ready = evaluation.Preconditions.All(item => item.Status == PrPreconditionStatus.Ok);

        PrConfirmation? token = null;
        if (ready)
        {
            token = confirmations.Issue(request.ProjectId, source.Integration.Id, repository, PipelineActors.Person, operation, hash, sha,
                action == PrActions.Merge ? PrLimits.MergeConfirmationTtl : PrLimits.ConfirmationTtl);
            Record(request.ProjectId, source.Integration.Id, action, operation.Number, "prepared", null, evaluation.TaskId, hash);
        }

        return new PrProposal(
            action, policy.LevelOf(action), source.Provider.Provider, repository, source.Integration.Id, evaluation.TaskId,
            new PrTargetView(operation.Number, evaluation.Pull?.Url is { Length: > 0 } url ? url : null, operation.Head ?? evaluation.Pull?.Head, operation.Base ?? evaluation.Pull?.Base,
                evaluation.Pull?.Title, evaluation.Pull?.State),
            new PrContentView(operation.Title, operation.Body, operation.Draft, operation.MergeMethod),
            hash, generated, evaluation.Preconditions, ready, token?.Id, token?.ExpiresAt, EffectOf(action, operation, repository, evaluation), DistinctionOf(action), sha,
            action == PrActions.Merge && evaluation.Pull is not null && evaluation.Gate is not null ? MergeSummaryOf(evaluation, operation) : null);
    }

    public bool Cancel(string projectId, string confirmationId)
    {
        projects.List(projectId);
        return confirmations.Revoke(projectId, confirmationId);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Confirmar
    // ------------------------------------------------------------------------------------------------------------------------------

    public async Task<PrResult> ConfirmAsync(PrConfirmRequest request, CancellationToken ct)
    {
        RequirePerson(request.Actor);
        projects.List(request.ProjectId);
        if (string.IsNullOrWhiteSpace(request.ConfirmationId) || request.ConfirmationId.Length > 80)
            throw new EngineException(PrErrors.ConfirmationRequired, "Sem confirmação não há envio: peça a revisão da ação e confirme o que ela mostra.");
        var confirmation = confirmations.Take(request.ProjectId, request.ConfirmationId);
        var operation = confirmation.Operation;
        var action = operation.Action;

        // O token já foi consumido: qualquer divergência entre o que o diálogo mostrava e o que o token guarda obriga a revisar de novo.
        if (request.Action != action || request.Number != operation.Number || !string.Equals(request.ContentHash, confirmation.ContentHash, StringComparison.Ordinal)
            || request.Actor != PipelineActors.Person)
        {
            Record(confirmation.ProjectId, confirmation.IntegrationId, action, operation.Number, "refused", PrErrors.ConfirmationMismatch, operation.TaskId, confirmation.ContentHash);
            throw new EngineException(PrErrors.ConfirmationMismatch, "A confirmação não é desta ação, deste pull request ou deste conteúdo. Nada foi enviado: peça a revisão de novo.");
        }

        var source = await ResolveAsync(confirmation.ProjectId, confirmation.IntegrationId, ct);
        var repository = confirmation.Repository;
        Evaluation evaluation;
        try
        {
            evaluation = await EvaluateAsync(source, repository, operation, confirmation.HeadSha, ct);
        }
        catch (EngineException ex)
        {
            Record(confirmation.ProjectId, confirmation.IntegrationId, action, operation.Number, "failed", ex.Code, operation.TaskId, confirmation.ContentHash);
            throw;
        }

        var blockers = evaluation.Preconditions.Where(item => item.Status != PrPreconditionStatus.Ok).ToList();
        if (blockers.Count > 0)
        {
            var duplicate = action == PrActions.Create && blockers.Any(item => item.Id == "no_open_pr");
            var code = duplicate ? PrErrors.AlreadyExists : PrErrors.PreconditionFailed;
            Record(confirmation.ProjectId, confirmation.IntegrationId, action, operation.Number, "refused", code, evaluation.TaskId ?? operation.TaskId, confirmation.ContentHash);
            throw new EngineException(code, (duplicate ? "Já existe um pull request aberto para esta branch: nada foi criado. " : "Nada foi enviado. ")
                + string.Join(" | ", blockers.Select(item => $"{item.Label}: {item.Detail}")));
        }

        Record(confirmation.ProjectId, confirmation.IntegrationId, action, operation.Number, "sending", null, operation.TaskId, confirmation.ContentHash);
        try
        {
            var result = await SendAsync(source, repository, operation, confirmation, evaluation, ct);
            Record(confirmation.ProjectId, confirmation.IntegrationId, action, result.Number, "done", null, operation.TaskId, confirmation.ContentHash);
            return result;
        }
        catch (EngineException ex)
        {
            Record(confirmation.ProjectId, confirmation.IntegrationId, action, operation.Number, "failed", ex.Code, operation.TaskId, confirmation.ContentHash);
            throw;
        }
    }

    private async Task<PrResult> SendAsync(Source source, string repository, PrOperation operation, PrConfirmation confirmation, Evaluation evaluation, CancellationToken ct)
    {
        var provider = source.Provider;
        var access = source.Access;
        switch (operation.Action)
        {
            case PrActions.Create:
            {
                var created = await provider.CreatePullAsync(access, repository, new CreatePullInput(operation.Title!, operation.Body ?? "", operation.Head!, operation.Base!, operation.Draft), ct);
                var cycle = LinkCycle(confirmation.ProjectId, operation.TaskId, created, operation.Body ?? "");
                return new PrResult(operation.Action, repository, created.Number, NullIfEmpty(created.Url), created.Draft ? "draft" : created.State, null, operation.TaskId, cycle);
            }
            case PrActions.Update:
            {
                await provider.UpdatePullAsync(access, repository, operation.Number!.Value, operation.Title!, operation.Body ?? "", ct);
                var pull = evaluation.Pull!;
                var cycle = LinkCycle(confirmation.ProjectId, operation.TaskId, pull with { Title = operation.Title!, Body = operation.Body ?? "" }, operation.Body ?? "");
                return new PrResult(operation.Action, repository, pull.Number, NullIfEmpty(pull.Url), pull.Draft ? "draft" : pull.State, null, operation.TaskId, cycle);
            }
            case PrActions.Comment:
            {
                await provider.CommentAsync(access, repository, operation.Number!.Value, operation.Body!, ct);
                return new PrResult(operation.Action, repository, operation.Number.Value, NullIfEmpty(evaluation.Pull!.Url), evaluation.Pull.State, null, operation.TaskId, null);
            }
            case PrActions.Approve or PrActions.RequestChanges:
            {
                await provider.ReviewAsync(access, repository, operation.Number!.Value, operation.Action == PrActions.Approve, operation.Body ?? "", confirmation.HeadSha!, ct);
                return new PrResult(operation.Action, repository, operation.Number.Value, NullIfEmpty(evaluation.Pull!.Url), evaluation.Pull.State, null, operation.TaskId, null);
            }
            case PrActions.Merge:
            {
                var merged = await provider.MergeAsync(access, repository, operation.Number!.Value, operation.MergeMethod!, confirmation.HeadSha!, ct);
                var cycle = RecordMerge(confirmation.ProjectId, operation.TaskId, operation.Number.Value, operation.MergeMethod!, merged.Sha);
                return new PrResult(operation.Action, repository, operation.Number.Value, NullIfEmpty(evaluation.Pull!.Url), "merged", merged.Sha, operation.TaskId, cycle);
            }
            default:
                throw PrErrors.Invalid("Ação desconhecida.");
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Pré-condições: as mesmas na revisão e na confirmação
    // ------------------------------------------------------------------------------------------------------------------------------

    private async Task<Evaluation> EvaluateAsync(Source source, string repository, PrOperation operation, string? expectedSha, CancellationToken ct)
    {
        var provider = source.Provider;
        var access = source.Access;
        var list = new List<PrPrecondition>();
        var repo = await provider.ReadRepositoryAsync(access, repository, ct);
        list.Add(WritePermission(repo));
        list.Add(repo.Archived
            ? Blocked("repository_active", "Repositório ativo", "O repositório está arquivado: o provedor não aceita escrita.")
            : Ok("repository_active", "Repositório ativo", "O repositório aceita escrita."));

        PullFacts? pull = null;
        PullGate? gate = null;
        string head;
        var baseBranch = operation.Base ?? repo.DefaultBranch;
        var headSha = "";
        string? method = operation.MergeMethod;

        if (operation.Action == PrActions.Create)
        {
            head = operation.Head!;
            if (baseBranch.Length == 0) list.Add(Blocked("branch_base", "Branch de destino", "O repositório não informa a branch padrão: escolha a base."));
            else
            {
                list.Add(await BranchPrecondition(provider, access, repository, head, "branch_head", "Branch de origem", ct));
                list.Add(await BranchPrecondition(provider, access, repository, baseBranch, "branch_base", "Branch de destino", ct));
            }
            list.Add(head == baseBranch
                ? Blocked("branches_differ", "Origem e destino diferentes", "A origem e o destino são a mesma branch.")
                : Ok("branches_differ", "Origem e destino diferentes", $"{head} → {baseBranch}."));
            var existing = await provider.FindOpenPullAsync(access, repository, head, ct);
            list.Add(existing is null
                ? Ok("no_open_pr", "Sem pull request aberto", "Nenhum pull request aberto parte desta branch.")
                : Blocked("no_open_pr", "Sem pull request aberto", $"O pull request #{existing.Number} já está aberto para esta branch: o Spock não cria um segundo."));
        }
        else
        {
            pull = await provider.ReadPullAsync(access, repository, operation.Number!.Value, ct);
            head = pull.Head;
            headSha = pull.HeadSha;
            baseBranch = pull.Base;
            list.Add(pull.State == "open"
                ? Ok("pr_open", "Pull request aberto", $"O pull request #{pull.Number} está aberto.")
                : Blocked("pr_open", "Pull request aberto", $"O pull request #{pull.Number} está {(pull.State == "merged" ? "mesclado" : "fechado")}."));

            if (operation.Action is PrActions.Approve or PrActions.Merge)
                list.Add(pull.Draft
                    ? Blocked("pr_not_draft", "Fora de rascunho", "O pull request ainda é um rascunho: marque-o como pronto no provedor.")
                    : Ok("pr_not_draft", "Fora de rascunho", "O pull request não é rascunho."));

            if (operation.Action is PrActions.Approve or PrActions.RequestChanges)
                list.Add(string.Equals(pull.Author, repo.ViewerLogin, StringComparison.OrdinalIgnoreCase)
                    ? Blocked("not_own_pr", "Revisão de outra pessoa", $"O pull request é de {repo.ViewerLogin}, a conta conectada: o provedor não aceita revisar o próprio pull request. Conecte outra conta.")
                    : Ok("not_own_pr", "Revisão de outra pessoa", $"O pull request é de outra conta ({Clean(pull.Author)}); a conta conectada é {repo.ViewerLogin}."));

            if (operation.Action == PrActions.Update)
                list.Add(operation.Title == pull.Title && (operation.Body ?? "") == pull.Body
                    ? Blocked("has_change", "Há mudança", "O título e o corpo são iguais aos do pull request: não há o que atualizar.")
                    : Ok("has_change", "Há mudança", "O título ou o corpo mudou."));

            if (ShaBoundTo(operation.Action))
            {
                list.Add(expectedSha is null || string.Equals(expectedSha, pull.HeadSha, StringComparison.OrdinalIgnoreCase)
                    ? Ok("head_unchanged", "Commit revisado", $"O commit {Short(pull.HeadSha)} é o que será " + (operation.Action == PrActions.Merge ? "mesclado." : "revisado."))
                    : Blocked("head_unchanged", "Commit revisado", $"O pull request recebeu um commit novo ({Short(pull.HeadSha)}) depois da sua revisão ({Short(expectedSha)}). Revise de novo."));
            }

            if (operation.Action == PrActions.Merge)
            {
                gate = await provider.ReadGateAsync(access, repository, pull, ct);
                list.Add(MergeableState(pull));
                list.Add(ChecksPrecondition(gate));
                list.Add(ReviewsPrecondition(gate));
                method = ResolveMethod(operation.MergeMethod, repo.MergeMethods, out var methodCondition);
                list.Add(methodCondition);
            }
        }

        var (taskId, taskCondition) = TaskCondition(source.Integration.ProjectId, operation.TaskId, head);
        list.Add(taskCondition);
        return new Evaluation(list, repo, pull, gate, taskId, method, headSha, baseBranch);
    }

    // A tarefa do ciclo: informada, ela precisa ter a branch do PR; não informada, a que tem essa branch (se houver) é a ligada.
    private (string? TaskId, PrPrecondition Condition) TaskCondition(string projectId, string? taskId, string head)
    {
        const string id = "task_branch";
        const string label = "Branch da tarefa";
        if (pipeline is null) return (null, Ok(id, label, "O ciclo da tarefa não está ligado neste motor: nada será registrado nele."));

        if (taskId is not null)
        {
            PipelineTask task;
            try
            {
                task = pipeline.Get(projectId, taskId, null).Task;
            }
            catch (EngineException)
            {
                return (null, Blocked(id, label, "A tarefa informada não existe neste projeto."));
            }
            if (task.Branch is null) return (null, Blocked(id, label, "A tarefa ainda não tem branch ligada (passo do ambiente): ligue-a antes de operar o pull request."));
            return string.Equals(task.Branch, head, StringComparison.Ordinal)
                ? (task.TaskId, Ok(id, label, $"A branch {head} é a da tarefa {task.Key}."))
                : (null, Blocked(id, label, $"A branch do pull request ({head}) não é a da tarefa {task.Key} ({task.Branch})."));
        }

        var linked = pipeline.List(projectId, null).FirstOrDefault(item => string.Equals(item.Branch, head, StringComparison.Ordinal));
        return linked is null
            ? (null, Ok(id, label, "Nenhuma tarefa do ciclo tem esta branch: nada será registrado no ciclo."))
            : (linked.TaskId, Ok(id, label, $"A branch é a da tarefa {linked.Key}: o resultado será registrado nela."));
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Entrada
    // ------------------------------------------------------------------------------------------------------------------------------

    private async Task<(PrOperation Operation, bool Generated)> BuildOperationAsync(PrPrepareRequest request, string action, Source source, string repository, CancellationToken ct)
    {
        var number = request.Number;
        if (PrActions.NeedsNumber(action) && number is not >= 1) throw PrErrors.Invalid("'number' precisa ser o número do pull request.");
        if (!PrActions.NeedsNumber(action) && number is not null) throw PrErrors.Invalid("Ao criar, não se informa 'number'.");

        var taskId = request.TaskId;
        if (taskId is not null && !PipelineIds.IsValid(taskId)) throw PrErrors.Invalid("'taskId' fora do formato esperado.");
        var method = request.MergeMethod;
        if (method is not null && !PrMergeMethods.All.Contains(method, StringComparer.Ordinal))
            throw PrErrors.Invalid($"'mergeMethod' precisa ser um destes: {string.Join(", ", PrMergeMethods.All)}.");
        if (method is not null && action != PrActions.Merge) throw PrErrors.Invalid("'mergeMethod' só vale ao mesclar.");
        // Campo que a ação não usa é recusado, não ignorado: o que a pessoa vê na revisão é tudo o que vai ao provedor.
        if (action != PrActions.Create && (request.Head is not null || request.Base is not null || request.Draft is not null))
            throw PrErrors.Invalid("'head', 'base' e 'draft' só valem ao criar.");
        if (action is not (PrActions.Create or PrActions.Update) && request.Title is not null)
            throw PrErrors.Invalid("'title' só vale ao criar ou atualizar.");

        switch (action)
        {
            case PrActions.Create:
            {
                var head = Branch(request.Head, "head") ?? throw PrErrors.Invalid("'head' é obrigatório: a branch que será proposta.");
                // Sem destino informado, vale a base do ambiente da tarefa (que pode ser a branch de outra tarefa); só sem ela entra a branch padrão do repositório.
                var baseBranch = Branch(request.Base ?? baseOf?.Invoke(request.ProjectId, head), "base");
                var generated = string.IsNullOrWhiteSpace(request.Title) && string.IsNullOrWhiteSpace(request.Body);
                var title = Text(request.Title, "title", PrLimits.MaxTitleChars, singleLine: true);
                var body = Text(request.Body, "body", PrLimits.MaxBodyChars);
                if (generated || title is null)
                {
                    var draft = await DraftAsync(request.ProjectId, taskId, head, baseBranch, ct);
                    title ??= draft.Title;
                    body ??= draft.Body;
                }
                return (new PrOperation(action, null, head, baseBranch, title, body ?? "", request.Draft ?? false, null, taskId), generated);
            }
            case PrActions.Update:
            {
                var current = await source.Provider.ReadPullAsync(source.Access, repository, number!.Value, ct);
                var title = Text(request.Title, "title", PrLimits.MaxTitleChars, singleLine: true) ?? current.Title;
                var body = Text(request.Body, "body", PrLimits.MaxBodyChars) ?? current.Body;
                return (new PrOperation(action, number, null, null, title, body, false, null, taskId), false);
            }
            case PrActions.Comment:
                return (new PrOperation(action, number, null, null, null,
                    Text(request.Body, "body", PrLimits.MaxCommentChars) ?? throw PrErrors.Invalid("Escreva o comentário."), false, null, taskId), false);
            case PrActions.RequestChanges:
                return (new PrOperation(action, number, null, null, null,
                    Text(request.Body, "body", PrLimits.MaxCommentChars) ?? throw PrErrors.Invalid("Pedir alterações exige o motivo."), false, null, taskId), false);
            case PrActions.Approve:
                return (new PrOperation(action, number, null, null, null, Text(request.Body, "body", PrLimits.MaxCommentChars) ?? "", false, null, taskId), false);
            default:
                if (request.Title is not null || request.Body is not null) throw PrErrors.Invalid("Mesclar não leva título nem texto.");
                return (new PrOperation(action, number, null, null, null, null, false, method, taskId), false);
        }
    }

    private async Task<(string Title, string Body)> DraftAsync(string projectId, string? taskId, string head, string? baseBranch, CancellationToken ct)
    {
        PipelineTask? task = null;
        if (pipeline is not null)
        {
            try
            {
                if (taskId is not null) task = pipeline.Get(projectId, taskId, null).Task;
                else if (pipeline.List(projectId, null).FirstOrDefault(item => string.Equals(item.Branch, head, StringComparison.Ordinal)) is { } linked)
                    task = pipeline.Get(projectId, linked.TaskId, null).Task;
            }
            catch (EngineException)
            {
                // Sem a tarefa o rascunho sai só com a branch; a pré-condição da tarefa explica o que faltou.
            }
        }
        var sources = new PullRequestDraftSources(
            changesOf is null ? null : await changesOf(projectId, head, ct),
            task is null ? null : ObservedReviews(projectId, task),
            task is null ? null : ObservedDelivery(projectId, task),
            await CreatedIntelligenceAsync(projectId, head, ct));
        return PullRequestDraftBuilder.Build(task, task is null ? null : TicketTitle(projectId, task.Key), head, CarriedIntelligence(projectId, head), sources, baseBranch);
    }

    // A revisão e a entrega de contexto só são lidas quando o ciclo as registrou como observadas: o que foi apenas declarado não aponta para um registro do motor.
    private IReadOnlyList<ReviewRecord> ObservedReviews(string projectId, PipelineTask task)
    {
        if (reviews is null) return [];
        var ids = new[] { ArtifactKinds.ReviewReport, ArtifactKinds.JudgeVerdict, ArtifactKinds.TestReport }
            .Select(kind => PipelineGuard.LatestOf(task, kind))
            .Where(artifact => artifact is { Basis: ArtifactBasis.Observed } && ReviewIds.IsValid(artifact.Ref))
            .Select(artifact => artifact!.Ref).Distinct(StringComparer.Ordinal).ToList();
        return [.. ids.Select(id => Reading(() => reviews.Find(projectId, id))).OfType<ReviewRecord>()];
    }

    private ContextDeliveryRecord? ObservedDelivery(string projectId, PipelineTask task)
    {
        var artifact = PipelineGuard.LatestOf(task, ArtifactKinds.ContextPackage);
        if (deliveries is null || artifact is not { Basis: ArtifactBasis.Observed } || !ContextDeliveryIds.IsValid(artifact.Ref)) return null;
        return Reading(() => deliveries.Find(projectId, artifact.Ref));
    }

    private static T? Reading<T>(Func<T?> read) where T : class
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EngineException or System.Text.Json.JsonException)
        {
            // Registro ilegível agora: o rascunho diz que não pôde lê-lo.
            return null;
        }
    }

    // A inteligência que nasceu na tarefa (fora do lock): só leitura do git; sem a leitura o rascunho sai sem a parte, como sem mudança.
    private async Task<ExecutionIntelligence?> CreatedIntelligenceAsync(string projectId, string head, CancellationToken ct)
    {
        if (createdIntelligenceOf is null) return null;
        try
        {
            return await createdIntelligenceOf(projectId, head, ct);
        }
        catch (Exception ex) when (ex is EngineException or IOException or UnauthorizedAccessException or Mariliz.Application.Protocol.ParamException)
        {
            return null;
        }
    }

    // O que o Spock levou para esta branch no preparo; sem registro (ou branch que não é de tarefa) o PR sai sem a seção.
    private IntelligenceCarry? CarriedIntelligence(string projectId, string head)
    {
        try
        {
            return intelligenceOf?.Invoke(projectId, head);
        }
        catch (Exception ex) when (ex is Mariliz.Application.Protocol.ParamException or EngineException)
        {
            return null;
        }
    }

    private string? TicketTitle(string projectId, string key)
    {
        try
        {
            foreach (var integration in projects.List(projectId))
            {
                var item = projects.Data(integration).Items.Values.Select(stored => stored.Item)
                    .FirstOrDefault(candidate => candidate.Kind == DataKinds.Issues && string.Equals(candidate.ExternalId.TrimStart('#'), key, StringComparison.OrdinalIgnoreCase));
                if (item is not null) return item.Title;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EngineException)
        {
            // O título é enfeite do rascunho: sem ele o título usa a chave.
        }
        return null;
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Ligação com o ciclo
    // ------------------------------------------------------------------------------------------------------------------------------

    private PrCycleLink? LinkCycle(string projectId, string? taskId, PullFacts pull, string body)
    {
        if (taskId is null || pipeline is null) return null;
        if (pull.Url.Length == 0) return new PrCycleLink(taskId, false, false, "O provedor não informou o endereço do pull request: nada foi registrado na tarefa.");
        var facts = new Dictionary<string, string>
        {
            ["origin"] = "spock",
            ["state"] = pull.Draft ? "draft" : pull.State,
            ["draft"] = pull.Draft ? "true" : "false"
        };
        try
        {
            pipeline.RecordProviderPullRequest(projectId, taskId, pull.Number, pull.Url, Hashing.Sha256(body), facts);
        }
        catch (EngineException ex)
        {
            return new PrCycleLink(taskId, false, false, $"O pull request foi enviado, mas o registro na tarefa foi recusado ({ex.Code}): {ex.Message}");
        }

        try
        {
            pipeline.Advance(projectId, taskId, StepIds.PullRequest, StepStates.Done, null, PipelineActors.Engine);
            return new PrCycleLink(taskId, true, true, null);
        }
        catch (EngineException ex)
        {
            // A guarda decidiu: o passo só conclui com as etapas anteriores prontas. O artefato fica registrado e a tela mostra o que falta.
            return new PrCycleLink(taskId, true, false, $"O passo do preparo do pull request ainda não pode ser concluído ({ex.Code}).");
        }
    }

    private PrCycleLink? RecordMerge(string projectId, string? taskId, int number, string method, string? sha)
    {
        if (taskId is null || attachments is null) return null;
        try
        {
            var reference = $"pr-{number.ToString(CultureInfo.InvariantCulture)}";
            var hash = Hashing.Sha256($"{taskId}\n{number}\n{sha}\n{method}");
            var outcome = attachments.Attach(projectId, taskId, AuxiliaryArtifactKinds.PrMerge, hash, reference,
                new Dictionary<string, string> { ["origin"] = "spock", ["method"] = method, ["merged"] = "true" }, PipelineActors.Engine);
            return new PrCycleLink(taskId, outcome.Registered, false, outcome.Reason);
        }
        catch (EngineException ex)
        {
            return new PrCycleLink(taskId, false, false, $"O merge foi feito, mas o registro na tarefa foi recusado ({ex.Code}).");
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Apoio
    // ------------------------------------------------------------------------------------------------------------------------------

    private async Task<Source> ResolveAsync(string projectId, string? integrationId, CancellationToken ct)
    {
        List<ProjectIntegration> candidates;
        if (integrationId is not null)
        {
            candidates = [projects.Require(projectId, integrationId)];
        }
        else
        {
            candidates = projects.List(projectId)
                .Where(item => item.Scope.DataKinds.Contains(DataKinds.PullRequests) && providers.Find(item.Provider) is not null).ToList();
        }
        if (candidates.Count == 0) throw new EngineException(PrErrors.SourceNotFound, "Este projeto não tem uma fonte de pull requests vinculada. Vincule o GitHub em Serviços.");
        if (candidates.Count > 1) throw PrErrors.Invalid("Há mais de uma fonte de pull requests neste projeto: informe 'integrationId'.");

        var integration = candidates[0];
        var provider = providers.Find(integration.Provider)
            ?? throw new EngineException(PrErrors.ProviderUnsupported, "Este provedor ainda não permite operar pull requests pelo Spock.");
        if (!integration.Scope.DataKinds.Contains(DataKinds.PullRequests))
            throw new EngineException(PrErrors.SourceNotFound, "Esta fonte não tem pull requests no recorte.");
        var connection = connections.Require(integration.ConnectionId);
        return new Source(integration, provider, await connections.AccessForAsync(connection, ct), connection);
    }

    private static void RequirePerson(string? actor)
    {
        if (actor != PipelineActors.Person)
            throw new EngineException(PrErrors.PersonRequired, "Escrever no provedor é ação da pessoa, na tela: o agente não tem este caminho.");
    }

    private static string Action(string? action) =>
        action is not null && PrActions.All.Contains(action, StringComparer.Ordinal) ? action : throw PrErrors.Invalid($"'action' precisa ser um destes: {string.Join(", ", PrActions.All)}.");

    // Aprovar e mesclar valem para o commit que a pessoa viu; o provedor também recusa se o commit mudou.
    private static bool ShaBoundTo(string action) => action is PrActions.Approve or PrActions.RequestChanges or PrActions.Merge;

    private static PrMergeSummary MergeSummaryOf(Evaluation evaluation, PrOperation operation)
    {
        var gate = evaluation.Gate!;
        var pull = evaluation.Pull!;
        var failing = gate.Checks.Where(check => check.State == "failed").Select(check => Clean(check.Name)).Take(PrLimits.MaxChecksShown).ToList();
        var waiting = gate.Checks.Where(check => check.State == "pending").Select(check => Clean(check.Name)).Take(PrLimits.MaxChecksShown).ToList();
        return new PrMergeSummary(
            pull.Base, pull.Head, pull.HeadSha, operation.MergeMethod ?? "", evaluation.Repository.MergeMethods, pull.MergeableState,
            new PrChecksSummary(gate.Checks.Count, gate.Checks.Count(check => check.State == "passed"), gate.Checks.Count(check => check.State == "failed"),
                gate.Checks.Count(check => check.State == "pending"), gate.ChecksRead, failing, waiting),
            gate.Reviews.Where(review => review.State == "APPROVED").Select(review => Clean(review.Reviewer)).ToList(),
            gate.Reviews.Where(review => review.State == "CHANGES_REQUESTED").Select(review => Clean(review.Reviewer)).ToList());
    }

    private static string EffectOf(string action, PrOperation operation, string repository, Evaluation evaluation) => action switch
    {
        PrActions.Create => $"Cria {(operation.Draft ? "um rascunho de " : "")}pull request em {repository}: {operation.Head} → {operation.Base}.",
        PrActions.Update => $"Troca o título e o corpo do pull request #{operation.Number} em {repository} pelo que está acima.",
        PrActions.Comment => $"Publica o comentário acima na conversa do pull request #{operation.Number} em {repository}, com a conta conectada.",
        PrActions.Approve => $"Registra no provedor a aprovação do pull request #{operation.Number} em {repository} (commit {Short(evaluation.HeadSha)}), com a conta conectada.",
        PrActions.RequestChanges => $"Registra no provedor um pedido de alterações no pull request #{operation.Number} em {repository} (commit {Short(evaluation.HeadSha)}), com o motivo acima.",
        _ => $"Mescla o pull request #{operation.Number} em {evaluation.Base} ({repository}) pelo método «{operation.MergeMethod}», com o commit {Short(evaluation.HeadSha)}. O Spock não desfaz um merge."
    };

    private static string DistinctionOf(string action) => action switch
    {
        PrActions.Approve => "Aprova o PULL REQUEST no provedor. Não aprova a avaliação do Spock e não faz o merge.",
        PrActions.RequestChanges => "Pede alterações no PULL REQUEST no provedor. É diferente de pedir alterações à avaliação do Spock.",
        PrActions.Merge => "MESCLA o código na branch de destino. É diferente de aprovar o pull request e de aprovar a avaliação do Spock, e não se desfaz pelo Spock.",
        PrActions.Create => "Cria o pull request no provedor. Não aprova nada e não mescla.",
        PrActions.Update => "Atualiza o texto do pull request. Não aprova nada e não mescla.",
        _ => "Publica um comentário. Não aprova nada e não mescla."
    };

    private void Record(string projectId, string integrationId, string action, int? number, string outcome, string? code, string? taskId, string contentHash)
    {
        var detail = new JsonObject
        {
            ["projectId"] = projectId, ["integrationId"] = integrationId, ["action"] = action, ["number"] = number, ["outcome"] = outcome,
            ["actor"] = PipelineActors.Person, ["contentHash"] = contentHash[..Math.Min(16, contentHash.Length)], ["at"] = clock.UtcNow.ToString("O", CultureInfo.InvariantCulture)
        };
        if (code is not null) detail["code"] = code;
        if (taskId is not null) detail[PipelineTrail.TraceIdKey] = taskId;
        try
        {
            audit.Record(AuditActions.IntegrationPullRequestWrite, detail);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A trilha é complemento: perdê-la não desfaz o que o provedor já fez.
        }
    }

    private static string Short(string sha) => sha.Length > 7 ? sha[..7] : sha;
}
