using System.Globalization;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Quality.Git;

public static class GitStates
{
    public const string Repository = "repository";
    public const string NotRepository = "not-repository";
    public const string GitUnavailable = "git-unavailable";
}

public static class GitBaseSources
{
    public const string Argument = "argument";
    public const string Upstream = "upstream";
    public const string DefaultBranch = "default-branch";
    public const string None = "none";
}

public static class GitErrorCodes
{
    public const string InvalidRef = "GIT_INVALID_REF";
    public const string RefNotFound = "GIT_REF_NOT_FOUND";
    public const string Failed = "GIT_FAILED";
    public const string Timeout = "GIT_TIMEOUT";
}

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

/// <summary>
/// O retrato tipado de um repositório para a IDE: branch, árvore de trabalho, commits e arquivos contra uma base, worktrees. Só
/// comandos de leitura, pelo mesmo cuidado do <see cref="GitChangeReader"/> (sem shell, sem monitor de arquivos, sem travar o
/// índice, sem driver de diff). Nunca devolve o conteúdo de um arquivo nem um trecho de diff.
/// </summary>
public sealed class GitRepositoryReader(IProcessRunner runner)
{
    public const int MaxFiles = 200;
    public const int MaxCommits = 20;
    public const int MaxWorktrees = 20;
    public const int MaxSubject = 200;
    public const int MaxAuthor = 100;
    public const int ShortHash = 10;

    // O executor de processos corta a saída em 1.000.000 de caracteres; perto disso a lista pode estar incompleta.
    private const int OutputLimitChars = 990_000;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    private static readonly string[] DefaultBranches = ["main", "master"];

    private sealed record StatusEntry(string Path, string? OldPath, char X, char Y, bool Untracked, bool Conflicted);

    private sealed record StatusInfo(string? Oid, string? Head, string? Upstream, int? Ahead, int? Behind, IReadOnlyList<StatusEntry> Entries);

    public async Task<GitSnapshot> ReadAsync(string root, string? baseRef, CancellationToken ct)
    {
        if (baseRef is not null && !GitChangeReader.IsSafeRef(baseRef))
            throw new EngineException(GitErrorCodes.InvalidRef, "'base' precisa ser uma branch, tag ou commit (sem opções do git, como --algo).");

        var probe = new GitCli(runner, root, GitChangeReader.Env, ct);
        var version = await probe.RunAsync(["--version"]);
        if (version.NotFound) return Without(GitStates.GitUnavailable, "O git não está instalado neste computador.", null);
        var gitVersion = version.StandardOutput.Trim();

        var inside = await probe.RunAsync(["rev-parse", "--is-inside-work-tree"]);
        if (inside.ExitCode != 0 || inside.StandardOutput.Trim() != "true")
        {
            var unsafeOwner = inside.StandardError.Contains("dubious ownership", StringComparison.OrdinalIgnoreCase);
            return Without(GitStates.NotRepository, unsafeOwner
                ? "O git recusou a pasta por ela ser de outro usuário (safe.directory); o Spock não altera essa configuração."
                : "A pasta do projeto não é um repositório git.", gitVersion);
        }

        // O "git diff" renova o índice mesmo com GIT_OPTIONAL_LOCKS=0 (o status não): a leitura roda sobre uma cópia dele, na pasta
        // temporária, e o .git do projeto fica intacto.
        var index = await IndexCopyAsync(probe, root);
        try
        {
            var env = new Dictionary<string, string>(GitChangeReader.Env) { ["GIT_INDEX_FILE"] = index };
            return await SnapshotAsync(new GitCli(runner, root, env, ct), gitVersion, baseRef);
        }
        finally
        {
            foreach (var file in new[] { index, index + ".lock" })
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
    }

    private static async Task<string> IndexCopyAsync(GitCli git, string root)
    {
        var copy = Path.Combine(Path.GetTempPath(), $"spock-git-{Guid.NewGuid():N}.index");
        var located = await git.RunAsync(["rev-parse", "--git-path", "index"]);
        if (located.ExitCode != 0 || located.StandardOutput.Trim() is not { Length: > 0 } relative) return copy;
        try
        {
            var source = Path.GetFullPath(relative, root);
            if (File.Exists(source)) File.Copy(source, copy);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
        }
        return copy;
    }

    private async Task<GitSnapshot> SnapshotAsync(GitCli git, string gitVersion, string? baseRef)
    {
        var prefix = (await git.RunAsync(["rev-parse", "--show-prefix"])).StandardOutput.Trim();
        var status = ParseStatus(await git.ReadOrThrowAsync(["status", "--porcelain=v2", "-z", "--branch", "--untracked-files=all", "--ignore-submodules=dirty", "--", "."]), prefix);

        var limitations = new List<string>
        {
            "Retrato do momento da chamada: o git é lido a cada chamada, sem cache; o que mudar depois não está aqui.",
            "Só leitura: nada é buscado do servidor (fetch), então upstream, adiantado e atrasado valem para o que o repositório local já sabe.",
            "Não conta o que está fora do repositório git nem os arquivos ignorados pelo .gitignore."
        };
        if (prefix.Length > 0)
            limitations.Add("A pasta do projeto é uma subpasta do repositório: as contagens e as listas de arquivos cobrem só ela; os commits são do repositório inteiro.");

        var head = status.Oid is { Length: > 0 } oid && oid != "(initial)" ? oid : null;
        var detached = status.Head == "(detached)";
        var branch = status.Head is { Length: > 0 } name && !detached ? name : null;

        var tree = new GitTreeState(
            status.Entries.Count(entry => !entry.Conflicted && !entry.Untracked && entry.X != '.'),
            status.Entries.Count(entry => !entry.Conflicted && !entry.Untracked && entry.Y != '.'),
            status.Entries.Count(entry => entry.Untracked),
            status.Entries.Count(entry => entry.Conflicted));

        var working = await WorkingFilesAsync(git, status, head, limitations);
        var worktrees = await WorktreesAsync(git);

        var (baseInfo, baseCommit) = await ResolveBaseAsync(git, baseRef, status, head);
        if (baseInfo.Source == GitBaseSources.Upstream)
            limitations.Add("A base é o upstream da branch: o que já foi enviado a ele não conta como diferença. Para comparar com a branch principal, informe 'base'.");
        var commits = new List<GitCommitSummary>();
        var branchFiles = new List<GitFileChange>();
        var commitsTotal = 0;
        var filesTotal = 0;
        if (baseCommit is not null && head is not null)
        {
            int behind;
            (commitsTotal, behind, commits) = await CommitsAsync(git, baseCommit, head);
            (filesTotal, branchFiles) = await BranchFilesAsync(git, baseCommit, head, limitations);
            baseInfo = baseInfo with { Ahead = commitsTotal, Behind = behind };
        }

        if (commitsTotal > MaxCommits) limitations.Add($"A branch tem {commitsTotal} commits desde a base; só os {MaxCommits} mais recentes estão na lista.");
        if (filesTotal > MaxFiles) limitations.Add($"A branch alterou {filesTotal} arquivos contra a base; só os primeiros {MaxFiles} estão na lista (o total é real).");
        if (working.Count > MaxFiles) limitations.Add($"A pasta de trabalho tem {working.Count} arquivos alterados; só os primeiros {MaxFiles} estão na lista (o total é real).");
        if (worktrees.Count > MaxWorktrees) limitations.Add($"O repositório tem {worktrees.Count} worktrees; só os primeiros {MaxWorktrees} estão na lista.");
        if (working.Any(file => file.Change.Status == FileStatuses.Untracked))
            limitations.Add("Arquivos novos ainda não rastreados aparecem sem contagem de linhas: o Spock não lê o conteúdo deles aqui.");
        limitations.Add("A classificação (binário, gerado, de terceiros) vem do caminho e do que o git informa; um arquivo gerado reconhecível só pelo cabeçalho não é identificado aqui.");

        return new GitSnapshot(GitStates.Repository, null, gitVersion, branch, detached, head, head is null ? null : Short(head),
            status.Upstream, status.Ahead, status.Behind, tree, baseInfo, commits, commitsTotal, [.. branchFiles.Take(MaxFiles)], filesTotal,
            [.. working.Take(MaxFiles)], working.Count, [.. worktrees.Take(MaxWorktrees)], worktrees.Count, limitations);
    }

    private static GitSnapshot Without(string state, string reason, string? gitVersion) =>
        new(state, reason, gitVersion, null, false, null, null, null, null, null, null, null, [], 0, [], 0, [], 0, [], 0,
            ["Retrato do momento da chamada: o git é lido a cada chamada, sem cache.", "Só leitura: o Spock não inicia repositório nem altera configuração do git."]);

    private async Task<(GitBase Base, string? Commit)> ResolveBaseAsync(GitCli git, string? baseRef, StatusInfo status, string? head)
    {
        if (baseRef is not null)
        {
            var requested = head is null ? null : await git.ResolveAsync(baseRef);
            if (requested is null)
                throw new EngineException(GitErrorCodes.RefNotFound, head is null
                    ? "O repositório ainda não tem nenhum commit: não há base para comparar."
                    : "A referência 'base' não existe neste repositório.");
            return (new GitBase(GitBaseSources.Argument, baseRef.Trim(), Short(requested), "Informada no argumento 'base'.", null, null), requested);
        }

        if (head is null)
            return (new GitBase(GitBaseSources.None, null, null, "O repositório ainda não tem nenhum commit: não há com o que comparar.", null, null), null);

        var upstreamGone = false;
        if (status.Upstream is { Length: > 0 } upstream)
        {
            if (await git.ResolveAsync(upstream) is { } upstreamCommit)
                return (new GitBase(GitBaseSources.Upstream, upstream, Short(upstreamCommit), $"O upstream da branch ({upstream}).", null, null), upstreamCommit);
            upstreamGone = true;
        }

        foreach (var name in DefaultBranches)
        {
            if (await git.ResolveAsync("refs/heads/" + name) is not { } commit) continue;
            var why = upstreamGone ? $"O upstream {status.Upstream} não existe mais; usada a branch local {name}." : $"A branch não tem upstream; usada a branch local {name}.";
            return (new GitBase(GitBaseSources.DefaultBranch, name, Short(commit), why, null, null), commit);
        }

        return (new GitBase(GitBaseSources.None, null, null,
            "A branch não tem upstream e não há branch local main nem master: informe 'base' para comparar.", null, null), null);
    }

    // O "..." com --left-right --count devolve "só na base, só no HEAD": atrasado e adiantado em relação à base.
    private async Task<(int Ahead, int Behind, List<GitCommitSummary> Commits)> CommitsAsync(GitCli git, string baseCommit, string head)
    {
        var counted = await git.RunAsync(["rev-list", "--left-right", "--count", $"{baseCommit}...{head}"]);
        int total = 0, late = 0;
        if (counted.ExitCode == 0 && counted.StandardOutput.Trim().Split('\t', ' ', StringSplitOptions.RemoveEmptyEntries) is [var left, var right])
            (late, total) = (Int(left) ?? 0, Int(right) ?? 0);
        if (total == 0) return (0, late, []);

        var log = await git.RunAsync(["log", "-n", MaxCommits.ToString(CultureInfo.InvariantCulture), "--no-color", "--no-show-signature", "-z",
            "--format=%H%x1f%aI%x1f%an%x1f%s", $"{baseCommit}..{head}", "--"]);
        var commits = new List<GitCommitSummary>();
        if (log.ExitCode != 0) return (total, late, commits);
        foreach (var record in log.StandardOutput.TrimEnd('\n').Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = record.Trim('\n').Split('\u001f');
            if (fields.Length < 4) continue;
            var hash = fields[0];
            commits.Add(new GitCommitSummary(hash[..Math.Min(ShortHash, hash.Length)], fields[1], Clip(Clean(fields[2]), MaxAuthor),
                Clip(SecretScanner.RedactLines(Clean(string.Join('\u001f', fields[3..]))), MaxSubject)));
        }
        return (total, late, commits);
    }

    private async Task<(int Total, List<GitFileChange> Files)> BranchFilesAsync(GitCli git, string baseCommit, string head, List<string> limitations)
    {
        var mergeBase = await git.RunAsync(["merge-base", baseCommit, head]);
        if (mergeBase.ExitCode != 0 || string.IsNullOrWhiteSpace(mergeBase.StandardOutput))
        {
            limitations.Add("A branch e a base não têm um ancestral em comum: a lista de arquivos da branch não pôde ser montada.");
            return (0, []);
        }

        var origin = mergeBase.StandardOutput.Trim();
        var common = new[] { "--no-ext-diff", "--no-textconv", "--no-color", "-M", "--relative", origin, head, "--", "." };
        var names = await git.ReadOrThrowAsync(["diff", "--name-status", "-z", .. common]);
        var numbers = await git.ReadOrThrowAsync(["diff", "--numstat", "-z", .. common]);
        if (names.Length >= OutputLimitChars || numbers.Length >= OutputLimitChars)
            limitations.Add("A diferença é grande demais para ser lida inteira: o fim da lista de arquivos da branch ficou de fora.");

        var counts = ParseNumstat(numbers);
        var files = new List<GitFileChange>();
        foreach (var (status, path, oldPath) in ParseNameStatus(names))
        {
            counts.TryGetValue(path, out var number);
            files.Add(Build(path, oldPath, status, number));
        }
        return (files.Count, files);
    }

    private async Task<List<GitWorkingFile>> WorkingFilesAsync(GitCli git, StatusInfo status, string? head, List<string> limitations)
    {
        var numbers = new Dictionary<string, Counts>(StringComparer.Ordinal);
        if (status.Entries.Any(entry => !entry.Untracked && !entry.Conflicted))
        {
            // Sem commit não há HEAD: o que está no índice é "tudo novo".
            var against = head is null ? new[] { "--cached" } : [head];
            var output = await git.ReadOrThrowAsync(["diff", "--numstat", "-z", "--no-ext-diff", "--no-textconv", "--no-color", "-M", "--relative", .. against, "--", "."]);
            if (output.Length >= OutputLimitChars) limitations.Add("A diferença da pasta de trabalho é grande demais para ser lida inteira: as contagens de linhas do fim da lista ficaram de fora.");
            numbers = ParseNumstat(output);
        }

        var files = new List<GitWorkingFile>();
        foreach (var entry in status.Entries)
        {
            var state = entry.Conflicted ? FileStatuses.Conflicted : entry.Untracked ? FileStatuses.Untracked : StatusOf(entry);
            numbers.TryGetValue(entry.Path, out var number);
            var change = entry.Untracked || entry.Conflicted
                ? Build(entry.Path, null, state, NoCounts)
                : Build(entry.Path, entry.OldPath, state, number);
            files.Add(new GitWorkingFile(change, !entry.Untracked && !entry.Conflicted && entry.X != '.', !entry.Untracked && !entry.Conflicted && entry.Y != '.'));
        }
        return files;
    }

    private static string StatusOf(StatusEntry entry)
    {
        if (entry.OldPath is not null || entry.X == 'R' || entry.Y == 'R') return FileStatuses.Renamed;
        if (entry.X == 'D' || entry.Y == 'D') return FileStatuses.Deleted;
        if (entry.X is 'A' or 'C' || entry.Y is 'A' or 'C') return FileStatuses.Added;
        return FileStatuses.Modified;
    }

    private async Task<List<GitWorktreeInfo>> WorktreesAsync(GitCli git)
    {
        var listed = await git.RunAsync(["worktree", "list", "--porcelain"]);
        var result = new List<GitWorktreeInfo>();
        if (listed.ExitCode != 0) return result;

        string? path = null, headCommit = null, branch = null;
        bool detached = false, bare = false, locked = false, prunable = false;
        void Flush()
        {
            if (path is not null)
                result.Add(new GitWorktreeInfo(DisplayPath(git.Root, path), branch, detached, bare, headCommit is null ? null : headCommit[..Math.Min(ShortHash, headCommit.Length)], locked, prunable));
            (path, headCommit, branch, detached, bare, locked, prunable) = (null, null, null, false, false, false, false);
        }

        foreach (var line in listed.StandardOutput.Split('\n'))
        {
            if (line.Length == 0) { Flush(); continue; }
            var space = line.IndexOf(' ');
            var key = space < 0 ? line : line[..space];
            var value = space < 0 ? "" : line[(space + 1)..];
            switch (key)
            {
                case "worktree": Flush(); path = value; break;
                case "HEAD": headCommit = value; break;
                case "branch": branch = value.StartsWith("refs/heads/", StringComparison.Ordinal) ? value["refs/heads/".Length..] : value; break;
                case "detached": detached = true; break;
                case "bare": bare = true; break;
                case "locked": locked = true; break;
                case "prunable": prunable = true; break;
            }
        }
        Flush();
        return result;
    }

    // Dentro da pasta do projeto, o caminho relativo a ela; fora, só o nome da pasta (o resto é caminho da máquina da pessoa).
    private static string DisplayPath(string root, string worktree)
    {
        var trimmed = worktree.TrimEnd('/', '\\');
        try
        {
            var relative = Path.GetRelativePath(root, trimmed).Replace('\\', '/');
            if (relative == ".") return ".";
            if (!relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative)) return relative;
        }
        catch (ArgumentException)
        {
        }
        var name = trimmed[(trimmed.LastIndexOfAny(['/', '\\']) + 1)..];
        return name.Length == 0 ? "(sem nome)" : name;
    }

    private readonly record struct Counts(int? Added, int? Removed, bool Binary);

    private static readonly Counts NoCounts = new(null, null, false);

    // O caminho decide gerado e de terceiros; binário é o que o git diz na contagem de linhas.
    private static GitFileChange Build(string path, string? oldPath, string status, Counts counts)
    {
        var reason = FileClassifier.SkipReason(new ChangedFile(path, oldPath, status, 0, 0, [], null));
        return new GitFileChange(path, oldPath, status, counts.Added, counts.Removed, reason ?? (counts.Binary ? SkipReasons.Binary : null));
    }

    private static Dictionary<string, Counts> ParseNumstat(string output)
    {
        var result = new Dictionary<string, Counts>(StringComparer.Ordinal);
        var tokens = output.TrimEnd('\n').Split('\0');
        for (var i = 0; i < tokens.Length; i++)
        {
            if (tokens[i].Length == 0) continue;
            var fields = tokens[i].Split('\t', 3);
            if (fields.Length < 3) continue;
            var path = fields[2];
            // Renomeação: o terceiro campo vem vazio e os dois caminhos (antigo, novo) vêm nos dois itens seguintes.
            if (path.Length == 0)
            {
                if (i + 2 >= tokens.Length) break;
                path = tokens[i + 2];
                i += 2;
            }
            var binary = fields[0] == "-";
            result[path] = new Counts(binary ? null : Int(fields[0]), binary ? null : Int(fields[1]), binary);
        }
        return result;
    }

    private static IEnumerable<(string Status, string Path, string? OldPath)> ParseNameStatus(string output)
    {
        var tokens = output.TrimEnd('\n').Split('\0');
        for (var i = 0; i < tokens.Length; i++)
        {
            var code = tokens[i];
            if (code.Length == 0) continue;
            if (code[0] is 'R' or 'C')
            {
                if (i + 2 >= tokens.Length) yield break;
                var (old, path) = (tokens[i + 1], tokens[i + 2]);
                i += 2;
                yield return (code[0] == 'R' ? FileStatuses.Renamed : FileStatuses.Added, path, code[0] == 'R' ? old : null);
                continue;
            }
            if (i + 1 >= tokens.Length) yield break;
            var changed = tokens[++i];
            yield return (code[0] switch { 'A' => FileStatuses.Added, 'D' => FileStatuses.Deleted, 'U' => FileStatuses.Conflicted, _ => FileStatuses.Modified }, changed, null);
        }
    }

    // O formato v2 com -z: cabeçalhos "# ...", entradas "1 ..." (comum), "2 ..." (renomeada, com o caminho antigo no item seguinte),
    // "u ..." (conflito) e "? ..." (não rastreado). Os caminhos são da raiz do repositório; aqui voltam relativos à pasta do projeto.
    private static StatusInfo ParseStatus(string output, string prefix)
    {
        string? oid = null, head = null, upstream = null;
        int? ahead = null, behind = null;
        var entries = new List<StatusEntry>();
        var tokens = output.TrimEnd('\n').Split('\0');
        for (var i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            if (token.Length < 2) continue;
            switch (token[0])
            {
                case '#':
                    var header = token.Split(' ', 3);
                    if (header.Length < 3) break;
                    switch (header[1])
                    {
                        case "branch.oid": oid = header[2]; break;
                        case "branch.head": head = header[2]; break;
                        case "branch.upstream": upstream = header[2]; break;
                        case "branch.ab":
                            var counts = header[2].Split(' ');
                            if (counts.Length == 2) (ahead, behind) = (Int(counts[0].TrimStart('+')), Int(counts[1].TrimStart('-')));
                            break;
                    }
                    break;
                case '1' when token.Split(' ', 9) is { Length: 9 } ordinary && Under(prefix, ordinary[8]) is { } path:
                    entries.Add(new StatusEntry(path, null, ordinary[1][0], ordinary[1][1], false, false));
                    break;
                case '2' when token.Split(' ', 10) is { Length: 10 } renamed:
                    var original = i + 1 < tokens.Length ? tokens[++i] : null;
                    if (Under(prefix, renamed[9]) is { } renamedPath)
                        entries.Add(new StatusEntry(renamedPath, original is null ? null : Under(prefix, original) ?? original, renamed[1][0], renamed[1][1], false, false));
                    break;
                case 'u' when token.Split(' ', 11) is { Length: 11 } conflict && Under(prefix, conflict[10]) is { } conflictPath:
                    entries.Add(new StatusEntry(conflictPath, null, 'U', 'U', false, true));
                    break;
                case '?' when Under(prefix, token[2..]) is { } untracked:
                    entries.Add(new StatusEntry(untracked, null, '.', '.', true, false));
                    break;
            }
        }
        return new StatusInfo(oid, head, upstream, ahead, behind, entries);
    }

    private static string? Under(string prefix, string path) =>
        prefix.Length == 0 ? path : path.StartsWith(prefix, StringComparison.Ordinal) ? path[prefix.Length..] : null;

    private static int? Int(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static string Short(string commit) => commit[..Math.Min(ShortHash, commit.Length)];

    // Uma linha só, sem caractere de controle: o assunto e o nome vêm do histórico, que qualquer pessoa pôde escrever.
    private static string Clean(string text) => new([.. text.Select(c => char.IsControl(c) ? ' ' : c)]);

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..(max - 1)].TrimEnd() + "…";

    // Uma sessão de leitura: a pasta, o ambiente e o cancelamento, para os comandos não repetirem os três.
    private sealed class GitCli(IProcessRunner runner, string root, IReadOnlyDictionary<string, string> env, CancellationToken ct)
    {
        public string Root => root;

        // O executor devolve a saída linha a linha com o fim de linha do sistema (CRLF no Windows), inclusive depois de listas
        // separadas por NUL: aqui tudo volta a ser LF, que é o que o git escreve.
        public async Task<ProcessResult> RunAsync(IReadOnlyList<string> arguments)
        {
            var result = await runner.RunAsync(new ProcessSpec("git", [.. GitChangeReader.Prefix, .. arguments], root, Timeout, Environment: env), ct);
            return result with { StandardOutput = result.StandardOutput.Replace("\r\n", "\n") };
        }

        public async Task<string> ReadOrThrowAsync(IReadOnlyList<string> arguments)
        {
            var result = await RunAsync(arguments);
            if (result.TimedOut) throw new EngineException(GitErrorCodes.Timeout, "O git demorou demais para responder.");
            if (result.ExitCode != 0) throw new EngineException(GitErrorCodes.Failed, "O git não conseguiu ler o repositório.");
            return result.StandardOutput;
        }

        public async Task<string?> ResolveAsync(string reference)
        {
            var result = await RunAsync(["rev-parse", "--verify", "--quiet", "--end-of-options", reference.Trim() + "^{commit}"]);
            return result.ExitCode == 0 && result.StandardOutput.Trim() is { Length: > 0 } commit ? commit : null;
        }
    }
}
