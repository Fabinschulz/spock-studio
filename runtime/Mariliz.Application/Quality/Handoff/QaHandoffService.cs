using System.Text.Json;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;

namespace Mariliz.Application.Quality.Handoff;

/// <summary>Qual tarefa (ou branch) o handoff é. Informe a tarefa do ciclo (<c>taskId</c> ou <c>key</c>) ou a branch da tarefa.</summary>
public sealed record HandoffTarget(string ProjectId, string? TaskId, string? Key, string? Branch);

/// <summary>
/// A passagem da implementação para o QA. Lê a worktree da tarefa (git só leitura, arquivos de modelo, mapa de rotas, texto do ticket) e
/// devolve o <see cref="QaHandoff"/>: o que mudou, quais telas isso toca, o que vale testar e o que o ambiente precisa. Registra o handoff como
/// artefato da tarefa (tipo e hash) e, depois da execução, liga o relatório do QA à mesma tarefa. Nada aqui executa o navegador, instala
/// dependência, inicia a aplicação, chama modelo ou publica no provedor; o plano de testes só nasce como rascunho e a aprovação continua sendo da
/// pessoa, pelo fluxo da avaliação.
/// </summary>
public sealed class QaHandoffService(
    WorkspaceAuthorizer workspace,
    PipelineService pipeline,
    PipelineAttachments attachments,
    TaskEnvironmentService environments,
    GitChangeReader git,
    IProjectFilesFactory files,
    IFileSystem fs,
    WorktreeRouteMapReader routes,
    IHandoffStore store,
    IClock clock,
    EnvironmentPolicy policy,
    EnvironmentChecker checker,
    AssessmentExecutionService? execution = null,
    IHandoffCriteriaSource? criteria = null)
{
    private const int MaxBriefChars = 40_000;

    // ------------------------------------------------------------------------------------------------------------------------------
    // Preparar e ler
    // ------------------------------------------------------------------------------------------------------------------------------

    public async Task<HandoffOutcome> PrepareAsync(HandoffTarget target, string? baseOverride, CancellationToken ct)
    {
        var (task, branch) = Resolve(target);
        var environment = await environments.StatusAsync(target.ProjectId, branch, ct);
        if (environment.State != "ready" || environment.WorktreePath is null)
            throw new EngineException(HandoffErrors.NoWorktree, "A worktree desta branch não existe: prepare o ambiente da tarefa antes de passá-la ao QA.");
        var root = environment.WorktreePath;
        var baseRef = BaseOf(target.ProjectId, branch, baseOverride);

        var changes = await git.ReadBranchAsync(root, baseRef, null, ct);
        var uncommitted = await git.HasWorkingTreeChangesAsync(root, ct) ?? false;
        var worktree = files.Open(root);
        var discovery = EnvironmentTemplateReader.Read(worktree);

        var allFiles = changes.Files.Select(file => new HandoffFile(file.Path, file.Status, HandoffComposer.IsFrontendFile(file, discovery.UiPackageFolders))).ToList();
        var frontend = HandoffComposer.Frontend(discovery, allFiles);

        var (routeMap, changed) = await DetectScreensAsync(target.ProjectId, root, frontend, changes, uncommitted, ct);
        var screens = HandoffComposer.Screens(changed);
        var endpoints = HandoffComposer.Endpoints(changed);

        var key = task?.Key ?? HandoffComposer.KeyOfBranch(branch);
        var ticket = key is null || criteria is null ? new TaskCriteria([], null) : criteria.Find(target.ProjectId, key);
        var brief = BriefCriteria(environment.BriefPath);
        var scenarios = HandoffComposer.Scenarios(screens, ticket.Items, brief);
        var readiness = EnvironmentReadinessBuilder.Build(worktree, discovery);

        var involves = frontend.Changed || screens.Count > 0;
        var draft = new QaHandoff(
            HandoffContract.Version, target.ProjectId, task?.TaskId, key, clock.UtcNow, involves,
            new HandoffChange(branch, baseRef, baseRef.Length == 40 ? baseRef : null, changes.HeadCommit, changes.Files.Count, changes.Truncated, uncommitted, [.. allFiles.Take(HandoffLimits.MaxFiles)]),
            frontend, discovery.Stacks, routeMap, screens, endpoints, HandoffComposer.Journeys(screens), scenarios,
            HandoffComposer.Environment(discovery), discovery.Variables, HandoffComposer.Credentials(discovery, screens, changed), HandoffComposer.Data(discovery),
            readiness, HandoffComposer.DraftPlan(scenarios),
            Limitations(changes, uncommitted, routeMap, screens, ticket, brief, scenarios, task, key), "");

        // O hash vale para o conteúdo: sem a hora, o mesmo conteúdo dá o mesmo hash (e a tarefa não registra de novo o que não mudou).
        var hash = Hashing.Sha256(JsonSerializer.Serialize(draft with { CreatedAt = default }, IntegrationJson.Options));
        var handoff = draft with { Hash = hash };
        store.Save(target.ProjectId, branch, handoff);

        if (task is null)
            return new HandoffOutcome(handoff, null, "Nenhuma tarefa do ciclo está ligada a esta branch: o handoff vale pela branch e não foi registrado como artefato de tarefa.");
        var facts = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["frontend"] = involves ? "true" : "false",
            ["screens"] = screens.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["scenarios"] = scenarios.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["ready"] = readiness.CanStart ? "true" : "false"
        };
        var attached = attachments.Attach(target.ProjectId, task.TaskId, AuxiliaryArtifactKinds.QaHandoff, hash, branch, facts, PipelineActors.Engine);
        return new HandoffOutcome(handoff, attached.Registered && attached.ArtifactId is { } id ? new HandoffRegistration(task.TaskId, id, attached.Changed) : null, attached.Reason);
    }

    /// <summary>O último handoff gravado desta tarefa ou branch, sem recalcular nada. Nulo se ainda não foi preparado.</summary>
    public QaHandoff? Get(HandoffTarget target)
    {
        var (_, branch) = Resolve(target);
        return store.Find(target.ProjectId, branch);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Ambiente
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// A prontidão do ambiente local (leitura) e, se a pessoa informou um ambiente remoto, a política do QA e a resposta dele. Nada é gravado: nenhuma
    /// avaliação é criada e as credenciais não passam por aqui. Produção, rede interna sem autorização e origem fora da lista são recusadas pela mesma
    /// política da avaliação, antes de qualquer conexão.
    /// </summary>
    public async Task<HandoffEnvironmentAnswer> EnvironmentAsync(HandoffTarget target, EnvironmentInput? remote, CancellationToken ct)
    {
        var (_, branch) = Resolve(target);
        var environment = await environments.StatusAsync(target.ProjectId, branch, ct);
        EnvironmentReadiness local;
        if (environment.State != "ready" || environment.WorktreePath is null)
        {
            local = EnvironmentReadinessBuilder.Absent("A worktree desta branch não existe.");
        }
        else
        {
            var worktree = files.Open(environment.WorktreePath);
            local = EnvironmentReadinessBuilder.Build(worktree, EnvironmentTemplateReader.Read(worktree));
        }
        return new HandoffEnvironmentAnswer(local, remote is null ? null : await RemoteAsync(remote, ct));
    }

    private async Task<HandoffRemoteCheck> RemoteAsync(EnvironmentInput input, CancellationToken ct)
    {
        AssessmentEnvironment built;
        try
        {
            built = await policy.BuildAsync(input, ct);
        }
        catch (EngineException ex)
        {
            return new HandoffRemoteCheck(input.Kind, Shown(input.BaseUrl), false, ex.Code, ex.Message, null);
        }
        var check = await checker.CheckAsync(built, ct);
        return new HandoffRemoteCheck(built.Kind, built.BaseUrl, true, null, null, check);
    }

    // O endereço volta para a tela como foi aceito pela política; numa recusa ele não foi validado, então só o texto curto e sem consulta é devolvido.
    private static string Shown(string baseUrl)
    {
        var text = baseUrl.Trim();
        var cut = text.IndexOfAny(['?', '#']);
        if (cut >= 0) text = text[..cut];
        return text.Length > 200 ? text[..200] : text;
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Relatório do QA ligado à tarefa
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Liga à tarefa o relatório da última execução de uma avaliação: o hash do relatório e o id da avaliação, nunca o texto. Publicar no PR fica fora deste passo.</summary>
    public HandoffReportLink LinkReport(string projectId, string? taskId, string? key, string assessmentId)
    {
        workspace.RequireRoot(projectId);
        if (execution is null) throw new EngineException(HandoffErrors.NoReport, "Este motor não tem as avaliações do QA ligadas.");
        if (taskId is null && key is null) throw new EngineException(HandoffErrors.TaskRequired, "Informe a tarefa (taskId ou key): o relatório se liga a uma tarefa do ciclo.");
        var task = pipeline.Get(projectId, taskId, key).Task;

        var report = execution.GetReport(projectId, assessmentId)
            ?? throw new EngineException(HandoffErrors.NoReport, "Esta avaliação ainda não tem um relatório: execute o plano aprovado antes de ligá-la à tarefa.");
        var record = execution.GetExecution(projectId, assessmentId);
        var hash = Hashing.Sha256(report.Markdown);

        var facts = new Dictionary<string, string>(StringComparer.Ordinal) { ["state"] = report.State };
        if (record is not null)
        {
            var totals = record.Totals;
            facts["result"] = report.State == ExecutionStates.Finished && totals.Failed == 0 && totals.Blocked == 0 && totals.Inconclusive == 0 && totals.NotRun == 0 && totals.Passed > 0
                ? "passed" : totals.Failed > 0 ? "failed" : "incomplete";
            facts["passed"] = totals.Passed.ToString(System.Globalization.CultureInfo.InvariantCulture);
            facts["failed"] = totals.Failed.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        if (task.PullRequest is { } pr) facts["pr"] = pr.Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (PipelineGuard.LatestOf(task, AuxiliaryArtifactKinds.QaHandoff) is { } handoff) facts["handoff"] = handoff.Hash[..16];

        var attached = attachments.Attach(projectId, task.TaskId, AuxiliaryArtifactKinds.QaReport, hash, $"{assessmentId}/{report.RunId}", facts, PipelineActors.Engine);
        if (!attached.Registered || attached.ArtifactId is not { } id)
            throw new EngineException(PipelineErrors.TransitionInvalid, attached.Reason ?? "O relatório não pôde ser ligado à tarefa.");
        return new HandoffReportLink(task.TaskId, id, hash, assessmentId, report.RunId, task.PullRequest?.Number, attached.Changed);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Internos
    // ------------------------------------------------------------------------------------------------------------------------------

    private (PipelineTask? Task, string Branch) Resolve(HandoffTarget target)
    {
        workspace.RequireRoot(target.ProjectId);
        PipelineTask? task = null;
        string? branch = target.Branch is null ? null : PipelineInput.Branch(target.Branch, "branch");

        if (target.TaskId is not null || target.Key is not null)
        {
            task = pipeline.Get(target.ProjectId, target.TaskId, target.Key).Task;
            branch = task.Branch ?? branch;
        }
        else if (branch is not null)
        {
            // Uma branch que já pertence a uma tarefa do ciclo liga o handoff a ela, sem a pessoa precisar dizer.
            if (pipeline.List(target.ProjectId, null).FirstOrDefault(item => item.Branch == branch) is { } owner)
                task = pipeline.Get(target.ProjectId, owner.TaskId, null).Task;
        }
        else
        {
            throw new EngineException(ProtocolErrorCodes.InvalidParams, "Informe 'taskId', 'key' ou 'branch' da tarefa.");
        }

        return branch is null
            ? throw new EngineException(HandoffErrors.NoBranch, "A tarefa ainda não tem branch ligada: prepare o ambiente da tarefa (o passo da worktree) antes de passá-la ao QA.")
            : (task, branch);
    }

    // A base é a de onde a branch foi cortada, gravada ao lado da worktree; o motor não adivinha contra qual branch comparar.
    private string BaseOf(string projectId, string branch, string? baseOverride)
    {
        if (!string.IsNullOrWhiteSpace(baseOverride))
        {
            var chosen = baseOverride.Trim();
            return GitChangeReader.IsSafeRef(chosen) ? chosen : throw new EngineException(ProtocolErrorCodes.InvalidParams, "'base' não é uma referência válida (branch, tag ou commit).");
        }
        var record = environments.RecordOf(projectId, branch);
        if (record?.BaseCommit is { Length: > 0 } commit) return commit;
        if (record?.Base is { Length: > 0 } recorded && recorded != $"refs/heads/{branch}" && GitChangeReader.IsSafeRef(recorded)) return recorded;
        throw new EngineException(HandoffErrors.NoBase, "O Spock não achou de onde esta branch foi cortada (o registro da worktree é antigo): informe 'base', a referência contra a qual comparar.");
    }

    private async Task<(HandoffRouteMap Map, IReadOnlyList<ChangedSurface> Changed)> DetectScreensAsync(
        string projectId, string root, HandoffFrontend frontend, ChangeSet changes, bool uncommitted, CancellationToken ct)
    {
        if (!frontend.Present)
            return (new HandoffRouteMap(false, "Sem frontend: o projeto não declara pacote de interface, então não há mapa de telas a ler.", 0, 0, false), []);
        if (changes.Files.Count == 0)
            return (new HandoffRouteMap(false, "A branch não tem alteração contra a base: não há o que mapear.", 0, 0, false), []);

        var map = await routes.ReadAsync(root, projectId, ct);
        if (!map.Available) return (new HandoffRouteMap(false, map.Reason, 0, 0, false), []);

        var selection = RegressionSelector.Select(map.Items, changes.Files, lineAccurate: !uncommitted, plan: null);
        var pages = map.Items.Count(item => item.Kind is SurfaceKinds.Page or SurfaceKinds.Redirect);
        var endpoints = map.Items.Count(item => item.Kind == SurfaceKinds.Endpoint);
        return (new HandoffRouteMap(true, null, pages, endpoints, !uncommitted), selection.Changed);
    }

    private IReadOnlyList<string> BriefCriteria(string? briefPath)
    {
        if (briefPath is null || !fs.FileExists(briefPath)) return [];
        try
        {
            var text = fs.ReadAllText(briefPath);
            return ItemCriteriaReader.Read(text.Length > MaxBriefChars ? text[..MaxBriefChars] : text).Items;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static List<string> Limitations(
        ChangeSet changes, bool uncommitted, HandoffRouteMap routeMap, IReadOnlyList<HandoffScreen> screens, TaskCriteria ticket, IReadOnlyList<string> brief,
        IReadOnlyList<HandoffScenario> scenarios, PipelineTask? task, string? key)
    {
        var limits = new List<string>
        {
            "Tudo aqui é leitura do git, de arquivos de modelo e do texto do ticket: nenhum modelo foi chamado e nada foi executado. Os cenários são sugestões; só o plano que a pessoa aprovar roda.",
            "Cenário de critério é o texto que a pessoa escreveu: o Spock não o transforma em passos. Só a abertura de uma tela detectada entra no rascunho do plano."
        };
        if (!routeMap.Available && routeMap.Reason is { } reason) limits.Add($"Sem mapa de telas: {reason}");
        else if (screens.Count == 0) limits.Add("O diff não toca nenhuma tela do mapa de rotas: o motor não aponta tela e não inventa uma.");
        if (uncommitted)
            limits.Add("A worktree tem alterações sem commit: só o que está commitado na branch entra no diff, e o mapa de rotas é lido da pasta de trabalho, então as telas aparecem como relacionadas (sem apontar a linha).");
        if (screens.Any(screen => screen.Param)) limits.Add("Telas com parâmetro no caminho (/pedidos/:id) ficam fora do rascunho: abri-las pede escolher um registro.");
        if (ticket.Items.Count == 0 && brief.Count == 0)
            limits.Add(key is null
                ? "A branch não traz a chave de um item: sem critérios de aceite do ticket, os cenários vêm só das rotas."
                : $"Sem critérios de aceite para {key}: {ticket.Note ?? "o pedido ao agente também não traz uma seção de critérios"}. Os cenários vêm só das rotas.");
        else if (ticket.Items.Count == 0 && ticket.Note is { } note) limits.Add($"Critérios do ticket: {note}");
        if (scenarios.Count >= HandoffLimits.MaxScenarios) limits.Add($"Só os primeiros {HandoffLimits.MaxScenarios} cenários foram listados.");
        if (task is null) limits.Add("Sem tarefa do ciclo ligada a esta branch: o passo de QA não aparece na tarefa.");
        limits.Add("O que está publicado em desenvolvimento ou homologação o Spock não prova: só o ambiente local roda o código da worktree.");
        limits.AddRange(changes.Limitations.Where(item => !item.StartsWith("Revisão de branch", StringComparison.Ordinal)));
        return limits;
    }
}
