using Mariliz.Application.Engineering;
using Mariliz.Application.GitIgnore;
using Mariliz.Application.Integrations;
using Mariliz.Application.Intelligence;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Repositories;

/// <summary>O conjunto de peças que o protocolo expõe: um só ponto de montagem, sem que o resto do motor conheça cada classe.</summary>
public sealed record RepositoryServices(
    RepositoryDiscovery Discovery, RepositoryPreparationService Preparation, GitHubRepositoryCatalog Catalog, WorkspaceLifecycleService Lifecycle,
    IndexFreshnessChecker IndexFreshness, WorkspaceRetention Retention, AutoCleanupService AutoCleanup)
{
    /// <summary>A conferência do índice sozinha, para o Boot: só lê, sem montar o resto do preparo de repositórios.</summary>
    public static ProjectIndexCheck CreateIndexCheck(WorkspaceAuthorizer workspace, IProcessRunner runner, IFileSystem fs, string dataRoot, IKnowledgeScanStore scans)
    {
        var git = new GitExecutor(runner, Path.Combine(dataRoot, "sem-hooks"));
        var inspector = new LocalRepositoryInspector(new GitRepositoryReader(runner), git, fs);
        return new ProjectIndexCheck(workspace, new RepositoryDiscovery(workspace, inspector, fs, dataRoot), new IndexFreshnessChecker(scans, git));
    }

    /// <param name="allowLocalSources">Só os testes: aceita clonar de uma pasta local. No motor de verdade é sempre falso.</param>
    public static RepositoryServices Create(
        WorkspaceAuthorizer workspace, IProcessRunner runner, IProjectFilesFactory files, IFileSystem fs, string dataRoot, IClock clock, TaskEnvironmentService tasks,
        IGitHubAccessSource githubAccess, ConnectorClient connectorClient, IAuditLog? audit, bool allowLocalSources = false,
        IKnowledgeScanStore? scans = null, IConcludedTasks? concluded = null)
    {
        var git = new GitExecutor(runner, Path.Combine(dataRoot, "sem-hooks"));
        var gitAuth = new GitHubGitAuth(githubAccess);
        var inspector = new LocalRepositoryInspector(new GitRepositoryReader(runner), git, fs);
        var discovery = new RepositoryDiscovery(workspace, inspector, fs, dataRoot);
        var indexFreshness = new IndexFreshnessChecker(scans, git);
        var preparation = new RepositoryPreparationService(
            workspace, discovery, inspector, new ManagedCloneService(git, gitAuth, fs, dataRoot, allowLocalSources), new BaseBranchLister(git),
            new BaseFreshness(git, gitAuth), tasks, files, git, dataRoot, audit, indexFreshness, new WorktreeExtras(git, gitAuth, fs, allowLocalSources),
            new HarnessVersioningChecker(git, files), new HarnessCarryService(git, files), new GitIgnoreTaskService(git, files));
        var lifecycle = new WorkspaceLifecycleService(workspace, git, fs, dataRoot, clock, audit);
        var retention = new WorkspaceRetention(lifecycle, new ManagedCloneRetention(workspace, git, lifecycle, fs, dataRoot, clock, audit), workspace, clock, concluded);
        return new RepositoryServices(discovery, preparation, new GitHubRepositoryCatalog(githubAccess, connectorClient), lifecycle, indexFreshness, retention,
            new AutoCleanupService(retention, fs, dataRoot, clock));
    }
}
