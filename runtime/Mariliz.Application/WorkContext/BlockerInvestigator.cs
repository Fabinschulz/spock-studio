using Mariliz.Application.Engineering;
using Mariliz.Application.Integrations;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.WorkContext;

/// <summary>
/// Responde "o que está impedindo?" cruzando o contexto do trabalho com o que cada fonte registrou: documentos do projeto, o pull
/// request da branch, a tarefa e as validações do Harness. Só lê e nunca inventa: um item sempre carrega a evidência de onde veio, e
/// uma fonte que não pôde ser lida aparece como lacuna, não como "sem bloqueios". Riscos, pendências e bloqueios confirmados ficam
/// em categorias separadas. O impacto é uma regra escrita (categoria, mais um degrau quando o item depende de alguém de fora), não
/// uma estimativa.
/// </summary>
public sealed class BlockerInvestigator(
    WorkspaceAuthorizer workspace,
    WorkContextService context,
    BlockerDocumentScanner documents,
    IntegrationHub? integrations,
    HarnessEvalService? harnessEvals)
{
    public const int MaxItems = 30;
    public const int MaxProjectItemsInWork = 8;
    public const int MaxChecks = 8;

    private static readonly string[] ExternalWords = ["cliente", "client", "stakeholder", "fornecedor", "terceiro", "externo", "externa", "external", "negocio", "produto"];
    private static readonly string[] BlockedWords = ["blocked", "bloqueado", "bloqueada", "impedido", "impedida", "impediment"];
    private static readonly string[] FailedChecks = ["failure", "timed_out", "action_required", "startup_failure"];

    public async Task<BlockerReport> InvestigateAsync(string projectId, CancellationToken ct)
    {
        var root = workspace.RequireRoot(projectId);
        var work = await context.ReadAsync(projectId, ct);
        var items = new List<BlockerItem>();
        var sources = new List<BlockerSource>();
        var limitations = new List<string>();

        sources.Add(work.Git is not null
            ? new BlockerSource(BlockerSources.Context, "Contexto do git", SourceStates.Consulted, work.Git.Branch is null ? "Sem branch (commit solto)" : $"Branch {work.Git.Branch}", 0)
            : new BlockerSource(BlockerSources.Context, "Contexto do git", SourceStates.Unavailable, work.Gaps.FirstOrDefault()?.Message, 0));

        ct.ThrowIfCancellationRequested();
        items.AddRange(FromDocuments(root, work, sources, limitations));
        items.AddRange(FromPullRequest(work, sources));
        items.AddRange(FromTasks(projectId, work, sources));
        items.AddRange(FromHarness(projectId, sources));
        items.AddRange(FromGaps(work));

        var counts = Count(items);
        var (shown, other) = Limit(items, work.Scope);
        if (work.PullRequest is not null || work.Task is not null)
            limitations.Add("O pull request e a tarefa vêm da última sincronização, não de uma leitura ao vivo; a data de cada um está na evidência.");
        // A sincronização guarda só a contagem de comentários de revisão: nem o texto, nem o autor, nem se a conversa foi resolvida. Dizer
        // "sem comentários pendentes" seria inventar; o relatório diz o que não leu.
        if (work.PullRequest is not null)
            limitations.Add("Os comentários de revisão da pull request não são lidos nesta sincronização: um comentário não resolvido não aparece como item, e só o pedido formal de mudanças conta.");
        limitations.Add("Os documentos são lidos por palavras-chave (bloqueado, aguardando, pendente de, depende de); uma pendência escrita de outro jeito não aparece.");
        return new BlockerReport(projectId, work.Scope, work.ReadAt, work, shown, counts, other, sources, limitations);
    }

    // ---- documentos

    private List<BlockerItem> FromDocuments(string root, ActiveWork work, List<BlockerSource> sources, List<string> limitations)
    {
        var scan = documents.Scan(root);
        var changed = work.Git?.ChangedFiles.ToHashSet(StringComparer.Ordinal) ?? [];
        var key = work.Task?.Key ?? KeyOf(work);
        var slug = BranchSlug(work.Git?.Branch);
        var items = new List<BlockerItem>();
        foreach (var signal in scan.Signals)
        {
            var related = work.Scope is WorkScopes.PullRequest or WorkScopes.Branch && IsRelated(signal, changed, key, slug, work.PullRequest?.Number);
            items.Add(new BlockerItem(
                $"document:{signal.Path}:{signal.Line}", Title(signal), signal.Category, StatusOf(signal.Category), Impact(signal.Category, signal.Text),
                related ? BlockerRelations.CurrentWork : BlockerRelations.Project,
                new BlockerEvidence(BlockerSources.Document, signal.Path, signal.Path, signal.Line, null, signal.Text, null),
                NextActionOf(signal)));
        }
        sources.Add(new BlockerSource(BlockerSources.Document, "Documentos do projeto", SourceStates.Consulted, $"{scan.FilesRead} documentos lidos", items.Count));
        if (scan.Truncated) limitations.Add($"A leitura dos documentos parou no limite ({BlockerDocumentScanner.MaxFiles} arquivos, {BlockerDocumentScanner.MaxSignals} sinais): o que passou disso não foi lido.");
        return items;
    }

    private static string Title(DocumentSignal signal)
    {
        var text = signal.Text;
        return text.Length <= 90 ? text : text[..89] + "…";
    }

    private static bool IsRelated(DocumentSignal signal, HashSet<string> changed, string? key, string? slug, string? number)
    {
        if (changed.Contains(signal.Path)) return true;
        var haystack = BlockerDocumentScanner.Fold(signal.Path + " " + signal.Text);
        if (key is not null && haystack.Contains(key.ToLowerInvariant(), StringComparison.Ordinal)) return true;
        if (slug is not null && BlockerDocumentScanner.Fold(signal.Path).Contains(slug, StringComparison.Ordinal)) return true;
        return number is not null && (haystack.Contains($"#{number}", StringComparison.Ordinal) || haystack.Contains($"pr {number}", StringComparison.Ordinal));
    }

    // "feature/frete-gratis" -> "frete-gratis"; curto demais casaria qualquer pasta.
    internal static string? BranchSlug(string? branch)
    {
        if (branch is null) return null;
        var last = branch[(branch.LastIndexOf('/') + 1)..];
        var folded = BlockerDocumentScanner.Fold(last);
        return folded.Length >= 5 ? folded : null;
    }

    private static string? KeyOf(ActiveWork work)
    {
        foreach (var text in new[] { work.Git?.Branch, work.PullRequest?.Title })
        {
            if (text is null) continue;
            var match = PullRequestInspector.KeyInText.Match(text);
            if (match.Success) return match.Groups[1].Value;
        }
        return null;
    }

    // ---- pull request

    private static List<BlockerItem> FromPullRequest(ActiveWork work, List<BlockerSource> sources)
    {
        var integration = work.Integrations.FirstOrDefault(entry => entry.Provider == IntegrationProviders.GitHub);
        if (work.PullRequest is not { } pull)
        {
            sources.Add(work.Scope switch
            {
                WorkScopes.NoRepository => new BlockerSource(BlockerSources.PullRequest, "Pull request da branch", SourceStates.NotApplicable, "Sem repositório git, não há branch para ligar a um pull request.", 0),
                _ when integration?.State == "not_linked" => new BlockerSource(BlockerSources.PullRequest, "Pull request da branch", SourceStates.NotLinked, "O GitHub não está vinculado a este projeto.", 0),
                WorkScopes.DefaultBranch => new BlockerSource(BlockerSources.PullRequest, "Pull request da branch", SourceStates.NotApplicable, "Está na branch principal: não há pull request da atividade.", 0),
                _ => new BlockerSource(BlockerSources.PullRequest, "Pull request da branch", SourceStates.Consulted, "Nenhum pull request aberto desta branch entre os sincronizados.", 0)
            });
            return [];
        }

        var items = new List<BlockerItem>();
        BlockerEvidence Evidence(string excerpt) => new(BlockerSources.PullRequest, $"Pull request #{pull.Number}", null, null, pull.Url, excerpt, pull.Origin.AsOf);

        foreach (var review in pull.Reviews.Where(review => review.State == "CHANGES_REQUESTED"))
            items.Add(Item($"pr:{pull.Number}:changes:{review.Reviewer}", $"{review.Reviewer} pediu mudanças", BlockerCategories.ConfirmedBlock, "blocked", BlockerRelations.CurrentWork,
                Evidence($"Revisão de {review.Reviewer}: mudanças pedidas."), $"Atender o pedido de {review.Reviewer} e pedir nova revisão."));
        if (pull.RequestedReviewers.Count > 0)
            items.Add(Item($"pr:{pull.Number}:reviewers", $"Revisão pendente de {string.Join(", ", pull.RequestedReviewers.Take(3))}", BlockerCategories.PendingDependency, "pending",
                BlockerRelations.CurrentWork, Evidence($"Revisão pedida e ainda não feita: {string.Join(", ", pull.RequestedReviewers)}."),
                $"Aguardar ou cobrar a revisão de {string.Join(", ", pull.RequestedReviewers.Take(3))}."));
        if (pull.Draft)
            items.Add(Item($"pr:{pull.Number}:draft", "Pull request em rascunho", BlockerCategories.PendingDependency, "pending", BlockerRelations.CurrentWork,
                Evidence("O pull request está marcado como rascunho: não pode ser revisado nem mesclado."), "Marcar como pronto para revisão quando o trabalho estiver concluído."));

        switch (pull.MergeableState)
        {
            case "dirty":
                items.Add(Item($"pr:{pull.Number}:conflict", "Conflito com a branch base", BlockerCategories.ConfirmedBlock, "blocked", BlockerRelations.CurrentWork,
                    Evidence($"O GitHub informa conflitos com {pull.BaseBranch}."), $"Atualizar a branch com {pull.BaseBranch} e resolver os conflitos."));
                break;
            case "blocked":
                items.Add(Item($"pr:{pull.Number}:blocked", "O GitHub bloqueia o merge", BlockerCategories.ConfirmedBlock, "blocked", BlockerRelations.CurrentWork,
                    Evidence("Estado do merge: bloqueado (regra de proteção da branch, revisão ou check obrigatório). O GitHub não diz qual."),
                    "Abrir o pull request no GitHub e ver qual exigência da branch falta."));
                break;
            case "behind":
                items.Add(Item($"pr:{pull.Number}:behind", "Branch atrás da base", BlockerCategories.PendingDependency, "pending", BlockerRelations.CurrentWork,
                    Evidence($"A branch está atrás de {pull.BaseBranch}."), $"Atualizar a branch com {pull.BaseBranch}."));
                break;
        }

        var checkItems = 0;
        foreach (var check in pull.Checks ?? [])
        {
            if (checkItems >= MaxChecks) break;
            if (check.Status != "completed")
            {
                items.Add(Item($"pr:{pull.Number}:check:{check.Name}", $"Check \"{check.Name}\" em andamento", BlockerCategories.ValidationNotRun, "running", BlockerRelations.CurrentWork,
                    Evidence($"Check {check.Name}: {check.Status}."), $"Aguardar o término do check \"{check.Name}\"."));
                checkItems++;
            }
            else if (check.Conclusion is { } conclusion && FailedChecks.Contains(conclusion))
            {
                items.Add(Item($"pr:{pull.Number}:check:{check.Name}", $"Check \"{check.Name}\" falhou", BlockerCategories.ConfirmedBlock, "blocked", BlockerRelations.CurrentWork,
                    Evidence($"Check {check.Name}: {conclusion}."), $"Corrigir o que o check \"{check.Name}\" aponta e reenviar."));
                checkItems++;
            }
            else if (check.Conclusion == "cancelled")
            {
                items.Add(Item($"pr:{pull.Number}:check:{check.Name}", $"Check \"{check.Name}\" cancelado", BlockerCategories.ValidationNotRun, "not_run", BlockerRelations.CurrentWork,
                    Evidence($"Check {check.Name}: cancelled."), $"Rodar de novo o check \"{check.Name}\"."));
                checkItems++;
            }
        }

        sources.Add(new BlockerSource(BlockerSources.PullRequest, $"Pull request #{pull.Number}", SourceStates.Consulted,
            pull.Checks is null ? "Checks não lidos (a credencial não alcança)." : $"{pull.Checks.Count} checks, {pull.Reviews.Count} revisões", items.Count));
        return items;
    }

    // ---- tarefas (Jira ou GitHub)

    private List<BlockerItem> FromTasks(string projectId, ActiveWork work, List<BlockerSource> sources)
    {
        var linked = work.Integrations.Where(entry => entry.State != "not_linked").ToList();
        if (integrations is null || linked.Count == 0)
        {
            sources.Add(new BlockerSource(BlockerSources.Task, "Tarefas (Jira ou GitHub)", SourceStates.NotLinked, "Nenhuma fonte de tarefas vinculada a este projeto; a investigação seguiu só com o repositório.", 0));
            return [];
        }

        var open = integrations.Projects.List(projectId)
            .Where(link => link.Scope.DataKinds.Contains(DataKinds.Issues))
            .SelectMany(link => integrations.Projects.Data(link).Items.Values.Select(stored => (Link: link, stored.Item)))
            .Where(entry => entry.Item.Kind == DataKinds.Issues)
            .ToList();
        var byKey = open.GroupBy(entry => entry.Item.ExternalId, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First().Item, StringComparer.OrdinalIgnoreCase);

        // Com tarefa ligada à atividade, só ela; sem atividade (branch principal), todas as abertas que a fonte marca como impedidas.
        var scope = work.Task is { } current
            ? open.Where(entry => string.Equals(entry.Item.ExternalId, current.Key, StringComparison.OrdinalIgnoreCase)).ToList()
            : work.Scope is WorkScopes.DefaultBranch or WorkScopes.NoRepository ? open.Where(entry => entry.Item.StatusCategory != StatusCategories.Done).ToList() : [];

        var items = new List<BlockerItem>();
        foreach (var (link, task) in scope)
        {
            var relation = work.Task is not null ? BlockerRelations.CurrentWork : BlockerRelations.Project;
            var asOf = integrations.Projects.Data(link).AsOf;
            BlockerEvidence Evidence(string excerpt) => new(BlockerSources.Task, task.ExternalId, null, null, string.IsNullOrEmpty(task.Url) ? null : task.Url, excerpt, asOf);

            foreach (var by in task.BlockedBy ?? [])
            {
                // Uma dependência já concluída deixou de bloquear.
                if (byKey.TryGetValue(by, out var blocker) && blocker.StatusCategory == StatusCategories.Done) continue;
                var state = blocker is null ? "ainda não sincronizada" : blocker.Status;
                items.Add(Item($"task:{task.ExternalId}:blockedby:{by}", $"{task.ExternalId} depende de {by}", BlockerCategories.PendingDependency, "pending", relation,
                    Evidence($"{task.ExternalId} é bloqueada por {by} ({state})."), $"Resolver {by} ou combinar com quem responde por ela, e liberar {task.ExternalId}.", BlockerImpacts.High));
            }
            if (task.StatusCategory != StatusCategories.Done && (BlockedWords.Any(word => Fold(task.Status).Contains(word, StringComparison.Ordinal)) ||
                                                             task.Labels.Any(label => BlockedWords.Contains(Fold(label)))))
                items.Add(Item($"task:{task.ExternalId}:flag", $"{task.ExternalId} marcada como bloqueada", BlockerCategories.ConfirmedBlock, "blocked", relation,
                    Evidence($"Status \"{task.Status}\"" + (task.Labels.Count > 0 ? $", marcas: {string.Join(", ", task.Labels.Take(4))}." : ".")),
                    $"Ver no provedor o motivo do bloqueio de {task.ExternalId} e registrá-lo no ticket.", BlockerImpacts.High));
        }

        var detail = work.Task is { } linkedTask ? $"Tarefa {linkedTask.Key} (ligada pela {(linkedTask.MatchedBy == "branch" ? "branch" : "pull request")})"
            : work.Scope is WorkScopes.DefaultBranch or WorkScopes.NoRepository ? $"{scope.Count} tarefas abertas lidas" : "Nenhuma tarefa ligada à atividade";
        sources.Add(new BlockerSource(BlockerSources.Task, "Tarefas (Jira ou GitHub)", SourceStates.Consulted, detail, items.Count));
        return items;
    }

    // ---- Harness

    private List<BlockerItem> FromHarness(string projectId, List<BlockerSource> sources)
    {
        if (harnessEvals is null)
        {
            sources.Add(new BlockerSource(BlockerSources.Harness, "Evals do Harness", SourceStates.Unavailable, "Os evals do Harness não estão disponíveis nesta sessão do motor.", 0));
            return [];
        }
        var read = harnessEvals.Read(projectId);
        if (read.Run is null)
        {
            // Nunca rodou não é bloqueio: o projeto pode nem usar o Harness. Fica dito na fonte, sem virar item.
            sources.Add(new BlockerSource(BlockerSources.Harness, "Evals do Harness", SourceStates.Consulted, "Nenhuma validação do Harness foi executada neste projeto.", 0));
            return [];
        }

        var items = new List<BlockerItem>();
        BlockerEvidence Evidence(HarnessEvalItem eval, string state) => new(BlockerSources.Harness, "Evals do Harness", null, null, null, $"{eval.Name}: {state}.", read.Run.At);
        foreach (var eval in read.Evals.Where(eval => eval.Required))
        {
            switch (eval.Status)
            {
                case "failed":
                    items.Add(Item($"harness:{eval.Id}", $"Eval \"{eval.Name}\" falhou", BlockerCategories.Risk, "blocked", BlockerRelations.Project, Evidence(eval, "falhou"),
                        $"Ver o eval {eval.Name} em Projeto > Harness e corrigir o que ele aponta."));
                    break;
                case "blocked" or "notRun":
                    items.Add(Item($"harness:{eval.Id}", $"Eval \"{eval.Name}\" não rodou", BlockerCategories.ValidationNotRun, "not_run", BlockerRelations.Project,
                        Evidence(eval, eval.Status == "blocked" ? "bloqueado" : "não executado"), "Rodar a validação do Harness em Projeto > Harness."));
                    break;
            }
        }
        sources.Add(new BlockerSource(BlockerSources.Harness, "Evals do Harness", SourceStates.Consulted, $"Última execução em {read.Run.At:yyyy-MM-dd HH:mm} UTC", items.Count));
        return items;
    }

    // ---- lacunas: o que o contexto não conseguiu ler e muda a resposta

    private static IEnumerable<BlockerItem> FromGaps(ActiveWork work)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var gap in work.Gaps)
        {
            var relevant = gap.Code is ContextGapCodes.SourceProblem or ContextGapCodes.SyncStale or ContextGapCodes.ChecksNotRead or ContextGapCodes.PullRequestNotSynced
                || (gap.Code == ContextGapCodes.TaskNotLinked && work.Integrations.Any(entry => entry.Provider == IntegrationProviders.Jira && entry.State != "not_linked") && work.Scope != WorkScopes.DefaultBranch);
            if (!relevant) continue;
            // Duas fontes com problema geram a mesma lacuna; o id é a chave do item na tela, então a segunda ganha ordinal (a primeira mantém o id).
            var nth = seen[gap.Code] = seen.GetValueOrDefault(gap.Code) + 1;
            yield return Item(nth == 1 ? $"context:{gap.Code}" : $"context:{gap.Code}:{nth}", Short(gap.Message), BlockerCategories.InsufficientInfo, "open", BlockerRelations.CurrentWork,
                new BlockerEvidence(BlockerSources.Context, "Contexto", null, null, null, gap.Message, work.ReadAt),
                gap.Code is ContextGapCodes.SourceProblem or ContextGapCodes.SyncStale or ContextGapCodes.PullRequestNotSynced
                    ? "Conferir a conexão e sincronizar a fonte em Serviços."
                    : "Informar a tarefa desta atividade (a chave no nome da branch resolve) ou ligar a fonte em Serviços.");
        }
    }

    private static string Short(string text) => text.Length <= 90 ? text : text[..89] + "…";

    // ---- regras

    private static BlockerItem Item(string id, string title, string category, string status, string relation, BlockerEvidence evidence, string next, string? impact = null) =>
        new(id, title, category, status, impact ?? Impact(category, evidence.Excerpt + " " + title), relation, evidence, next);

    internal static string Impact(string category, string text)
    {
        var baseImpact = category switch
        {
            BlockerCategories.ConfirmedBlock => BlockerImpacts.High,
            BlockerCategories.PendingDependency or BlockerCategories.ValidationNotRun => BlockerImpacts.Medium,
            _ => BlockerImpacts.Low
        };
        var folded = BlockerDocumentScanner.Fold(text);
        if (category == BlockerCategories.InsufficientInfo || !ExternalWords.Any(word => folded.Contains(word, StringComparison.Ordinal))) return baseImpact;
        return baseImpact == BlockerImpacts.Low ? BlockerImpacts.Medium : BlockerImpacts.High;
    }

    private static string StatusOf(string category) => category == BlockerCategories.ConfirmedBlock ? "blocked" : category == BlockerCategories.Risk ? "open" : "pending";

    private static string NextActionOf(DocumentSignal signal) => signal.Category switch
    {
        BlockerCategories.ConfirmedBlock => $"Resolver o que {signal.Path}:{signal.Line} aponta e registrar lá que foi resolvido.",
        BlockerCategories.PendingDependency => $"Obter a informação ou decisão pendente e registrá-la em {signal.Path}.",
        _ => $"Decidir se o risco é aceito ou mitigado e registrar em {signal.Path}."
    };

    private static string Fold(string text) => BlockerDocumentScanner.Fold(text);

    private static BlockerCounts Count(IReadOnlyList<BlockerItem> items) => new(
        items.Count(item => item.Category == BlockerCategories.ConfirmedBlock),
        items.Count(item => item.Category == BlockerCategories.PendingDependency),
        items.Count(item => item.Category == BlockerCategories.Risk),
        items.Count(item => item.Category == BlockerCategories.ValidationNotRun),
        items.Count(item => item.Category == BlockerCategories.InsufficientInfo));

    private static readonly string[] CategoryOrder =
        [BlockerCategories.ConfirmedBlock, BlockerCategories.PendingDependency, BlockerCategories.ValidationNotRun, BlockerCategories.Risk, BlockerCategories.InsufficientInfo];

    // Da atividade primeiro; o resto do projeto entra com teto para a lista continuar sendo lida, e o que ficou de fora é contado.
    private static (IReadOnlyList<BlockerItem> Shown, int Other) Limit(List<BlockerItem> items, string scope)
    {
        var ordered = items
            .OrderBy(item => item.Relation == BlockerRelations.CurrentWork ? 0 : 1)
            .ThenBy(item => Array.IndexOf(CategoryOrder, item.Category))
            .ThenBy(item => item.Id, StringComparer.Ordinal)
            .ToList();
        var inWork = scope is WorkScopes.PullRequest or WorkScopes.Branch;
        var current = ordered.Where(item => item.Relation == BlockerRelations.CurrentWork).Take(MaxItems).ToList();
        var projectCap = inWork ? Math.Min(MaxProjectItemsInWork, MaxItems - current.Count) : MaxItems - current.Count;
        var project = ordered.Where(item => item.Relation == BlockerRelations.Project).Take(Math.Max(0, projectCap)).ToList();
        var shown = current.Concat(project).ToList();
        return (shown, items.Count - shown.Count);
    }
}
