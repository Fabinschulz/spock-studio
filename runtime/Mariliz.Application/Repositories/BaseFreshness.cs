using System.Globalization;

namespace Mariliz.Application.Repositories;

public static class BaseRelations
{
    public const string Same = "same";
    public const string Behind = "behind";
    public const string Ahead = "ahead";
    public const string Diverged = "diverged";
    public const string LocalOnly = "local_only";
    public const string RemoteOnly = "remote_only";
    public const string Missing = "missing";
}

public static class FetchStates
{
    public const string Fetched = "fetched";
    public const string Skipped = "skipped";
    public const string Failed = "failed";
}

/// <param name="Relation">Da branch local em relação à do <c>origin</c>: igual, atrás, à frente, divergente, só local, só remota.</param>
/// <param name="Ahead">Commits que a branch local tem e o <c>origin</c> não (trabalho ainda não enviado).</param>
/// <param name="Behind">Commits que o <c>origin</c> tem e a branch local não.</param>
public sealed record BaseState(string Branch, string? LocalCommit, string? RemoteCommit, string Relation, int Ahead, int Behind);

public sealed record FetchOutcome(string State, string? Code, string? Reason);

/// <summary>
/// Compara a branch-base local com a do <c>origin</c> e, quando a pessoa deixa, busca a do servidor. O <c>fetch</c> só atualiza a
/// referência remota (<c>refs/remotes/origin/…</c>): nenhuma branch local, árvore de trabalho ou índice muda. É isso que torna
/// seguro "atualizar a base": o Spock parte do commit buscado e deixa a branch do usuário exatamente como estava.
/// </summary>
public sealed class BaseFreshness(GitExecutor git, GitHubGitAuth? auth = null)
{
    private static readonly TimeSpan FetchTimeout = TimeSpan.FromMinutes(2);

    public async Task<bool> HasOriginAsync(string root, CancellationToken ct) =>
        await git.SucceedsAsync(["remote", "get-url", "origin"], root, ct);

    public async Task<FetchOutcome> FetchAsync(string root, string branch, CancellationToken ct)
    {
        if (!await HasOriginAsync(root, ct))
            return new FetchOutcome(FetchStates.Skipped, null, "O repositório não tem um remoto chamado origin: a base é o que já está neste computador.");

        // Primeiro com o que a máquina já tem (credencial do git, chave ssh). Só se o servidor negar e o remoto for o GitHub é que o
        // login do gh entra, por variável de ambiente, para esta única chamada.
        var result = await FetchOnceAsync(root, branch, null, ct);
        if (result.ExitCode != 0 && GitFailure.ToException(result.StandardError, RepositoryErrorCodes.GitFailed, "").Code == RepositoryErrorCodes.AccessDenied
            && auth is not null
            && RepositoryRemoteParser.KeyOf(await git.TextAsync(["remote", "get-url", "origin"], root, ct)) is { } key
            && await auth.EnvironmentAsync(key.Split('/')[0], ct) is { } credentials)
            result = await FetchOnceAsync(root, branch, credentials, ct);
        if (result.NotFound) return new FetchOutcome(FetchStates.Failed, RepositoryErrorCodes.GitUnavailable, "O git não está instalado neste computador.");
        if (result.TimedOut) return new FetchOutcome(FetchStates.Failed, RepositoryErrorCodes.Timeout, "O servidor demorou demais para responder.");
        if (result.ExitCode == 0) return new FetchOutcome(FetchStates.Fetched, null, null);

        var error = GitFailure.ToException(result.StandardError, RepositoryErrorCodes.GitFailed, "Não consegui buscar a versão mais recente da branch-base.");
        return new FetchOutcome(FetchStates.Failed, error.Code, error.Message);
    }

    private Task<Ports.ProcessResult> FetchOnceAsync(string root, string branch, IReadOnlyDictionary<string, string>? credentials, CancellationToken ct) =>
        git.RunAsync(
            ["-c", "protocol.ext.allow=never", "fetch", "--no-tags", "--no-recurse-submodules", "origin", $"+refs/heads/{branch}:refs/remotes/origin/{branch}"],
            root, ct, FetchTimeout, credentials);

    public async Task<BaseState> ReadAsync(string root, string branch, CancellationToken ct)
    {
        var local = await git.TextAsync(["rev-parse", "--verify", "--quiet", "--end-of-options", $"refs/heads/{branch}"], root, ct);
        var remote = await git.TextAsync(["rev-parse", "--verify", "--quiet", "--end-of-options", $"refs/remotes/origin/{branch}"], root, ct);

        if (local is null && remote is null) return new BaseState(branch, null, null, BaseRelations.Missing, 0, 0);
        if (remote is null) return new BaseState(branch, local, null, BaseRelations.LocalOnly, 0, 0);
        if (local is null) return new BaseState(branch, null, remote, BaseRelations.RemoteOnly, 0, 0);
        if (local == remote) return new BaseState(branch, local, remote, BaseRelations.Same, 0, 0);

        var counts = await git.TextAsync(["rev-list", "--left-right", "--count", $"{local}...{remote}"], root, ct);
        var parts = counts?.Split('\t', ' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts is not { Length: 2 }
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ahead)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var behind))
            return new BaseState(branch, local, remote, BaseRelations.Diverged, 0, 0);

        var relation = ahead > 0 && behind > 0 ? BaseRelations.Diverged : ahead > 0 ? BaseRelations.Ahead : behind > 0 ? BaseRelations.Behind : BaseRelations.Same;
        return new BaseState(branch, local, remote, relation, ahead, behind);
    }
}
