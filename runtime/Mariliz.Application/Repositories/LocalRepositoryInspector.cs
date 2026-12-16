using Mariliz.Application.Quality.Git;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Repositories;

public static class LocalStates
{
    public const string Ok = "ok";
    public const string DirectoryMissing = "directory_missing";
    public const string NotRepository = "not_repository";
    public const string GitUnavailable = "git_unavailable";
}

/// <param name="Remote">O endereço do <c>origin</c> sem usuário nem senha; nulo se o repositório não tem remoto.</param>
public sealed record LocalRepositoryState(
    string State, string? Reason, string? Remote, string? Branch, bool Detached, string? Head, GitTreeState? Tree, int? UpstreamAhead, int? UpstreamBehind);

/// <summary>
/// O que o Spock sabe, sem rede e sem escrever nada, de um repositório que já está no computador: se a pasta existe, se é mesmo um
/// repositório git, qual o remoto, a branch atual e o estado da árvore de trabalho. Reaproveita o <see cref="GitRepositoryReader"/>
/// (a leitura do retrato do git que a tela de Qualidade já usa) em vez de repetir o parser de <c>git status</c>.
/// </summary>
public sealed class LocalRepositoryInspector(GitRepositoryReader reader, GitExecutor git, IFileSystem fs)
{
    public async Task<LocalRepositoryState> InspectAsync(string root, CancellationToken ct)
    {
        if (!fs.DirectoryExists(root))
            return new LocalRepositoryState(LocalStates.DirectoryMissing, "A pasta do projeto não existe mais neste computador.", null, null, false, null, null, null, null);

        var snapshot = await reader.ReadAsync(root, null, ct);
        if (snapshot.State == GitStates.GitUnavailable)
            return new LocalRepositoryState(LocalStates.GitUnavailable, snapshot.Reason, null, null, false, null, null, null, null);
        if (snapshot.State != GitStates.Repository)
            return new LocalRepositoryState(LocalStates.NotRepository, snapshot.Reason, null, null, false, null, null, null, null);

        return new LocalRepositoryState(LocalStates.Ok, null, await RemoteOfAsync(root, ct), snapshot.Branch, snapshot.Detached, snapshot.Head,
            snapshot.Tree, snapshot.UpstreamAhead, snapshot.UpstreamBehind);
    }

    /// <summary>O <c>origin</c> sem credencial, ou nulo (sem remoto, ou pasta que não é repositório).</summary>
    public async Task<string?> RemoteOfAsync(string root, CancellationToken ct) =>
        fs.DirectoryExists(root) ? RepositoryRemoteParser.Redact(await git.TextAsync(["remote", "get-url", "origin"], root, ct)) : null;
}
