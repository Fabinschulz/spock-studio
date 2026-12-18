using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Mariliz.Application.GitIgnore;
using Mariliz.Application.Intelligence;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Repositories;

/// <summary>
/// Orquestra, em passos pequenos e nomeados, o que antes a pessoa fazia à mão: achar o repositório, clonar se não houver cópia,
/// escolher e atualizar a base, e entregar uma worktree isolada com o contrato para o agente. Cada passo é de outra classe; esta só
/// decide a ordem, devolve o que falta decidir e registra o que fez. Quem cria a worktree é o <see cref="TaskEnvironmentService"/>:
/// não há um segundo mecanismo de execução.
///
/// <para>Garantias: a pasta original da pessoa nunca é escrita (a tarefa parte de um commit buscado e roda noutra pasta; um
/// retrato da pasta antes e depois prova); nada é descartado, redefinido ou forçado; sem decisão da pessoa, nenhuma base ambígua é
/// escolhida; repetir a preparação devolve o mesmo ambiente.</para>
/// </summary>
public sealed class RepositoryPreparationService(
    WorkspaceAuthorizer workspace, RepositoryDiscovery discovery, LocalRepositoryInspector inspector, ManagedCloneService clones,
    BaseBranchLister lister, BaseFreshness freshness, TaskEnvironmentService tasks, IProjectFilesFactory files, GitExecutor git,
    string dataRoot, IAuditLog? audit = null, IndexFreshnessChecker? indexFreshness = null, WorktreeExtras? extras = null,
    HarnessVersioningChecker? harnessVersioning = null, HarnessCarryService? intelligence = null, GitIgnoreTaskService? gitIgnore = null)
{
    // O contrato escrito no começo do pedido ocupa até 1.500 caracteres; o resto fica para a pessoa.
    public const int MaxBriefChars = TaskEnvironmentService.MaxBriefChars - 1_500;
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> RepositoryGates = new(StringComparer.OrdinalIgnoreCase);

    public async Task<PreparationOutcome> PrepareAsync(PrepareRequest request, CancellationToken ct)
    {
        if (!TaskEnvironmentService.IsTaskBranch(request.WorkBranch))
            throw new ParamException($"A branch da tarefa precisa ter o formato {TaskEnvironmentService.BranchFormat}.");
        var brief = request.Brief.Replace("\r\n", "\n").Trim();
        if (brief.Length is 0 or > MaxBriefChars)
            throw new ParamException($"O pedido ao agente precisa ter entre 1 e {MaxBriefChars} caracteres.");

        var steps = new List<PreparationStep>();
        var resolution = await discovery.ResolveAsync(request.Target, ct);

        switch (resolution.State)
        {
            case ResolutionStates.Unavailable:
                steps.Add(new("locate", "Localizar o projeto", StepStatuses.Failed, resolution.Reason));
                return Stopped(PreparationStates.Blocked, resolution, resolution.Code, resolution.Reason, steps);
            case ResolutionStates.NeedsChoice:
                steps.Add(new("locate", "Localizar o projeto", StepStatuses.Warning, "Há mais de uma possibilidade."));
                return new PreparationOutcome(PreparationStates.NeedsDecision, null, resolution,
                    new PreparationDecision("REPO_CHOOSE_PROJECT", "Qual destes é o projeto da tarefa?",
                        [.. resolution.Candidates.Select(c => new PreparationOption(c.ProjectId, c.Remote is null ? c.DisplayName : $"{c.DisplayName} ({c.Remote})"))]),
                    null, resolution.Reason, steps);
            case ResolutionStates.NeedsRepository:
                steps.Add(new("locate", "Localizar o projeto", StepStatuses.Warning, resolution.Reason));
                return Stopped(PreparationStates.NeedsRepository, resolution, null, resolution.Reason, steps);
        }

        string projectId;
        var kind = resolution.Source == ResolutionSources.Clone ? WorkspaceKinds.Clone : WorkspaceKinds.Local;
        if (resolution.State == ResolutionStates.ToClone)
        {
            var remote = RepositoryRemoteParser.Parse(resolution.RemoteUrl);
            ManagedClone clone;
            try
            {
                clone = await clones.EnsureAsync(remote, ct);
            }
            catch (EngineException error)
            {
                steps.Add(new("clone", "Baixar o repositório", StepStatuses.Failed, error.Message));
                return Stopped(PreparationStates.Blocked, resolution, error.Code, error.Message, steps);
            }

            if (workspace.Authorize(clone.Root).Project is not { } authorized)
            {
                steps.Add(new("clone", "Baixar o repositório", StepStatuses.Failed, "O clone não pôde ser aberto como projeto."));
                return Stopped(PreparationStates.Blocked, resolution, RepositoryErrorCodes.CloneFailed, "O clone foi feito, mas a pasta não pôde ser aberta como projeto.", steps);
            }
            projectId = authorized.ProjectId;
            kind = WorkspaceKinds.Clone;
            var mode = clone.Partial ? " em modo parcial (o histórico inteiro, sem o conteúdo dos arquivos antigos; os que a tarefa usar são baixados na hora)" : "";
            steps.Add(new("clone", "Baixar o repositório", StepStatuses.Done, clone.Created ? $"Clonado {remote.FullName}{mode}." : $"Cópia de {remote.FullName} já existia; reaproveitada."));
            if (clone.Created) Record(AuditActions.RepositoryCloned, new JsonObject { ["repository"] = remote.CloneUrl, ["authenticated"] = clone.Authenticated, ["credentialSource"] = clone.CredentialSource, ["partial"] = clone.Partial });
            if (clone.HasSubmodules && !request.Submodules)
                steps.Add(new("submodules", "Submódulos", StepStatuses.Warning,
                    "O repositório declara submódulos e o Spock não os baixa, por segurança: eles podem vir de outro servidor e ninguém os pediu. A tarefa os vê vazios; se precisar deles, baixe-os você mesmo na pasta da tarefa depois de conferir de onde vêm."));
            if (clone.UsesLfs && !request.Lfs)
                steps.Add(new("lfs", "Arquivos grandes (LFS)", StepStatuses.Warning,
                    "O repositório usa Git LFS e o Spock baixa só os ponteiros, não os arquivos grandes: na tarefa eles aparecem como textos curtos. Se precisar do conteúdo, rode git lfs pull na pasta da tarefa."));
        }
        else
        {
            projectId = resolution.ProjectId!;
            steps.Add(new("locate", "Localizar o projeto", StepStatuses.Done, resolution.RemoteUrl is null ? resolution.DisplayName : $"{resolution.DisplayName} ({resolution.Remote})"));
        }

        var root = workspace.RequireRoot(projectId);

        // Retomada: um ambiente que já existe volta como está (e com o pedido atualizado). Retomar nunca troca a base de um trabalho em andamento.
        var existing = await tasks.StatusAsync(projectId, request.WorkBranch, ct);
        var warnings = new List<string>();
        if (existing.State == "ready" && tasks.RecordOf(projectId, request.WorkBranch) is { } record)
        {
            steps.Add(new("resume", "Retomar o ambiente", StepStatuses.Done, "O ambiente desta tarefa já existia; foi reaproveitado."));
            // Baixar de novo mexeria no que a tarefa já fez (um submódulo volta ao commit fixado), então numa retomada não se baixa nada.
            if (request.Submodules)
                steps.Add(new("submodules", "Baixar os submódulos", StepStatuses.Skipped, "O ambiente já existia: os submódulos não são baixados numa retomada, para não mexer no que a tarefa já fez."));
            if (request.Lfs)
                steps.Add(new("lfs", "Baixar os arquivos grandes (LFS)", StepStatuses.Skipped, "O ambiente já existia: os arquivos grandes não são baixados numa retomada. Rode git lfs pull na pasta da tarefa se precisar."));
            var resumed = Describe(projectId, kind, record, existing.WorktreePath!,
                existing.BriefPath ?? Path.Combine(TaskEnvironmentService.EnvironmentFolder(dataRoot, projectId, request.WorkBranch), "pedido-ao-agente.md"), request.WorkBranch, created: false, null, BaseFreshnessKinds.Resumed, warnings,
                intelligence: record.Intelligence);
            var env = await tasks.PrepareAsync(projectId, request.WorkBranch, WorkspaceContract.Render(resumed, workspace.DisplayNameOf(projectId)) + brief, null, ct);
            return Ready(resumed with { Created = false, BriefPath = env.BriefPath ?? resumed.BriefPath }, resolution, steps);
        }

        // A pasta original: o que ela é agora, e o retrato que prova que nada mudou ao final.
        var originalState = await inspector.InspectAsync(root, ct);
        var protection = kind == WorkspaceKinds.Local ? await ProtectionAsync(root, ct) : null;
        var originalTree = originalState.Tree is { } tree ? new OriginalTreeState(originalState.Branch, tree.Clean, tree.Staged + tree.Modified + tree.Conflicted, tree.Untracked) : null;
        if (originalTree is { Clean: false } && kind == WorkspaceKinds.Local)
            warnings.Add($"A pasta original tem alterações ainda não commitadas ({originalTree.Changed + originalTree.Untracked} arquivo(s)). Elas continuam intactas e não fazem parte da tarefa, que parte do commit da base.");

        // Base.
        // As branches de outras tarefas do Spock só entram quando a pessoa pediu uma delas: é assim que uma tarefa se empilha sobre um PR ainda aberto.
        var available = await lister.ListAsync(root, ct, includeTasks: !string.IsNullOrWhiteSpace(request.BaseBranch));
        var choice = BaseBranchPolicy.Choose(available, request.BaseBranch);
        string? stale = null;
        if (choice is { State: BaseChoiceStates.Chosen, Source: BaseSources.Default })
        {
            var preferred = await lister.PreferContainingAsync(root, choice.Name!, ct);
            if (preferred != choice.Name)
            {
                stale = choice.Name;
                choice = choice with { Name = preferred };
            }
        }
        if (choice.State != BaseChoiceStates.Chosen)
        {
            if (available.Count == 0)
            {
                steps.Add(new("base", "Escolher a branch-base", StepStatuses.Failed, "O repositório não tem nenhuma branch com commits."));
                return Stopped(PreparationStates.Blocked, resolution, RepositoryErrorCodes.BaseUnknown, "O repositório não tem nenhuma branch com commits para servir de base.", steps);
            }
            var invalid = choice.State == BaseChoiceStates.Invalid;
            var message = invalid ? $"A branch '{choice.Name}' não existe neste repositório." : "Não encontrei develop, master nem main. Escolha qual branch é a base da tarefa.";
            steps.Add(new("base", "Escolher a branch-base", StepStatuses.Warning, message));
            return new PreparationOutcome(PreparationStates.NeedsDecision, null, resolution,
                new PreparationDecision(invalid ? RepositoryErrorCodes.BaseInvalid : RepositoryErrorCodes.BaseUnknown, "Qual branch deve ser a base da tarefa?",
                    [.. choice.Available.Select(name => new PreparationOption(name, name))]),
                null, message, steps);
        }
        var baseBranch = choice.Name!;
        if (baseBranch.StartsWith(TaskEnvironmentService.BranchPrefix, StringComparison.Ordinal))
            warnings.Add($"Esta tarefa parte da branch de outra tarefa ({baseBranch}), que ainda pode mudar. O PR dela é aberto contra {baseBranch}; depois que essa for mesclada, aponte o PR para a branch principal.");
        steps.Add(new("base", "Escolher a branch-base", StepStatuses.Done,
            choice.Source == BaseSources.Explicit ? $"{baseBranch} (escolhida por você)."
            : stale is not null ? $"{baseBranch} ({stale} está parada dentro de {baseBranch}: a tarefa parte da mais recente)."
            : $"{baseBranch} (develop, depois master, depois main)."));

        // Atualização: só referências remotas mudam; nenhuma branch local nem árvore de trabalho é tocada.
        var gate = RepositoryGates.GetOrAdd(root, _ => new SemaphoreSlim(1, 1));
        BaseState state;
        string baseFreshness;
        await gate.WaitAsync(ct);
        try
        {
            var fetch = request.Fetch
                ? await freshness.FetchAsync(root, baseBranch, ct)
                : new FetchOutcome(FetchStates.Skipped, null, "A consulta ao servidor não foi pedida.");
            baseFreshness = fetch.State switch { FetchStates.Fetched => BaseFreshnessKinds.Fetched, FetchStates.Failed => BaseFreshnessKinds.Offline, _ => BaseFreshnessKinds.Skipped };
            steps.Add(new("fetch", "Atualizar a base", fetch.State == FetchStates.Failed ? StepStatuses.Warning : fetch.State == FetchStates.Skipped ? StepStatuses.Skipped : StepStatuses.Done,
                fetch.State == FetchStates.Fetched ? $"Versão mais recente de {baseBranch} buscada do servidor." : fetch.Reason));
            if (fetch.State == FetchStates.Failed)
                warnings.Add($"Não consegui atualizar a base ({fetch.Reason}). A tarefa parte da última versão de {baseBranch} que este computador conhece.");
            state = await freshness.ReadAsync(root, baseBranch, ct);
        }
        finally
        {
            gate.Release();
        }

        var source = SourceOf(state, request.BaseSource);
        if (source is null)
        {
            var detail = $"A branch {baseBranch} deste computador tem {state.Ahead} commit(s) que o servidor não tem" + (state.Behind > 0 ? $" e está {state.Behind} commit(s) atrás dele." : ".");
            steps.Add(new("base-source", "Conferir a base", StepStatuses.Warning, detail));
            return new PreparationOutcome(PreparationStates.NeedsDecision, null, resolution,
                new PreparationDecision(RepositoryErrorCodes.BaseLocalAhead, "De qual versão da base a tarefa deve partir?",
                    [new PreparationOption(BaseSourceChoices.Remote, $"A do servidor (origin/{baseBranch}); seus commits locais ficam fora da tarefa"),
                     new PreparationOption(BaseSourceChoices.Local, $"A deste computador ({baseBranch}), com os commits que ainda não foram enviados")]),
                RepositoryErrorCodes.BaseLocalAhead, detail, steps);
        }

        var useRemote = source == BaseSourceChoices.Remote;
        if (!useRemote && state.Relation is BaseRelations.Ahead or BaseRelations.Diverged)
            warnings.Add($"A tarefa parte da {baseBranch} deste computador, que tem {state.Ahead} commit(s) ainda não enviados ao servidor.");
        if (useRemote && state.Relation is BaseRelations.Ahead or BaseRelations.Diverged)
            warnings.Add($"A tarefa parte de origin/{baseBranch}; os {state.Ahead} commit(s) locais de {baseBranch} não fazem parte dela.");
        if (useRemote && state.Relation == BaseRelations.Behind)
            steps.Add(new("freshness", "Conferir a base", StepStatuses.Done, $"Sua {baseBranch} local está {state.Behind} commit(s) atrás do servidor; ela não foi alterada e a tarefa parte da versão do servidor."));

        var baseRef = useRemote ? $"refs/remotes/origin/{baseBranch}" : $"refs/heads/{baseBranch}";
        var baseCommit = useRemote ? state.RemoteCommit : state.LocalCommit;
        var taskBase = new TaskBase(baseRef, baseBranch, kind, resolution.RemoteUrl);

        // Clone parcial: os arquivos da base chegam agora, antes de qualquer branch ou pasta. Sem rede, a preparação para aqui e nada é criado.
        if (kind == WorkspaceKinds.Clone && baseCommit is not null && RepositoryRemoteParser.TryParse(resolution.RemoteUrl, out var cloneRemote, out _))
        {
            try
            {
                await clones.HydrateAsync(cloneRemote!, root, baseCommit, ct);
            }
            catch (EngineException error)
            {
                steps.Add(new("files", "Baixar os arquivos da base", StepStatuses.Failed, error.Message));
                return Stopped(PreparationStates.Blocked, resolution, error.Code, error.Message, steps);
            }
        }

        var index = await CheckIndexAsync(projectId, root, baseCommit, steps, warnings, ct);
        var persist = request.PersistIntelligence && intelligence is not null;
        var versioning = await CheckHarnessAsync(root, baseRef, baseBranch, persist, steps, warnings, ct);

        // A worktree, com o contrato no começo do pedido.
        var folder = TaskEnvironmentService.EnvironmentFolder(dataRoot, projectId, request.WorkBranch);
        var predicted = Describe(projectId, kind, new TaskEnvironmentRecord(request.WorkBranch, baseRef, DateTimeOffset.UtcNow, projectId, baseBranch, baseCommit, kind, resolution.RemoteUrl),
            Path.Combine(folder, "worktree"), Path.Combine(folder, "pedido-ao-agente.md"), request.WorkBranch, created: true, originalTree, baseFreshness, warnings, detectHarness: false, versioning: versioning) with { Index = index };
        TaskEnvironment created;
        try
        {
            created = await tasks.PrepareAsync(projectId, request.WorkBranch, WorkspaceContract.Render(predicted, workspace.DisplayNameOf(projectId)) + brief, taskBase, ct);
        }
        catch (EngineException error)
        {
            steps.Add(new("workspace", "Preparar o ambiente isolado", StepStatuses.Failed, error.Message));
            return Stopped(PreparationStates.Blocked, resolution, error.Code, error.Message, steps);
        }
        steps.Add(new("workspace", "Preparar o ambiente isolado", StepStatuses.Done,
            created.Created ? $"Branch {request.WorkBranch} criada a partir de {baseBranch}, numa pasta separada." : "O ambiente já existia; foi reaproveitado."));

        // Só o que a pessoa pediu, e só na pasta da tarefa (que acabou de ser criada): a original não é tocada.
        if (created.Created && extras is not null)
        {
            if (request.Submodules) steps.Add(await extras.SubmodulesAsync(created.WorktreePath!, ct));
            if (request.Lfs) steps.Add(await extras.LfsAsync(created.WorktreePath!, ct));
        }

        // A inteligência do projeto vai para a branch da tarefa, num commit só dela: é o que faz o PR entregar o Harness e o MCP ao time.
        // Só na criação: uma retomada já tem o que o agente fez em cima, e o que foi levado fica no registro do ambiente.
        IntelligenceCarry? carried = null;
        if (created.Created && persist)
        {
            carried = await intelligence!.CarryAsync(root, created.WorktreePath!, ct);
            if (carried.State != CarryStates.NotApplied)
            {
                steps.Add(CarryStep(carried));
                if (carried.State is CarryStates.Failed or CarryStates.Uncommitted) warnings.Add(carried.Message);
                tasks.RecordIntelligence(projectId, request.WorkBranch, carried);
            }
        }

        // O .gitignore da branch da tarefa cobre o que as stacks geram: só na criação, e só na pasta da tarefa. Vem depois da inteligência para
        // somar ao bloco que ela já pôs, e antes de o agente rodar qualquer build.
        if (created.Created && gitIgnore is not null)
        {
            if (await gitIgnore.EnsureAsync(created.WorktreePath!, ct) is { } ignore)
            {
                steps.Add(ignore);
                if (ignore.Status == StepStatuses.Warning && ignore.Detail is not null) warnings.Add(ignore.Detail);
            }
        }

        // A prova de que o original não mudou.
        if (protection is not null)
        {
            var after = await ProtectionAsync(root, ct);
            var intact = after == protection;
            steps.Add(new("protect", "Conferir a pasta original", intact ? StepStatuses.Done : StepStatuses.Failed,
                intact ? "A pasta original não foi alterada." : "A pasta original mudou durante a preparação. Confira o que mudou antes de continuar."));
            if (!intact) warnings.Add("A pasta original mudou durante a preparação (por você ou por outro programa). O Spock não escreve nela.");
        }

        var finalRecord = tasks.RecordOf(projectId, request.WorkBranch)
            ?? new TaskEnvironmentRecord(request.WorkBranch, baseRef, DateTimeOffset.UtcNow, projectId, baseBranch, baseCommit, kind, resolution.RemoteUrl);
        var workspaceInfo = Describe(projectId, kind, finalRecord, created.WorktreePath!, created.BriefPath!, request.WorkBranch, created.Created, originalTree, baseFreshness, warnings, versioning: versioning, intelligence: carried) with { Index = index };
        // O contrato foi escrito antes da criação; com o que foi levado, o pedido ao agente passa a dizer onde está a inteligência e como ela entra no PR.
        if (carried is { State: not CarryStates.NotApplied })
            await tasks.PrepareAsync(projectId, request.WorkBranch, WorkspaceContract.Render(workspaceInfo, workspace.DisplayNameOf(projectId)) + brief, null, ct);
        Record(AuditActions.RepositoryPrepared, new JsonObject
        {
            ["projectId"] = projectId, ["kind"] = kind, ["repository"] = resolution.RemoteUrl, ["baseBranch"] = baseBranch, ["baseCommit"] = workspaceInfo.BaseCommit,
            ["workBranch"] = request.WorkBranch, ["workspaceId"] = workspaceInfo.WorkspaceId, ["fetch"] = baseFreshness, ["created"] = created.Created,
            ["submodules"] = request.Submodules, ["lfs"] = request.Lfs
        });
        return Ready(workspaceInfo, resolution, steps);
    }

    // Só lê. Índice de outro commit não é erro da tarefa: vira aviso para o agente conferir o arquivo, sem reindexar nada.
    private async Task<IndexFreshness?> CheckIndexAsync(
        string projectId, string root, string? baseCommit, List<PreparationStep> steps, List<string> warnings, CancellationToken ct)
    {
        if (indexFreshness is null) return null;
        var index = await indexFreshness.CheckAsync(projectId, root, baseCommit, ct);
        steps.Add(new("index", "Conferir o índice do projeto", index.State switch
        {
            IndexStates.Current => StepStatuses.Done,
            IndexStates.Unknown => StepStatuses.Skipped,
            _ => StepStatuses.Warning
        }, index.Message));
        if (index.State is not (IndexStates.Current or IndexStates.Unknown)) warnings.Add(index.Message);
        return index;
    }

    // Só lê: o que o Configurar aplicou na pasta do projeto e ninguém commitou não existe na worktree (cortada do commit da base).
    // É aviso, não bloqueio: o ambiente é criado, mas a pessoa fica sabendo que o agente vai parar e o que fazer. Nada é copiado.
    private async Task<HarnessVersioning?> CheckHarnessAsync(
        string root, string baseRef, string baseBranch, bool willCarry, List<PreparationStep> steps, List<string> warnings, CancellationToken ct)
    {
        if (harnessVersioning is null) return null;
        var result = await harnessVersioning.CheckAsync(root, baseRef, baseBranch, ct);
        switch (result.State)
        {
            case HarnessVersioningStates.Versioned:
                steps.Add(new("harness", "Conferir o Harness na base", StepStatuses.Done, result.Message));
                break;
            case HarnessVersioningStates.Missing when willCarry:
                steps.Add(new("harness", "Conferir o Harness na base", StepStatuses.Done,
                    $"O Harness do Spock ainda não está em {baseBranch}: o Spock o leva para a branch da tarefa, num commit à parte."));
                break;
            case HarnessVersioningStates.Missing:
                steps.Add(new("harness", "Conferir o Harness na base", StepStatuses.Warning, result.Message));
                warnings.Add(result.Message);
                break;
            case HarnessVersioningStates.Unknown:
                steps.Add(new("harness", "Conferir o Harness na base", StepStatuses.Skipped, result.Message));
                break;
        }
        return result;
    }

    /// <summary>As branches que podem servir de base e a que a regra escolheria; só lê as referências que o repositório já tem.</summary>
    public Task<BaseBranchOptions> BasesAsync(string projectId, CancellationToken ct) => lister.ListOptionsAsync(workspace.RequireRoot(projectId), ct);

    private PreparedWorkspace Describe(
        string projectId, string kind, TaskEnvironmentRecord record, string worktree, string brief, string workBranch, bool created,
        OriginalTreeState? tree, string freshnessKind, IReadOnlyList<string> warnings, bool detectHarness = true, HarnessVersioning? versioning = null,
        IntelligenceCarry? intelligence = null)
    {
        var baseRef = record.Base;
        var shortRef = baseRef.StartsWith("refs/remotes/", StringComparison.Ordinal) ? baseRef["refs/remotes/".Length..] : baseRef.StartsWith("refs/heads/", StringComparison.Ordinal) ? baseRef["refs/heads/".Length..] : baseRef;
        return new PreparedWorkspace(
            Path.GetFileName(TaskEnvironmentService.EnvironmentFolder(dataRoot, projectId, workBranch)), record.Kind ?? kind, projectId, record.RepositoryUrl,
            record.BaseBranch ?? shortRef, shortRef, record.BaseCommit, workBranch, worktree, brief, created, tree, freshnessKind,
            // A pasta prevista ainda não existe (o contrato é escrito antes da criação): o Harness só é lido da pasta real.
            (detectHarness ? ProjectHarnessDetector.Detect(projectId, files.Open(worktree)) : new ProjectHarness(projectId, "absent", [], [], [], [], [], false, false, false))
                with { Versioning = versioning },
            [.. warnings], Intelligence: intelligence);
    }

    private static string? SourceOf(BaseState state, string? requested) => state.Relation switch
    {
        BaseRelations.Same or BaseRelations.Behind or BaseRelations.RemoteOnly => BaseSourceChoices.Remote,
        BaseRelations.LocalOnly => BaseSourceChoices.Local,
        BaseRelations.Ahead or BaseRelations.Diverged => requested is BaseSourceChoices.Remote or BaseSourceChoices.Local ? requested : null,
        _ => null
    };

    // HEAD, branch aberta e o que está alterado: se qualquer um mudar entre o começo e o fim, a pasta original foi tocada.
    private async Task<string> ProtectionAsync(string root, CancellationToken ct)
    {
        var head = await git.TextAsync(["rev-parse", "HEAD"], root, ct) ?? "";
        var branch = await git.TextAsync(["symbolic-ref", "--quiet", "HEAD"], root, ct) ?? "";
        var status = (await git.RunAsync(["status", "--porcelain", "--untracked-files=all", "--ignore-submodules=dirty"], root, ct)).StandardOutput;
        return $"{head}\n{branch}\n{status}";
    }

    private PreparationOutcome Ready(PreparedWorkspace workspaceInfo, RepositoryResolution resolution, List<PreparationStep> steps) =>
        new(PreparationStates.Ready, workspaceInfo, resolution, null, null, null, steps);

    private static PreparationOutcome Stopped(string state, RepositoryResolution resolution, string? code, string? message, List<PreparationStep> steps) =>
        new(state, null, resolution, null, code, message, steps);

    private static PreparationStep CarryStep(IntelligenceCarry carry)
    {
        var status = carry.State is CarryStates.Failed or CarryStates.Uncommitted || carry.Counts.Attention > 0 ? StepStatuses.Warning : StepStatuses.Done;
        var detail = $"{carry.Message} Criados: {carry.Counts.Created}; atualizados: {carry.Counts.Updated}; reaproveitados: {carry.Counts.Reused}; com atenção: {carry.Counts.Attention}.";
        return new("intelligence", "Levar a inteligência do projeto", status, detail);
    }

    private void Record(string action, JsonObject detail)
    {
        try
        {
            audit?.Record(action, detail);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Registrar não pode derrubar a preparação: o ambiente já existe e a trilha do git continua.
        }
    }
}

public static class BaseFreshnessKinds
{
    public const string Fetched = "fetched";
    public const string Offline = "offline";
    public const string Skipped = "skipped";
    public const string Resumed = "resumed";
}
