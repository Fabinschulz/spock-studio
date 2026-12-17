using Mariliz.Application.Boot;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.WorkContext;

/// <summary>
/// Resolve o contexto do trabalho em andamento (branch, pull request, tarefa) uma vez, para todas as capacidades. Só lê: o git da
/// pasta do projeto autorizado e o que as fontes vinculadas já sincronizaram. Não consulta a rede, então uma resposta nunca depende
/// de o provedor estar no ar; a data da sincronização acompanha cada fato, e uma sincronização velha vira lacuna dita em voz alta.
/// </summary>
public sealed class WorkContextService(
    WorkspaceAuthorizer workspace,
    GitRepositoryReader git,
    IntegrationHub? integrations,
    BootFactsProbe? facts,
    IClock clock)
{
    public const int MaxFiles = 40;
    public const int MaxCommits = 10;

    /// <summary>Depois disto a sincronização deixa de valer como "agora" para um pull request em revisão.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromHours(24);

    private static readonly string[] DefaultBranches = ["main", "master", "trunk", "develop", "development"];

    public async Task<ActiveWork> ReadAsync(string projectId, CancellationToken ct)
    {
        var root = workspace.RequireRoot(projectId);
        var now = clock.UtcNow;
        var gaps = new List<ContextGap>();

        var snapshot = await git.ReadAsync(root, null, ct);
        var gitContext = GitOf(snapshot, now, gaps);

        var sources = Sources(projectId, gaps);
        // Na branch principal não há "pull request da atividade": procurar um só geraria uma lacuna que não existe.
        var pull = gitContext?.Branch is { } branch && !IsDefaultBranch(branch, gitContext.Base) ? PullRequestFor(sources, branch, gaps) : null;
        var task = TaskFor(sources, gitContext?.Branch, pull, gaps);

        return new ActiveWork(projectId, workspace.DisplayNameOf(projectId), ScopeOf(gitContext, pull), now, gitContext, pull, task,
            [.. sources.Select(source => source.Summary)], gaps);
    }

    private static string ScopeOf(GitContext? git, PullRequestContext? pull)
    {
        if (git is null) return WorkScopes.NoRepository;
        if (pull is not null) return WorkScopes.PullRequest;
        return git.Branch is null || IsDefaultBranch(git.Branch, git.Base) ? WorkScopes.DefaultBranch : WorkScopes.Branch;
    }

    // A base que o git achou (upstream, main ou master) também conta: o projeto pode chamar a principal de outra coisa.
    internal static bool IsDefaultBranch(string branch, string? baseRef)
    {
        if (DefaultBranches.Contains(branch, StringComparer.OrdinalIgnoreCase)) return true;
        var bare = baseRef is null ? null : baseRef[(baseRef.LastIndexOf('/') + 1)..];
        return bare is not null && string.Equals(bare, branch, StringComparison.Ordinal);
    }

    private static GitContext? GitOf(GitSnapshot snapshot, DateTimeOffset now, List<ContextGap> gaps)
    {
        if (snapshot.State != GitStates.Repository)
        {
            gaps.Add(new ContextGap(snapshot.State == GitStates.GitUnavailable ? ContextGapCodes.GitUnavailable : ContextGapCodes.NotRepository,
                snapshot.Reason ?? "O git não pôde ser lido nesta pasta."));
            return null;
        }
        if (snapshot.Detached || snapshot.Branch is null)
            gaps.Add(new ContextGap(ContextGapCodes.DetachedHead, "O repositório está num commit solto, sem branch: não há como ligar o trabalho a um pull request."));

        var tree = snapshot.Tree ?? new GitTreeState(0, 0, 0, 0);
        return new GitContext(
            new ContextOrigin("git", "Repositório local", now, ContextConfidence.Confirmed),
            snapshot.State, snapshot.Detached ? null : snapshot.Branch, snapshot.Base?.Ref,
            tree.Staged, tree.Modified, tree.Untracked, tree.Conflicted, snapshot.Base?.Ahead, snapshot.Base?.Behind,
            [.. snapshot.Commits.Take(MaxCommits)], snapshot.CommitsTotal,
            [.. snapshot.BranchFiles.Select(file => file.Path).Concat(snapshot.WorkingFiles.Select(file => file.Change.Path)).Distinct(StringComparer.Ordinal).Take(MaxFiles)],
            snapshot.BranchFilesTotal + snapshot.WorkingFilesTotal);
    }

    // Link e Data só existem quando a fonte está vinculada; "not_linked" fica no resumo para a conversa poder dizer o que falta.
    private sealed record Source(string Provider, ProjectIntegration? Link, SyncedData? Data, IntegrationContext Summary)
    {
        public bool Linked => Link is not null;
        public bool Offers(string kind) => Link is not null && Link.Scope.DataKinds.Contains(kind);
    }

    // As fontes vinculadas, com o estado de cada uma; um problema de conexão vira lacuna, e o que foi sincronizado antes continua valendo com a data.
    private List<Source> Sources(string projectId, List<ContextGap> gaps)
    {
        var sources = new List<Source>();
        if (integrations is null) return sources;
        var problems = facts?.Read(projectId, new HashSet<string>()).SourceIssues ?? [];
        foreach (var link in integrations.Projects.List(projectId))
        {
            var data = integrations.Projects.Data(link);
            var problem = problems.FirstOrDefault(issue => issue.Provider == link.Provider);
            if (problem is not null) gaps.Add(new ContextGap(ContextGapCodes.SourceProblem, problem.Describe()));
            sources.Add(new Source(link.Provider, link, data,
                new IntegrationContext(link.Provider, problem is null ? "linked" : "attention", data.LastCompleteAt, problem?.Health.Message)));
        }
        foreach (var provider in new[] { IntegrationProviders.GitHub, IntegrationProviders.Jira })
            if (!sources.Any(source => source.Provider == provider))
                sources.Add(new Source(provider, null, null, new IntegrationContext(provider, "not_linked", null, null)));
        return sources;
    }

    private PullRequestContext? PullRequestFor(List<Source> sources, string branch, List<ContextGap> gaps)
    {
        var linked = sources.Where(source => source.Offers(DataKinds.PullRequests)).ToList();
        if (linked.Count == 0) return null;

        foreach (var source in linked)
        {
            var found = source.Data!.Items.Values
                .Select(stored => stored.Item)
                .Where(item => item.Kind == DataKinds.PullRequests && item.StatusCategory != StatusCategories.Done &&
                               item.PullRequest is { } detail && string.Equals(detail.HeadBranch, branch, StringComparison.Ordinal))
                .OrderByDescending(item => item.UpdatedAt)
                .FirstOrDefault();
            if (found?.PullRequest is not { } pull) continue;

            Stale(source, gaps);
            if (pull.Checks is null)
                gaps.Add(new ContextGap(ContextGapCodes.ChecksNotRead, "A credencial do GitHub não alcança os checks deste repositório: o estado das validações é desconhecido."));
            return new PullRequestContext(
                new ContextOrigin(source.Provider, $"Pull request #{found.ExternalId}", source.Data.AsOf, ContextConfidence.Confirmed),
                source.Link!.Id, source.Provider, found.ExternalId, found.Title, found.Status, found.Url, pull.HeadBranch, pull.BaseBranch, pull.Draft,
                pull.MergeableState, pull.Reviews, pull.RequestedReviewers, pull.Checks, pull.CombinedStatus, "branch");
        }

        gaps.Add(new ContextGap(ContextGapCodes.PullRequestNotSynced,
            $"Nenhum pull request aberto da branch \"{branch}\" entre os que o Spock sincronizou. Se ele existe, sincronize o GitHub em Serviços."));
        return null;
    }

    private TaskContext? TaskFor(List<Source> sources, string? branch, PullRequestContext? pull, List<ContextGap> gaps)
    {
        var tracked = sources.Where(source => source.Offers(DataKinds.Issues)).ToList();
        if (tracked.Count == 0 || (branch is null && pull is null)) return null;

        // Uma chave só vale quando a branch ou o título do pull request a escreve; a branch comprova mais do que o título.
        var keys = new List<(string Key, string By)>();
        foreach (var (text, by) in new[] { (branch, "branch"), (pull?.Title, "title") })
        {
            if (text is null) continue;
            foreach (System.Text.RegularExpressions.Match match in PullRequestInspector.KeyInText.Matches(text))
                if (!keys.Any(known => string.Equals(known.Key, match.Groups[1].Value, StringComparison.OrdinalIgnoreCase)))
                    keys.Add((match.Groups[1].Value, by));
        }

        foreach (var (key, by) in keys)
        foreach (var source in tracked)
        {
            var found = source.Data!.Items.Values.Select(stored => stored.Item)
                .FirstOrDefault(item => item.Kind == DataKinds.Issues && string.Equals(item.ExternalId, key, StringComparison.OrdinalIgnoreCase));
            if (found is null) continue;
            Stale(source, gaps);
            return new TaskContext(
                new ContextOrigin(source.Provider, found.ExternalId, source.Data.AsOf, ContextConfidence.Inferred),
                source.Link!.Id, source.Provider, found.ExternalId, found.Title, found.Status, found.StatusCategory, found.Url, found.Labels,
                found.BlockedBy ?? [], by);
        }

        gaps.Add(new ContextGap(ContextGapCodes.TaskNotLinked, keys.Count == 0
            ? "O nome da branch e o título do pull request não trazem a chave de uma tarefa: não dá para dizer qual tarefa é a atual."
            : $"A chave {string.Join(", ", keys.Select(entry => entry.Key))} aparece na branch ou no pull request, mas a tarefa não está entre as sincronizadas."));
        return null;
    }

    private void Stale(Source source, List<ContextGap> gaps)
    {
        if (source.Data?.AsOf is not { } asOf || clock.UtcNow - asOf <= StaleAfter) return;
        var provider = source.Provider == IntegrationProviders.Jira ? "Jira" : "GitHub";
        if (!gaps.Any(gap => gap.Code == ContextGapCodes.SyncStale && gap.Message.StartsWith(provider, StringComparison.Ordinal)))
            gaps.Add(new ContextGap(ContextGapCodes.SyncStale, $"{provider}: os dados são da sincronização de {asOf:yyyy-MM-dd HH:mm} UTC; o estado de agora pode ser outro."));
    }
}
