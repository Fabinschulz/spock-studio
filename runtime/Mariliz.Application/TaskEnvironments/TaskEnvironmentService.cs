using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.TaskEnvironments;

/// <summary>O ambiente de uma tarefa: onde está a worktree, de onde ela partiu e onde o pedido ao agente foi guardado.</summary>
public sealed record TaskEnvironment(
    string ProjectId,
    string Branch,
    /// <summary><c>ready</c> (a worktree existe e é desta branch) ou <c>absent</c>.</summary>
    string State,
    string? Base,
    string? WorktreePath,
    string? BriefPath,
    /// <summary>Verdadeiro só na chamada que criou a worktree; repetir o preparo devolve o mesmo ambiente com falso.</summary>
    bool Created,
    DateTimeOffset? PreparedAt);

/// <summary>
/// Prepara, a pedido da pessoa, o ambiente isolado de uma tarefa: uma worktree do repositório do projeto, numa branch
/// <c>spock/…</c>, guardada na pasta de dados do Spock e não dentro do projeto. A pasta do projeto, a árvore de trabalho e a
/// branch em uso não mudam; o que o git grava no repositório é a branch nova e o registro da worktree, e nada além disso. Os
/// hooks do projeto não rodam (o checkout sai com os hooks desligados) e nada vai à rede. O pedido ao agente fica ao lado da
/// worktree, nunca dentro dela, para não virar arquivo solto no que o agente pode commitar. Repetir o preparo não cria outra
/// worktree nem recria a branch.
/// </summary>
public sealed partial class TaskEnvironmentService(WorkspaceAuthorizer workspace, IProcessRunner runner, IProjectFilesFactory files, string dataRoot, IClock clock)
{
    public const int MaxBriefChars = 30_000;
    public const string Folder = "tasks";
    private const string WorktreeFolder = "worktree";
    private const int MaxSlug = 20;
    private const string BranchPrefix = "spock/";
    private const string RecordFile = "environment.json";
    private static readonly TimeSpan GitTimeout = TimeSpan.FromMinutes(3);
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [GeneratedRegex(@"^spock/[a-z0-9][a-z0-9._-]{0,78}$")]
    private static partial Regex BranchPattern();

    [GeneratedRegex(@"^[A-Za-z0-9._-]{1,64}$")]
    private static partial Regex ProjectIdPattern();

    private sealed record Record(string Branch, string Base, DateTimeOffset PreparedAt);

    public static bool IsTaskBranch(string? branch) =>
        branch is not null && BranchPattern().IsMatch(branch) && !branch.Contains("..", StringComparison.Ordinal)
        && !branch.EndsWith('.') && !branch.EndsWith(".lock", StringComparison.Ordinal);

    /// <summary>O harness que o projeto já tem. Só leitura da pasta do projeto; o ambiente da tarefa não entra.</summary>
    public ProjectHarness HarnessOf(string projectId) => ProjectHarnessDetector.Detect(projectId, files.Open(workspace.RequireRoot(projectId)));

    public async Task<TaskEnvironment> StatusAsync(string projectId, string branch, CancellationToken ct)
    {
        var root = workspace.RequireRoot(projectId);
        var paths = PathsFor(projectId, Require(branch));
        var git = new Git(runner, root, ct);
        return await ReadAsync(git, projectId, branch, paths, created: false) ?? Absent(projectId, branch);
    }

    public async Task<TaskEnvironment> PrepareAsync(string projectId, string branch, string brief, CancellationToken ct)
    {
        var root = workspace.RequireRoot(projectId);
        var text = brief.Replace("\r\n", "\n").Trim();
        if (text.Length is 0 or > MaxBriefChars)
            throw new ParamException($"O pedido ao agente precisa ter entre 1 e {MaxBriefChars} caracteres.");
        var paths = PathsFor(projectId, Require(branch));
        var git = new Git(runner, root, ct);

        await Gate.WaitAsync(ct);
        try
        {
            var inside = await git.RunAsync(["rev-parse", "--is-inside-work-tree"], root);
            if (inside.ExitCode != 0 || inside.StandardOutput.Trim() != "true")
                throw new EngineException("TASKENV_NOT_REPOSITORY", "A pasta do projeto não é um repositório git: sem ele não há como isolar a tarefa numa worktree.");

            if (await ReadAsync(git, projectId, branch, paths, created: false) is { } existing)
            {
                WriteBrief(paths.Brief, text);
                return existing;
            }
            if (Directory.Exists(paths.Worktree) || File.Exists(paths.Worktree))
                throw new EngineException("TASKENV_PATH_TAKEN", "Já existe uma pasta no lugar da worktree desta tarefa e ela não é uma worktree deste projeto. O Spock não a apaga: remova-a ou escolha outra branch.");

            var baseRef = await BaseRefAsync(git, root);
            var branchExists = (await git.RunAsync(["rev-parse", "--verify", "--quiet", "--end-of-options", $"refs/heads/{branch}"], root)).ExitCode == 0;
            Directory.CreateDirectory(paths.Folder);

            // Hooks desligados: o motor não executa código do projeto. A worktree entra na pasta de dados, fora do projeto.
            List<string> add = ["-c", "core.longpaths=true", "-c", $"core.hooksPath={Path.Combine(paths.Folder, "sem-hooks")}", "worktree", "add"];
            if (branchExists) add.AddRange([paths.Worktree, branch]);
            else add.AddRange(["-b", branch, paths.Worktree, baseRef]);

            var added = await git.RunAsync(add, root, GitTimeout);
            if (added.TimedOut) throw new EngineException("TASKENV_GIT_TIMEOUT", "O git demorou demais para criar a worktree.");
            if (added.ExitCode != 0) throw Failure(added.StandardError);

            WriteBrief(paths.Brief, text);
            var record = new Record(branch, branchExists ? $"refs/heads/{branch}" : baseRef, clock.UtcNow);
            File.WriteAllText(paths.Record, JsonSerializer.Serialize(record, Json), new UTF8Encoding(false));
            return new TaskEnvironment(projectId, branch, "ready", record.Base, paths.Worktree, paths.Brief, Created: true, record.PreparedAt);
        }
        finally
        {
            Gate.Release();
        }
    }

    private sealed record Paths(string Folder, string Worktree, string Brief, string Record);

    private Paths PathsFor(string projectId, string branch)
    {
        if (!ProjectIdPattern().IsMatch(projectId)) throw new ParamException("Projeto inválido.");
        var folder = EnvironmentFolder(dataRoot, projectId, branch);
        return new Paths(folder, Path.Combine(folder, WorktreeFolder), Path.Combine(folder, "pedido-ao-agente.md"), Path.Combine(folder, RecordFile));
    }

    /// <summary>
    /// A pasta do ambiente: um trecho legível da branch e seis hexadecimais de (projeto, branch). Curta de propósito: no Windows o
    /// git de quem trabalha na worktree (o agente, o Spock) recusa caminhos acima de 259 caracteres, e só a criação leva a opção que
    /// os permite. Com o nome inteiro da branch e o projeto no caminho, uma branch de 40 letras já passava do limite num projeto com
    /// arquivos de 140 caracteres; assim o prefixo fica em cerca de 80 mesmo com um usuário de nome longo.
    /// </summary>
    public static string EnvironmentFolder(string dataRoot, string projectId, string branch)
    {
        var slug = branch[BranchPrefix.Length..];
        if (slug.Length > MaxSlug) slug = slug[..MaxSlug];
        slug = slug.TrimEnd('.', '-', '_');
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{projectId}\n{branch}")))[..6].ToLowerInvariant();
        return Path.Combine(dataRoot, Folder, $"{slug}-{hash}");
    }

    private static string Require(string branch) =>
        IsTaskBranch(branch) ? branch : throw new ParamException("A branch da tarefa precisa começar com 'spock/' e ter só letras minúsculas, números, '.', '_' e '-'.");

    private static TaskEnvironment Absent(string projectId, string branch) => new(projectId, branch, "absent", null, null, null, false, null);

    // Pronto só se a worktree existe E o git a conhece nesta branch: uma pasta qualquer no mesmo lugar não conta.
    private static async Task<TaskEnvironment?> ReadAsync(Git git, string projectId, string branch, Paths paths, bool created)
    {
        if (!Directory.Exists(paths.Worktree)) return null;
        var listed = await git.RunAsync(["worktree", "list", "--porcelain"], git.Root);
        if (listed.ExitCode != 0 || !RegisteredFor(listed.StandardOutput, paths.Worktree, branch)) return null;
        Record? record = null;
        try
        {
            record = File.Exists(paths.Record) ? JsonSerializer.Deserialize<Record>(File.ReadAllText(paths.Record), Json) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
        }
        return new TaskEnvironment(projectId, branch, "ready", record?.Base, paths.Worktree, File.Exists(paths.Brief) ? paths.Brief : null, created, record?.PreparedAt);
    }

    private static bool RegisteredFor(string porcelain, string worktree, string branch)
    {
        string? current = null;
        foreach (var line in porcelain.Split('\n'))
        {
            if (line.StartsWith("worktree ", StringComparison.Ordinal)) current = line["worktree ".Length..].Trim();
            else if (line.Trim() == $"branch refs/heads/{branch}" && current is not null && SamePath(current, worktree)) return true;
        }
        return false;
    }

    private static bool SamePath(string left, string right)
    {
        static string Normal(string path) => Path.GetFullPath(path).Replace('\\', '/').TrimEnd('/');
        return string.Equals(Normal(left), Normal(right), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    // A base da tarefa é a branch padrão do repositório, não o que estiver aberto no momento: o PR é contra ela. Sem rede, sem fetch.
    private static async Task<string> BaseRefAsync(Git git, string root)
    {
        var remote = await git.RunAsync(["symbolic-ref", "--quiet", "refs/remotes/origin/HEAD"], root);
        if (remote.ExitCode == 0 && remote.StandardOutput.Trim() is { Length: > 0 } symbolic && symbolic.StartsWith("refs/remotes/", StringComparison.Ordinal)
            && GitChangeReader.IsSafeRef(symbolic) && (await git.RunAsync(["rev-parse", "--verify", "--quiet", "--end-of-options", symbolic], root)).ExitCode == 0)
            return symbolic["refs/remotes/".Length..];
        foreach (var name in new[] { "main", "master" })
            if ((await git.RunAsync(["rev-parse", "--verify", "--quiet", "--end-of-options", $"refs/heads/{name}"], root)).ExitCode == 0) return name;
        return "HEAD";
    }

    private static void WriteBrief(string path, string text)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, text + "\n", new UTF8Encoding(false));
        File.Move(temp, path, overwrite: true);
    }

    private static EngineException Failure(string error)
    {
        var line = error.Split('\n').Select(item => item.Trim()).FirstOrDefault(item => item.Length > 0) ?? "falha desconhecida";
        if (line.Length > 300) line = line[..300];
        var inUse = error.Contains("already checked out", StringComparison.OrdinalIgnoreCase) || error.Contains("already used by worktree", StringComparison.OrdinalIgnoreCase);
        return inUse
            ? new EngineException("TASKENV_BRANCH_IN_USE", "A branch da tarefa já está aberta em outra pasta do projeto. Feche essa pasta ou escolha outra branch.")
            : new EngineException("TASKENV_GIT_FAILED", $"O git não conseguiu criar a worktree: {line}");
    }

    // Só o necessário e sem shell, hooks nem prompts. A pasta de trabalho é sempre a do projeto autorizado.
    private sealed class Git(IProcessRunner runner, string root, CancellationToken ct)
    {
        public string Root => root;

        public async Task<ProcessResult> RunAsync(IReadOnlyList<string> arguments, string workingDirectory, TimeSpan? timeout = null)
        {
            var result = await runner.RunAsync(
                new ProcessSpec("git", [.. GitChangeReader.Prefix, .. arguments], workingDirectory, timeout ?? TimeSpan.FromSeconds(30), Environment: GitChangeReader.Env), ct);
            return result with { StandardOutput = result.StandardOutput.Replace("\r\n", "\n") };
        }
    }
}
