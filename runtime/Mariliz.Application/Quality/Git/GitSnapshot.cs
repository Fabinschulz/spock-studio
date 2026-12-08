namespace Mariliz.Application.Quality.Git;

/// <param name="Added">Nulo quando o git não conta (arquivo novo ainda não rastreado, conflito).</param>
/// <param name="Classification">binary, generated, third-party ou nulo.</param>
public sealed record GitFileChange(string Path, string? OldPath, string Status, int? Added, int? Removed, string? Classification);

public sealed record GitWorkingFile(GitFileChange Change, bool Staged, bool Unstaged);

/// <param name="Hash">Curto (10 caracteres). Sem o e-mail do autor, de propósito.</param>
public sealed record GitCommitSummary(string Hash, string Date, string Author, string Subject);

/// <param name="Path">Relativo à pasta do projeto quando está dentro dela ("." é a própria pasta); fora dela, só o nome da pasta.</param>
public sealed record GitWorktreeInfo(string Path, string? Branch, bool Detached, bool Bare, string? Head, bool Locked, bool Prunable);

public sealed record GitTreeState(int Staged, int Modified, int Untracked, int Conflicted)
{
    public bool Clean => Staged + Modified + Untracked + Conflicted == 0;
}

/// <param name="Ahead">Commits do HEAD que a base não tem; nulo quando não há base.</param>
public sealed record GitBase(string Source, string? Ref, string? Commit, string Reason, int? Ahead, int? Behind);

public sealed record GitSnapshot(
    string State,
    string? Reason,
    string? GitVersion,
    string? Branch,
    bool Detached,
    string? Head,
    string? HeadShort,
    string? Upstream,
    int? UpstreamAhead,
    int? UpstreamBehind,
    GitTreeState? Tree,
    GitBase? Base,
    IReadOnlyList<GitCommitSummary> Commits,
    int CommitsTotal,
    IReadOnlyList<GitFileChange> BranchFiles,
    int BranchFilesTotal,
    IReadOnlyList<GitWorkingFile> WorkingFiles,
    int WorkingFilesTotal,
    IReadOnlyList<GitWorktreeInfo> Worktrees,
    int WorktreesTotal,
    IReadOnlyList<string> Limitations);
