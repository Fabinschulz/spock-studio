using Mariliz.Application.Design;
using System.Text.Json.Nodes;
using Mariliz.Application.Analysis;
using Mariliz.Application.Audit;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Quality.Rules;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Quality;

/// <summary>
/// A revisão de código do próprio motor: lê o que mudou (só leitura), aplica os detectores e a análise de arquitetura, deixa os
/// juízes decidirem e guarda o resultado na pasta de dados do Spock. Nada no projeto analisado é escrito. Só o que a pessoa pede
/// vai além disso: a revisão por modelo (envia o diff e o código ao redor, sem segredos, ao provedor configurado), a conferência de critérios de
/// aceite e as verificações do projeto, que rodam comandos do próprio projeto e só com a autorização dela. O que não pôde ser
/// feito aparece como limitação no relatório, nunca como aprovação.
/// </summary>
public sealed partial class CodeReviewService(
    WorkspaceAuthorizer workspace,
    GitChangeReader git,
    IReviewStore store,
    IClock clock,
    IProjectFilesFactory filesFactory,
    IAuditLog audit,
    HarnessStatusService? harness = null,
    ContextEngine? context = null,
    ModelReviewer? modelReviewer = null,
    QualityGateRunner? gateRunner = null,
    DependencyScanner? dependencyScanner = null,
    Registry.ReviewRepeatProposer? repeats = null,
    ProjectStructureMap? structure = null,
    Mcp.WorkingCopyResolver? copies = null)
{
    public const int MaxFindings = 200;
    public const int MaxStored = 100;

    public Task<ReviewRecord> ReviewWorkingTreeAsync(string projectId, CancellationToken ct) => ReviewWorkingTreeAsync(projectId, ReviewOptions.Default, ct);

    public Task<ReviewRecord> ReviewWorkingTreeAsync(string projectId, ReviewOptions options, CancellationToken ct) =>
        ReviewWorkingTreeAsync(projectId, null, options, ct);

    /// <summary>
    /// A pasta de trabalho de uma worktree do projeto (o ambiente de uma tarefa) em lugar da pasta autorizada. O relatório continua do projeto:
    /// fica gravado com o id dele, que é por onde a entrega o encontra. Quem passa <paramref name="workingCopy"/> já provou, pelo git, que ela
    /// é worktree do mesmo repositório (<see cref="Mcp.WorkingCopyResolver"/>); esta classe não autoriza pasta nenhuma.
    /// </summary>
    public async Task<ReviewRecord> ReviewWorkingTreeAsync(string projectId, string? workingCopy, ReviewOptions options, CancellationToken ct)
    {
        var authorized = RequireRoot(projectId);
        var root = workingCopy ?? authorized;
        var changes = await git.ReadWorkingTreeAsync(root, ct);
        return await CompleteAsync(projectId, root, changes, options, clock.UtcNow, ct);
    }

    /// <summary>
    /// A revisão que o agente de uma tarefa chama: as alterações ainda não commitadas, como sempre, e, só quando a pasta está limpa, o que já foi commitado na
    /// branch, contra a base. A base é a <paramref name="explicitBase"/>, se vier (e então ela tem de existir); senão, a primeira de
    /// <paramref name="baseCandidates"/> que existe no repositório (a registrada no ambiente da tarefa e as padrão). Sem base ou sem nada commitado
    /// além dela, vale a revisão da pasta de trabalho, que sai inconclusiva por não ter o que ler. Com alteração não commitada, a base não é usada.
    /// </summary>
    /// <param name="notes">As frases que dizem de onde veio a base, para a resposta; nada é gravado no relatório além do que ele já guarda.</param>
    public async Task<ReviewRecord> ReviewWorkingTreeOrBranchAsync(string projectId, string? workingCopy, string? explicitBase, IReadOnlyList<string> baseCandidates,
        ReviewOptions options, List<string> notes, CancellationToken ct)
    {
        var authorized = RequireRoot(projectId);
        var root = workingCopy ?? authorized;
        var changes = await git.ReadWorkingTreeAsync(root, ct);
        var clean = changes.Files.Count == 0 && changes.Conflicts.Count == 0 && changes.OutsideProjectFiles == 0 && changes.HeadCommit is not null;
        if (!clean || options.Gates.Count > 0)
        {
            if (!clean && explicitBase is not null)
                notes.Add($"A base informada ({explicitBase}) não foi usada: há alterações não commitadas, e é só delas que esta revisão trata. Os commits da branch entram quando a pasta está limpa.");
            return await CompleteAsync(projectId, root, changes, options, clock.UtcNow, ct);
        }

        string? baseRef;
        if (explicitBase is not null) baseRef = explicitBase;
        else baseRef = (await git.FirstExistingAsync(root, baseCandidates, ct))?.Ref;
        if (baseRef is null)
        {
            notes.Add("A pasta de trabalho está limpa e o Spock não achou uma base para comparar os commits da branch (nem a do ambiente da tarefa, nem origin/develop, origin/master ou origin/main): informe 'base'.");
            return await CompleteAsync(projectId, root, changes, options, clock.UtcNow, ct);
        }

        // A referência de saída é o nome da branch (ou o commit, se a cabeça está solta): o nome vale em qualquer worktree do repositório, e "HEAD" não valeria.
        var branch = await git.ReadBranchAsync(root, baseRef, changes.Branch ?? changes.HeadCommit, ct);
        if (branch.Files.Count == 0 && !branch.Truncated)
        {
            notes.Add($"A pasta de trabalho está limpa e a branch não tem nada além da base {baseRef}: não há o que revisar.");
            return await CompleteAsync(projectId, root, changes, options, clock.UtcNow, ct);
        }
        notes.Add($"A pasta de trabalho está limpa: revisados os commits da branch {changes.Branch ?? changes.HeadCommit![..12]} contra a base {baseRef}" +
                  (explicitBase is null ? " (a do ambiente da tarefa ou a padrão)." : " (a informada)."));
        return await CompleteAsync(projectId, root, branch, options, clock.UtcNow, ct);
    }

    public Task<ReviewRecord> ReviewBranchAsync(string projectId, string baseRef, string? headRef, CancellationToken ct) =>
        ReviewBranchAsync(projectId, baseRef, headRef, ReviewOptions.Default, ct);

    public Task<ReviewRecord> ReviewBranchAsync(string projectId, string baseRef, string? headRef, ReviewOptions options, CancellationToken ct) =>
        ReviewBranchAsync(projectId, baseRef, headRef, null, options, ct);

    /// <summary>
    /// A revisão de uma branch. As verificações do projeto só rodam se a branch for a do ambiente de uma tarefa: <paramref name="taskWorktree"/> é a
    /// pasta desse ambiente, e ela só vale quando o git prova que é worktree do projeto, está limpa e na ponta da branch revisada. Sem isso, as
    /// verificações testariam outro estado que o do diff, e o motor recusa.
    /// </summary>
    public async Task<ReviewRecord> ReviewBranchAsync(string projectId, string baseRef, string? headRef, string? taskWorktree, ReviewOptions options, CancellationToken ct)
    {
        var root = RequireRoot(projectId);
        if (options.Gates.Count > 0 && taskWorktree is null)
            throw new EngineException("REVIEW_GATES_NOT_FOR_BRANCH", "As verificações do projeto só rodam sobre as alterações locais, ou sobre a branch de uma tarefa quando o ambiente dela é informado: a branch não está na pasta de trabalho.");
        var changes = await git.ReadBranchAsync(root, baseRef, headRef, ct);
        var gatesRoot = options.Gates.Count > 0 ? await RequireTaskWorktreeAtHeadAsync(root, taskWorktree!, changes, ct) : null;
        return await CompleteAsync(projectId, root, changes, options, clock.UtcNow, ct, gatesRoot);
    }

    // O ambiente da tarefa só serve às verificações se for worktree do projeto (provado pelo git), sem alteração fora do commit e na ponta que a revisão leu.
    private async Task<string> RequireTaskWorktreeAtHeadAsync(string authorizedRoot, string worktree, ChangeSet reviewed, CancellationToken ct)
    {
        var copy = await (copies ?? throw new EngineException("REVIEW_GATES_UNAVAILABLE", "Esta sessão do motor não confere o ambiente da tarefa.")).ResolveAsync(authorizedRoot, worktree, ct);
        if (!copy.IsTaskWorktree)
            throw new EngineException("REVIEW_TASK_WORKTREE_INVALID", "A pasta do ambiente da tarefa não é uma worktree deste projeto: as verificações não rodam nela.");
        var current = await git.ReadWorkingTreeAsync(copy.Root, ct);
        if (current.HeadCommit is null || current.HeadCommit != reviewed.HeadCommit)
            throw new EngineException("REVIEW_TASK_WORKTREE_NOT_AT_HEAD", "O ambiente da tarefa não está na ponta da branch revisada: as verificações testariam outro código que o do diff.");
        if (current.Files.Count > 0 || current.Conflicts.Count > 0)
            throw new EngineException("REVIEW_TASK_WORKTREE_DIRTY", "O ambiente da tarefa tem alterações fora de um commit: as verificações testariam algo que a revisão da branch não leu. Faça o commit ou desfaça as alterações.");
        return copy.Root;
    }

    public async Task<ReviewRecord> ReviewCommitAsync(string projectId, string commitRef, ReviewOptions options, CancellationToken ct)
    {
        var root = RequireRoot(projectId);
        // As verificações rodam na pasta de trabalho, que não é o commit: o resultado não valeria para o que foi revisado.
        if (options.Gates.Count > 0)
            throw new EngineException("REVIEW_GATES_NOT_FOR_COMMIT", "As verificações do projeto só rodam sobre as alterações locais: o commit não está na pasta de trabalho.");
        var changes = await git.ReadCommitAsync(root, commitRef, ct);
        return await CompleteAsync(projectId, root, changes, options, clock.UtcNow, ct);
    }

    /// <summary>As verificações que o projeto oferece, para a pessoa escolher quais autorizar. Só lê arquivos.</summary>
    public IReadOnlyList<GateCandidate> Gates(string projectId) => gateRunner?.Candidates(RequireRoot(projectId)) ?? [];

    public bool ModelAvailable => modelReviewer?.Available ?? false;

    public IReadOnlyList<ReviewRecord> List(string projectId, int limit = 20)
    {
        RequireRoot(projectId);
        return [.. store.List(projectId).Take(Math.Clamp(limit, 1, MaxStored))];
    }

    public ReviewRecord Detail(string projectId, string reviewId)
    {
        RequireRoot(projectId);
        if (!ReviewIds.IsValid(reviewId)) throw new EngineException("REVIEW_NOT_FOUND", "Revisão não encontrada.");
        return store.Find(projectId, reviewId) ?? throw new EngineException("REVIEW_NOT_FOUND", "Revisão não encontrada.");
    }

    private string RequireRoot(string projectId) => workspace.TryGetRoot(projectId, out var root) ? root : throw EngineErrors.ProjectNotAuthorized();

    private async Task<ReviewRecord> CompleteAsync(string projectId, string root, ChangeSet changes, ReviewOptions options, DateTimeOffset startedAt, CancellationToken ct, string? gatesRoot = null)
    {
        var reviewId = ReviewIds.New();
        var limitations = new List<string>(changes.Limitations);
        var files = filesFactory.Open(root);
        var rules = ResolveRules(files, limitations);

        // O lock se compara com a pasta de trabalho: numa branch ou num commit ela não é o que foi revisado.
        var applied = changes.Mode == ReviewModes.WorkingTree ? HarnessAppliedFiles.Read(files) : null;
        var drafts = new List<FindingDraft>(ChangeDetectors.Run(changes, applied, files));
        // O juiz de interface só existe com a decisão de design system do projeto: sem ela, a revisão é a de sempre.
        // O formato (menu, gaveta, janela, lista e formulário) vale quando a análise foi gravada com o desenho; sem ela, só o design system é cobrado.
        var design = InterfaceDecision.Read(files);
        var layout = InterfaceLayout.Read(files);
        var interfaceChecked = design is not null || layout is not null;
        if (interfaceChecked) drafts.AddRange(InterfaceDetectors.Run(changes, design, layout, files, limitations));
        // A análise de arquitetura lê a pasta de trabalho de hoje; um commit pode ser de qualquer época, então ela não vale para ele.
        var architectureNotRun = changes.Mode == ReviewModes.Commit
            ? "A análise de arquitetura lê a pasta de trabalho de hoje, não o commit revisado: ela não roda na revisão de commit."
            : ArchitectureDrafts(projectId, files, changes, drafts, limitations);

        // Só o que a pessoa pediu: modelo, critérios de aceite e verificações do projeto, cada um com o seu resultado no relatório.
        var extras = await RunExtrasAsync(projectId, root, changes, options, drafts, limitations, gatesRoot, ct);
        var findings = Build(reviewId, projectId, changes, drafts, files, rules, limitations);

        var analyzed = changes.Files.Count(file => file.Analyzable);
        var input = new JudgeInput(findings, changes.Files.Count + changes.Conflicts.Count, analyzed, changes.Truncated, limitations, architectureNotRun,
            extras.GatesRequestedNotRun, extras.OptionalRequestedNotRun, interfaceChecked);
        var judges = ReviewJudges.Evaluate(input, extras.Judges);
        var final = judges[^1];

        if (extras.Gates is null)
            limitations.Add("Nenhum comando do projeto foi executado: build, testes e lint não rodaram nesta revisão (você pode pedir e autorizar, escolhendo as verificações).");
        limitations.Add("Os detectores olham padrões nas linhas adicionadas; não seguem o fluxo dos dados nem leem código fora do diff.");
        limitations.Add(extras.ConformanceRan
            ? "As regras do Harness são texto para os agentes; o motor aplica as regras QR-* e a análise de arquitetura, e só um modelo de IA, como hipótese, conferiu se a alteração seguiu as regras e skills do Harness."
            : "As regras do Harness são texto para os agentes; o motor aplica as regras QR-* e a análise de arquitetura, e ainda não verifica cada regra do Harness (modelo de regras: Q4).");

        var consulted = Consulted(projectId);
        var finished = clock.UtcNow;
        var record = new ReviewRecord(
            ReviewContract.Version, reviewId, projectId, changes.Mode, changes.Branch, changes.Base, changes.Head, changes.HeadCommit, startedAt, finished,
            final.Verdict, Summary(final, findings, analyzed), Counts(changes, findings, analyzed), FileList(changes), findings, judges,
            [.. ReviewRules.All.Where(rule => RuleRan(rule, extras) && (rule.Judge != JudgeIds.Interface || RuleApplies(rule, design, layout))).Select(rule => rule.Id)], consulted, [.. limitations.Distinct(StringComparer.Ordinal)], NextActions(findings, gatesRan: extras.Gates is not null),
            extras.ModelRuns, extras.Requirements, extras.Gates, extras.DependencyScan, options.Origin, extras.Conformance,
            MeasureHarness(projectId, files, changes),
            changes.Mode == ReviewModes.WorkingTree ? TreeIdentity.Of(changes) : null,
            changes.Mode == ReviewModes.Commit ? null : TreeIdentity.ContentOf(changes),
            extras.Impact);

        store.Save(record);
        Prune(projectId);
        audit.Record(AuditActions.QualityReviewed, new JsonObject
        {
            ["projectId"] = projectId,
            ["reviewId"] = record.Id,
            ["mode"] = record.Mode,
            ["verdict"] = record.Verdict,
            ["files"] = record.Counts.Files,
            ["findings"] = record.Counts.Findings,
            // O que saiu do computador, em número: a lista de pacotes que a pessoa mandou consultar.
            ["packagesSent"] = record.DependencyScan is { State: DependencyScanStates.Used or DependencyScanStates.Failed } scan ? scan.Packages : 0
        });
        // Só candidatos, que esperam a decisão de uma pessoa; um erro aqui não pode estragar a revisão já gravada.
        try { repeats?.Propose(projectId); }
        catch (Exception ex) when (ex is not OperationCanceledException) { }
        return record;
    }

    // Q4: a seção rules: do arquivo de declaração é lida e conferida, e o que foi aceito vale neste relatório (gravidade e
    // modo da regra). O que foi recusado vira limitação, com o motivo. Sem a seção, as regras valem como o motor as define.
    private static RuleResolution? ResolveRules(IProjectFiles files, List<string> limitations)
    {
        var declared = ProjectRuleReader.Read(files);
        if (declared.IsEmpty) return null;
        var resolution = RuleResolver.Resolve(RuleCatalog.Canonical, declared);
        var adjusted = resolution.Rules.Where(rule => rule.Source == RuleSources.Project).ToList();
        // Sem nenhum ajuste lido (seção ilegível, ou só itens sem id), não há o que o projeto declare: ficam só os avisos abaixo.
        if (adjusted.Count > 0)
            limitations.Add($"O projeto ajustou {adjusted.Count} regra(s) em rules: no arquivo de declaração, e os ajustes valem neste relatório: {string.Join("; ", adjusted.Take(MaxRuleIssuesShown).Select(Describe))}{(adjusted.Count > MaxRuleIssuesShown ? "; ..." : "")}.");
        else if (declared.Declared.Count > 0)
            limitations.Add($"O projeto declara {declared.Declared.Count} ajuste(s) de regra em rules: no arquivo de declaração, e nenhum mudou o que o motor já define.");
        foreach (var issue in resolution.Issues.Take(MaxRuleIssuesShown))
            limitations.Add(issue.Message);
        if (resolution.Issues.Count > MaxRuleIssuesShown)
            limitations.Add($"Mais {resolution.Issues.Count - MaxRuleIssuesShown} aviso(s) sobre rules: não foram listados.");
        return resolution;
    }

    private static string Describe(ResolvedRule rule) =>
        $"{rule.Rule.Id} ({string.Join(", ", new[] { rule.SeverityOverride is null ? null : $"gravidade {rule.SeverityOverride}", rule.ModeOverride is null ? null : $"modo {rule.ModeOverride}" }.Where(part => part is not null))})";
    private const int MaxRuleIssuesShown = 5;

    // Devolve por que a análise não rodou (ou nulo). O que ela acha vale para o arquivo alterado, não para a linha: a análise
    // lê o projeto inteiro e não separa o que já existia antes da alteração.
    private static string? ArchitectureDrafts(string projectId, IProjectFiles files, ChangeSet changes, List<FindingDraft> drafts, List<string> limitations)
    {
        var changed = changes.Files.Where(file => file.Status != FileStatuses.Deleted && file.SkippedReason != SkipReasons.Generated && file.SkippedReason != SkipReasons.ThirdParty)
            .Select(file => file.Path).ToHashSet(StringComparer.Ordinal);
        if (changed.Count == 0) return "Nenhum arquivo de código alterado para a análise de arquitetura olhar.";

        ArchitectureReport report;
        try
        {
            report = ArchitectureAnalyzer.Analyze(projectId, files, DateTimeOffset.UtcNow);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            limitations.Add($"A análise de arquitetura falhou ({ex.GetType().Name}) e não entrou na revisão.");
            return "A análise de arquitetura falhou.";
        }
        if (report.DotnetProjects.Count == 0 && report.Frontends.Count == 0)
            return "Nenhum projeto .NET nem frontend reconhecido: a análise de arquitetura não se aplica a este projeto.";

        foreach (var finding in report.Findings)
        {
            // "Sem lint de camadas" e "projeto sem teste" falam do projeto, não de um arquivo alterado.
            if (finding.Code is ArchitectureFindingCodes.NoLayerLint or ArchitectureFindingCodes.UntestedProject or ArchitectureFindingCodes.UntestedFeature) continue;
            foreach (var evidence in finding.Evidence.Where(item => changed.Contains(item.Path)))
            {
                var severity = finding.Severity == ArchitectureSeverities.Warning ? QualitySeverities.Medium : QualitySeverities.Informational;
                // Uma importação que a alteração acrescentou é do diff; uma que já estava no arquivo é o estado do projeto, e vira
                // recomendação. (Medido em 80 alterações reais: sem isso o mesmo achado voltava em toda alteração que tocasse o arquivo.)
                var added = AddedImport(changes, evidence);
                if (added is { } line)
                {
                    drafts.Add(new FindingDraft(ReviewRules.Architecture, evidence.Path, line.NewNumber, ChangeDetectors.Excerpt(line.Text), EvidenceRelations.AddedLine, null,
                        $"{finding.Title}. A alteração acrescentou esta importação.", "architecture-analyzer", severity, null, finding.Code));
                    continue;
                }
                var carried = evidence.Detail is { } detail && detail.StartsWith("import ", StringComparison.Ordinal);
                drafts.Add(new FindingDraft(ReviewRules.Architecture, evidence.Path, null, evidence.Detail ?? finding.Title, EvidenceRelations.ProjectAnalysis, null,
                    carried ? $"{finding.Title}. Esta importação não está nas linhas alteradas: já existia no arquivo." : $"{finding.Title}.",
                    "architecture-analyzer", carried ? QualitySeverities.Informational : severity, null, finding.Code));
            }
        }
        return null;
    }

    // A linha adicionada que traz a importação que a análise apontou ("import <especificador>"), quando existe.
    private static DiffLine? AddedImport(ChangeSet changes, Core.Discovery.Evidence evidence)
    {
        if (evidence.Detail is not { } detail || !detail.StartsWith("import ", StringComparison.Ordinal)) return null;
        var specifier = detail["import ".Length..].Trim();
        if (specifier.Length == 0) return null;
        return changes.Files.FirstOrDefault(file => file.Path == evidence.Path)?.AddedLines
            .FirstOrDefault(line => line.NewNumber is not null && line.Text.Contains(specifier, StringComparison.Ordinal));
    }

    private List<ReviewFinding> Build(string reviewId, string projectId, ChangeSet changes, List<FindingDraft> drafts, IProjectFiles files, RuleResolution? rules, List<string> limitations)
    {
        var now = clock.UtcNow;
        var byLine = changes.Files.SelectMany(file => file.AddedLines.Where(line => line.NewNumber is not null).Select(line => ((file.Path, line.NewNumber!.Value), line.Text)))
            .GroupBy(pair => pair.Item1).ToDictionary(group => group.Key, group => group.First().Text);
        var currentLines = new Dictionary<string, string[]?>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<ReviewFinding>();
        var stale = 0;

        foreach (var draft in drafts)
        {
            var rule = ReviewRules.Find(draft.RuleId);
            var id = ReviewIds.FindingId(rule.Id, draft.Path, draft.Line, draft.Excerpt);
            if (!seen.Add(id)) continue;

            // A linha tem de existir de verdade: na pasta de trabalho, o arquivo pode ter mudado desde que o diff foi lido.
            if (changes.Mode == ReviewModes.WorkingTree && draft.Relation == EvidenceRelations.AddedLine && draft.Line is { } line
                && byLine.TryGetValue((draft.Path, line), out var original) && !LineStillExists(files, currentLines, draft.Path, line, original))
            {
                stale++;
                continue;
            }

            var onChanged = draft.Relation == EvidenceRelations.AddedLine;
            // O ajuste do projeto em rules: vale para todo achado da regra; sem ele, vale o que o detector e a regra definem.
            var adjusted = rules?.Rules.FirstOrDefault(item => item.Rule.Id == rule.Id);
            var severity = adjusted?.SeverityOverride ?? draft.Severity ?? rule.Severity;
            var confidence = draft.Confidence ?? rule.Confidence;
            var mode = adjusted?.ModeOverride ?? RuleCatalog.DefaultMode(severity, confidence);
            result.Add(new ReviewFinding(
                id, rule.Id, reviewId, projectId, draft.Path, draft.Line, draft.Line, onChanged, draft.Category ?? rule.Category,
                severity, confidence, draft.Title ?? rule.Title, Description(rule, draft),
                new FindingEvidence(draft.Excerpt, draft.Relation, Origin(draft), draft.Symbol, Consulted(draft)),
                rule.Expected, draft.Actual, draft.Suggestion ?? rule.Suggestion, null, draft.ArchitectureRule is { } code ? $"architecture:{code}" : null,
                draft.Source ?? "deterministic", draft.Detector, FindingStatuses.Open, now, mode));
        }

        if (stale > 0) limitations.Add($"{stale} achado(s) foram descartados porque o arquivo mudou enquanto a revisão rodava; revise de novo.");
        var ordered = result.OrderByDescending(finding => QualitySeverities.Rank(finding.Severity))
            .ThenBy(finding => finding.Confidence == FindingConfidences.Confirmed ? 0 : finding.Confidence == FindingConfidences.Heuristic ? 1 : 2)
            .ThenBy(finding => finding.Path, StringComparer.Ordinal).ThenBy(finding => finding.StartLine ?? 0).ToList();
        if (ordered.Count > MaxFindings)
        {
            limitations.Add($"A revisão achou {ordered.Count} pontos; os {MaxFindings} mais graves ficaram no relatório.");
            ordered = ordered[..MaxFindings];
        }
        return ordered;
    }

    private static bool LineStillExists(IProjectFiles files, Dictionary<string, string[]?> cache, string path, int line, string original)
    {
        if (!cache.TryGetValue(path, out var lines))
        {
            lines = files.ReadText(path)?.Split('\n');
            cache[path] = lines;
        }
        return lines is not null && line >= 1 && line <= lines.Length && lines[line - 1].TrimEnd('\r').Trim() == original.Trim();
    }

    private static string Description(ReviewRule rule, FindingDraft draft) =>
        draft.RuleId == ReviewRules.Architecture ? draft.Actual : $"{rule.Title}. {draft.Actual}";

    private static string Origin(FindingDraft draft) => draft.Relation switch
    {
        EvidenceRelations.ProjectAnalysis => "análise de arquitetura do projeto",
        EvidenceRelations.ChangedFile or EvidenceRelations.RemovedLines => "lista de arquivos do diff",
        _ => "linhas adicionadas no diff"
    };

    private static IReadOnlyList<string> Consulted(FindingDraft draft) => draft.Relation switch
    {
        EvidenceRelations.ProjectAnalysis => ["O projeto inteiro (a análise não separa o que já existia antes da alteração)."],
        EvidenceRelations.AddedLine => ["O diff e as linhas ao redor da alteração."],
        _ => ["A lista de arquivos alterados do diff."]
    };

    private List<string> Consulted(string projectId)
    {
        var consulted = new List<string>();
        try
        {
            if (harness is not null)
            {
                var rules = harness.Inspect(projectId).Components.Where(component => component.Kind.Equals("rule", StringComparison.OrdinalIgnoreCase) && component.State != "missing").ToList();
                consulted.Add(rules.Count == 0
                    ? "Harness: nenhuma regra aplicada neste projeto."
                    : $"Harness: {rules.Count} regra(s) presente(s); o texto delas é contexto para os agentes e não é verificado linha a linha pelo motor.");
            }
            if (context is not null)
                consulted.Add($"Contexto do projeto, versão {context.VersionOf(projectId)}.");
        }
        catch (EngineException)
        {
            consulted.Add("O contexto do projeto não pôde ser lido nesta revisão.");
        }
        return consulted;
    }

    private static ReviewCounts Counts(ChangeSet changes, IReadOnlyList<ReviewFinding> findings, int analyzed)
    {
        var graded = findings.Where(finding => RuleCatalog.ModeOf(finding) != RuleModes.Informative).ToList();
        return new ReviewCounts(
            changes.Files.Count + changes.Conflicts.Count, analyzed, findings.Count,
            graded.Count(finding => finding.Confidence == FindingConfidences.Confirmed),
            graded.Count(finding => finding.Confidence != FindingConfidences.Confirmed),
            findings.Count - graded.Count,
            QualitySeverities.All.ToDictionary(severity => severity, severity => findings.Count(finding => finding.Severity == severity)));
    }

    private static List<ReviewFile> FileList(ChangeSet changes) =>
    [
        .. changes.Files.Select(file => new ReviewFile(file.Path, file.OldPath, file.Status, file.Added, file.Removed, file.Analyzable, file.SkippedReason)),
        .. changes.Conflicts.Select(path => new ReviewFile(path, null, FileStatuses.Conflicted, 0, 0, false, SkipReasons.Conflict))
    ];

    // Falha de leitura não estraga a revisão: sem medida, a linha do relatório diz "não medido".
    private static Conformance.ProjectHarnessReport? MeasureHarness(string projectId, IProjectFiles files, ChangeSet changes)
    {
        try
        {
            return Conformance.ProjectHarnessReport.Measure(TaskEnvironments.ProjectHarnessDetector.Detect(projectId, files), FileList(changes));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string Summary(JudgeResult final, IReadOnlyList<ReviewFinding> findings, int analyzed)
    {
        var head = final.Verdict switch
        {
            ReviewVerdicts.Approved => "Aprovada",
            ReviewVerdicts.ApprovedWithWarnings => "Aprovada com ressalvas",
            ReviewVerdicts.Rejected => "Reprovada",
            ReviewVerdicts.Inconclusive => "Inconclusiva",
            _ => "Não executada"
        };
        return $"{head}: {final.Reason} {(analyzed == 1 ? "1 arquivo analisado" : $"{analyzed} arquivos analisados")}, {(findings.Count == 1 ? "1 achado" : $"{findings.Count} achados")}.";
    }

    private static List<string> NextActions(IReadOnlyList<ReviewFinding> findings, bool gatesRan)
    {
        var actions = new List<string>();
        foreach (var finding in findings.Where(ReviewJudges.IsBlocking).Take(5))
            actions.Add(Where(finding) is { Length: > 0 } where ? $"Corrija antes de seguir: {finding.Title} em {where}." : $"Corrija antes de seguir: {finding.Title}.");
        var warnings = findings.Count(finding => RuleCatalog.ModeOf(finding) == RuleModes.Warning);
        if (warnings > 0) actions.Add($"Confira {(warnings == 1 ? "1 ponto" : $"{warnings} pontos")} que o motor não consegue provar sozinho.");
        // Se as verificações rodaram, o resultado delas já está no relatório: o aviso de que nada foi executado seria falso.
        if (!gatesRan) actions.Add("Rode o build e os testes do projeto: o Spock não os executou nesta revisão.");
        return actions;
    }

    // Um achado do projeto inteiro (a verificação que falhou) tem a pasta "." como caminho: dizer "em ." não aponta lugar nenhum.
    private static string Where(ReviewFinding finding) =>
        finding.Path is "." or "" ? "" : finding.StartLine is { } line ? $"{finding.Path}:{line}" : finding.Path;

    private void Prune(string projectId)
    {
        foreach (var old in store.List(projectId).Skip(MaxStored)) store.Delete(projectId, old.Id);
    }
}
