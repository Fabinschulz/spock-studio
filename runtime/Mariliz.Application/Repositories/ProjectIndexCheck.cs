using Mariliz.Application.Workspace;

namespace Mariliz.Application.Repositories;

/// <summary>
/// A conferência do índice de um projeto aberto, para o Boot: o commit aberto na pasta do projeto contra o que o índice leu por
/// último. Só lê: <c>repo.resolve</c> não usa a rede nem escreve, e o verificador só pergunta ao git.
/// </summary>
public sealed class ProjectIndexCheck(WorkspaceAuthorizer workspace, RepositoryDiscovery discovery, IndexFreshnessChecker checker)
{
    public async Task<IndexFreshness> CheckAsync(string projectId, CancellationToken ct)
    {
        var resolution = await discovery.ResolveAsync(new RepositoryRequest(projectId, null, null), ct);
        var head = resolution.Local?.Head;
        if (head is null)
            return new IndexFreshness(IndexStates.Unknown, null, null, null, "A pasta do projeto não é um repositório git legível; não dá para comparar o índice.");
        return await checker.CheckAsync(projectId, workspace.RequireRoot(projectId), head, ct);
    }
}
