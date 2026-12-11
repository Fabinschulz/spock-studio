using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Repositories;

/// <summary>O conjunto de peças que o protocolo expõe: um só ponto de montagem, sem que o resto do motor conheça cada classe.</summary>
public sealed record RepositoryServices(
    RepositoryDiscovery Discovery, RepositoryPreparationService Preparation, GitHubRepositoryCatalog Catalog, WorkspaceLifecycleService Lifecycle)
{
    /// <param name="allowLocalSources">Só os testes: aceita clonar de uma pasta local. No motor de verdade é sempre falso.</param>
    public static RepositoryServices Create(
        WorkspaceAuthorizer workspace, IProcessRunner runner, IProjectFilesFactory files, string dataRoot, IClock clock, TaskEnvironmentService tasks,
        IGitHubAccessSource githubAccess, ConnectorClient connectorClient, ICliCredentialReader? cli, IAuditLog? audit, bool allowLocalSources = false)
    {
        var git = new GitExecutor(runner, Path.Combine(dataRoot, "sem-hooks"));
        var gitAuth = new GitHubGitAuth(cli);
        var inspector = new LocalRepositoryInspector(new GitRepositoryReader(runner), git);
        var discovery = new RepositoryDiscovery(workspace, inspector, dataRoot);
        var preparation = new RepositoryPreparationService(
            workspace, discovery, inspector, new ManagedCloneService(git, gitAuth, dataRoot, allowLocalSources), new BaseBranchLister(git),
            new BaseFreshness(git, gitAuth), tasks, files, git, dataRoot, audit);
        return new RepositoryServices(discovery, preparation, new GitHubRepositoryCatalog(githubAccess, connectorClient),
            new WorkspaceLifecycleService(workspace, git, dataRoot, clock, audit));
    }
}
