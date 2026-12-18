using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Intelligence;
using Mariliz.Application.Persistence;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Repositories;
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

/// <summary>O que a worktree precisa saber da base: a referência do git de onde ela parte e de onde essa referência veio.</summary>
/// <param name="Ref">Referência do git (<c>develop</c>, <c>origin/develop</c>, um commit); é de onde a branch da tarefa é cortada.</param>
/// <param name="Branch">O nome lógico da branch-base (<c>develop</c>), para o registro e para o contrato com o agente.</param>
/// <param name="Kind"><c>local</c> (pasta do projeto da pessoa) ou <c>clone</c> (clone gerenciado pelo Spock).</param>
public sealed record TaskBase(string Ref, string Branch, string Kind, string? RepositoryUrl);

public static class WorkspaceKinds
{
    public const string Local = "local";
    public const string Clone = "clone";
}

/// <summary>O que o Spock guarda ao lado de cada worktree. Registros antigos não têm os campos novos (nulos).</summary>
public sealed record TaskEnvironmentRecord(
    string Branch, string Base, DateTimeOffset PreparedAt,
    string? ProjectId = null, string? BaseBranch = null, string? BaseCommit = null, string? Kind = null, string? RepositoryUrl = null,
    bool? BranchCreated = null, IntelligenceCarry? Intelligence = null);

/// <summary>
/// Prepara, a pedido da pessoa, o ambiente isolado de uma tarefa: uma worktree do repositório do projeto, numa branch
/// <c>spock/tipo/CHAVE-N-slug</c> (ou a antiga <c>spock/slug</c>), guardada na pasta de dados do Spock e não dentro do projeto. A pasta do projeto, a árvore de trabalho e a
/// branch em uso não mudam; o que o git grava no repositório é a branch nova e o registro da worktree, e nada além disso. Os
/// hooks do projeto não rodam (o checkout sai com os hooks desligados) e nada vai à rede. O pedido ao agente fica ao lado da
/// worktree, nunca dentro dela, para não virar arquivo solto no que o agente pode commitar. Repetir o preparo não cria outra
/// worktree nem recria a branch.
/// </summary>
public sealed partial class TaskEnvironmentService(
    WorkspaceAuthorizer workspace, IProcessRunner runner, IProjectFilesFactory files, IFileSystem fs, string dataRoot, IClock clock, MachineProbe? machine = null)
{
    private readonly GitExecutor _executor = new(runner, Path.Combine(dataRoot, "sem-hooks"));
    private readonly HarnessVersioningChecker _versioning = new(new GitExecutor(runner, Path.Combine(dataRoot, "sem-hooks")), files);

    public const int MaxBriefChars = 30_000;
    public const string Folder = "tasks";
    private const string WorktreeFolder = "worktree";
    private const int MaxSlug = 20;
    /// <summary>O que prova que a branch foi pedida pelo Spock: o nome do time (<c>tipo/CHAVE-N-slug</c>) vai depois dele.</summary>
    public const string BranchPrefix = "spock/";
    private const string RecordFile = "environment.json";
    private static readonly TimeSpan GitTimeout = TimeSpan.FromMinutes(3);
    // Um por repositório: o git trava o próprio repositório durante o checkout, então duas tarefas do mesmo projeto esperam uma pela outra,
    // mas tarefas de projetos diferentes seguem juntas.
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.OrdinalIgnoreCase);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // spock/feat/ABC-123-corrigir-timeout: o padrão do time com o prefixo do Spock na frente. O tipo é opcional e de uma lista fechada
    // (as branches antigas, spock/abc-123-x, não têm); o nome é só ASCII sem espaço.
    [GeneratedRegex(@"^spock/(?:(?:feat|fix|docs|refactor|chore|ci|test|perf|build|style)/)?[A-Za-z0-9][A-Za-z0-9._-]{0,78}$")]
    private static partial Regex BranchPattern();

    [GeneratedRegex(@"^[A-Za-z0-9._-]{1,64}$")]
    private static partial Regex ProjectIdPattern();

    public const string BranchFormat = "spock/tipo/nome (o tipo, opcional, é feat, fix, docs, refactor, chore, ci, test, perf, build ou style), com o nome só de letras, números, '.', '_' e '-'";

    public static bool IsTaskBranch(string? branch) =>
        branch is not null && BranchPattern().IsMatch(branch) && !branch.Contains("..", StringComparison.Ordinal)
        && !branch.EndsWith('.') && !branch.EndsWith(".lock", StringComparison.Ordinal);

    /// <summary>O harness que o projeto já tem. Só leitura da pasta do projeto; o ambiente da tarefa não entra.</summary>
    public ProjectHarness HarnessOf(string projectId) => ProjectHarnessDetector.Detect(projectId, files.Open(workspace.RequireRoot(projectId)));

    /// <summary>O harness do projeto, com a conferência de que o que o Spock aplicou está na base padrão (a de <see cref="VersioningAsync"/>).</summary>
    public async Task<ProjectHarness> HarnessWithVersioningAsync(string projectId, CancellationToken ct) =>
        HarnessOf(projectId) with
        {
            Versioning = await VersioningAsync(projectId, ct),
            Intelligence = IntelligenceInspector.Inspect(files.Open(workspace.RequireRoot(projectId)), machine)
        };

    /// <summary>
    /// O Harness aplicado na pasta do projeto está no commit de onde a próxima tarefa partiria (develop, master ou main, sem rede)? Só
    /// leitura. Quem já escolheu a base confere contra ela, com <see cref="HarnessVersioningChecker"/>.
    /// </summary>
    public async Task<HarnessVersioning> VersioningAsync(string projectId, CancellationToken ct)
    {
        var root = workspace.RequireRoot(projectId);
        if (!_versioning.IsApplied(root)) return HarnessVersioningChecker.NotApplied;
        try
        {
            var origin = await DefaultBaseAsync(new Git(_executor, root, ct), root, ct);
            return await _versioning.CheckAsync(root, origin.Ref, origin.Branch, ct);
        }
        catch (EngineException)
        {
            // Sem base conhecida (ou fora de um repositório) não há com o que comparar: a pessoa decide a base ao preparar.
            return HarnessVersioning.Undetermined;
        }
    }

    public async Task<TaskEnvironment> StatusAsync(string projectId, string branch, CancellationToken ct)
    {
        var root = workspace.RequireRoot(projectId);
        var paths = PathsFor(projectId, Require(branch));
        var git = new Git(_executor, root, ct);
        return await ReadAsync(git, projectId, branch, paths, created: false) ?? Absent(projectId, branch);
    }

    public Task<TaskEnvironment> PrepareAsync(string projectId, string branch, string brief, CancellationToken ct) =>
        PrepareAsync(projectId, branch, brief, null, ct);

    /// <param name="taskBase">
    /// De onde a branch da tarefa é cortada. Nulo: a regra <c>develop</c> → <c>master</c> → <c>main</c> sobre o que o repositório já
    /// tem (sem rede). Ignorado quando a worktree já existe: retomar nunca troca a base de um trabalho em andamento.
    /// </param>
    public async Task<TaskEnvironment> PrepareAsync(string projectId, string branch, string brief, TaskBase? taskBase, CancellationToken ct)
    {
        var root = workspace.RequireRoot(projectId);
        var text = brief.Replace("\r\n", "\n").Trim();
        if (text.Length is 0 or > MaxBriefChars)
            throw new ParamException($"O pedido ao agente precisa ter entre 1 e {MaxBriefChars} caracteres.");
        var paths = PathsFor(projectId, Require(branch));
        var git = new Git(_executor, root, ct);

        var gate = Gates.GetOrAdd(Path.GetFullPath(root), _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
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
            if (fs.DirectoryExists(paths.Worktree) || fs.FileExists(paths.Worktree))
                throw new EngineException("TASKENV_PATH_TAKEN", "Já existe uma pasta no lugar da worktree desta tarefa e ela não é uma worktree deste projeto. O Spock não a apaga: remova-a ou escolha outra branch.");

            var origin = taskBase ?? await DefaultBaseAsync(git, root, ct);
            if (!GitChangeReader.IsSafeRef(origin.Ref) || (await git.RunAsync(["rev-parse", "--verify", "--quiet", "--end-of-options", origin.Ref], root)).ExitCode != 0)
                throw new EngineException(RepositoryErrorCodes.BaseInvalid, "A base da tarefa não existe neste repositório.");
            var branchExists = (await git.RunAsync(["rev-parse", "--verify", "--quiet", "--end-of-options", $"refs/heads/{branch}"], root)).ExitCode == 0;
            fs.CreateDirectory(paths.Folder);

            // Hooks desligados (o executor já os desliga): o motor não executa código do projeto. A worktree entra na pasta de dados, fora do projeto.
            List<string> add = ["-c", "core.longpaths=true", "worktree", "add"];
            if (branchExists) add.AddRange([paths.Worktree, branch]);
            // --no-track: cortada de uma referência remota, a branch ganharia a base como upstream, e um "git push" do agente iria para ela.
            else add.AddRange(["--no-track", "-b", branch, paths.Worktree, origin.Ref]);

            var added = await git.RunAsync(add, root, GitTimeout);
            if (added.TimedOut) throw new EngineException("TASKENV_GIT_TIMEOUT", "O git demorou demais para criar a worktree.");
            if (added.ExitCode != 0) throw Failure(added.StandardError);

            WriteBrief(paths.Brief, text);
            var baseCommit = (await git.RunAsync(["rev-parse", "HEAD"], paths.Worktree)).StandardOutput.Trim();
            var record = new TaskEnvironmentRecord(branch, branchExists ? $"refs/heads/{branch}" : origin.Ref, clock.UtcNow,
                projectId, origin.Branch, baseCommit.Length > 0 ? baseCommit : null, origin.Kind, origin.RepositoryUrl, BranchCreated: !branchExists);
            fs.WriteTextAtomic(paths.Record, JsonSerializer.Serialize(record, Json));
            return new TaskEnvironment(projectId, branch, "ready", record.Base, paths.Worktree, paths.Brief, Created: true, record.PreparedAt);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// A inteligência que nasceu na tarefa (conhecimento, decisões, arquitetura, skills, regras e agentes fora do lock), lida do git da worktree. Só
    /// leitura, nada é commitado por causa dela. Nulo quando a tarefa não tem ambiente pronto.
    /// </summary>
    public async Task<ExecutionIntelligence?> ExecutionIntelligenceAsync(string projectId, string branch, CancellationToken ct)
    {
        var status = await StatusAsync(projectId, branch, ct);
        if (status is not { State: "ready", WorktreePath: { } worktree }) return null;
        var record = RecordOf(projectId, branch);
        return await new ExecutionIntelligenceDetector(_executor, files).DetectAsync(worktree, record?.BaseCommit ?? status.Base, record?.Intelligence, ct);
    }

    /// <summary>Guarda no registro da tarefa o que foi levado da pasta do projeto, para retomar o ambiente e montar o PR sem reler o git.</summary>
    public void RecordIntelligence(string projectId, string branch, IntelligenceCarry carry)
    {
        var paths = PathsFor(projectId, Require(branch));
        if (ReadRecord(fs, paths.Record) is not { } record) return;
        fs.WriteTextAtomic(paths.Record, JsonSerializer.Serialize(record with { Intelligence = carry }, Json));
    }

    /// <summary>
    /// As referências do git contra as quais comparar o trabalho de uma worktree de tarefa, na ordem: a base registrada ao preparar o ambiente, depois
    /// a branch-base em <c>origin/</c> e a local. Só lê o <c>environment.json</c> ao lado da pasta <c>worktree</c> que o Spock criou em <c>tasks/</c> da pasta
    /// de dados; qualquer outra pasta, ou um registro ilegível, dá lista vazia. A worktree pode ser a raiz do repositório ou uma subpasta do projeto dentro dela.
    /// </summary>
    public static IReadOnlyList<string> BaseCandidatesOf(string dataRoot, string worktreeFolder)
    {
        try
        {
            var tasks = Path.GetFullPath(Path.Combine(dataRoot, Folder));
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            for (var folder = Path.GetFullPath(worktreeFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); folder.Length > tasks.Length; folder = Path.GetDirectoryName(folder) ?? "")
            {
                if (folder.Length == 0 || !string.Equals(Path.GetFileName(folder), WorktreeFolder, comparison)) continue;
                var environment = Path.GetDirectoryName(folder);
                if (environment is null || !string.Equals(Path.GetDirectoryName(environment), tasks, comparison)) return [];
                var recordPath = Path.Combine(environment, RecordFile);
                if (!File.Exists(recordPath) || JsonSerializer.Deserialize<TaskEnvironmentRecord>(File.ReadAllText(recordPath), Json) is not { } record) return [];
                var found = new List<string>();
                // A base cortada de uma branch que já existia é a própria branch da tarefa (refs/heads/...): não serve de base.
                if (!string.IsNullOrWhiteSpace(record.Base) && !record.Base.StartsWith("refs/", StringComparison.Ordinal)) found.Add(record.Base);
                if (!string.IsNullOrWhiteSpace(record.BaseBranch)) found.AddRange([$"origin/{record.BaseBranch}", record.BaseBranch]);
                return [.. found.Distinct(StringComparer.Ordinal)];
            }
            return [];
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return [];
        }
    }

    /// <summary>O registro da tarefa, ou nulo se nunca foi preparada (ou se o arquivo se perdeu).</summary>
    public TaskEnvironmentRecord? RecordOf(string projectId, string branch) => ReadRecord(fs, PathsFor(projectId, Require(branch)).Record);

    public static TaskEnvironmentRecord? ReadRecord(IFileSystem fs, string recordPath)
    {
        try
        {
            return fs.FileExists(recordPath) ? JsonSerializer.Deserialize<TaskEnvironmentRecord>(fs.ReadAllText(recordPath), Json) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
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
        var slug = branch[(branch.LastIndexOf('/') + 1)..].ToLowerInvariant();
        if (slug.Length > MaxSlug) slug = slug[..MaxSlug];
        slug = slug.TrimEnd('.', '-', '_');
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{projectId}\n{branch}")))[..6].ToLowerInvariant();
        return Path.Combine(dataRoot, Folder, $"{slug}-{hash}");
    }

    private static string Require(string branch) =>
        IsTaskBranch(branch) ? branch : throw new ParamException($"A branch da tarefa precisa ter o formato {BranchFormat}.");

    private static TaskEnvironment Absent(string projectId, string branch) => new(projectId, branch, "absent", null, null, null, false, null);

    // Pronto só se a worktree existe E o git a conhece nesta branch: uma pasta qualquer no mesmo lugar não conta.
    private async Task<TaskEnvironment?> ReadAsync(Git git, string projectId, string branch, Paths paths, bool created)
    {
        if (!fs.DirectoryExists(paths.Worktree)) return null;
        var listed = await git.RunAsync(["worktree", "list", "--porcelain"], git.Root);
        if (listed.ExitCode != 0 || !RegisteredFor(listed.StandardOutput, paths.Worktree, branch)) return null;
        var record = ReadRecord(fs, paths.Record);
        return new TaskEnvironment(projectId, branch, "ready", record?.Base, paths.Worktree, fs.FileExists(paths.Brief) ? paths.Brief : null, created, record?.PreparedAt);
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

    // Sem a base explícita: develop, master, main, nessa ordem, sobre o que o repositório já tem (sem rede, sem fetch). A branch aberta
    // no momento não é presumida como base. A versão com rede e com a decisão da pessoa é a do RepositoryPreparationService.
    private async Task<TaskBase> DefaultBaseAsync(Git git, string root, CancellationToken ct)
    {
        var lister = new BaseBranchLister(_executor);
        var available = await lister.ListAsync(root, ct);
        if (BaseBranchPolicy.Choose(available, null).Name is not { } first)
            throw new EngineException(RepositoryErrorCodes.BaseUnknown,
                "Não encontrei develop, master nem main neste repositório. Informe qual branch deve ser a base da tarefa.");
        var name = await lister.PreferContainingAsync(root, first, ct);
        var local = (await git.RunAsync(["rev-parse", "--verify", "--quiet", "--end-of-options", $"refs/heads/{name}"], root)).ExitCode == 0;
        return new TaskBase(local ? name : $"origin/{name}", name, WorkspaceKinds.Local, null);
    }

    private void WriteBrief(string path, string text)
    {
        fs.WriteTextAtomic(path, text + "\n");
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

    // A pasta de trabalho é sempre a do projeto autorizado (ou a worktree que o próprio Spock criou).
    private sealed class Git(GitExecutor executor, string root, CancellationToken ct)
    {
        public string Root => root;

        public Task<ProcessResult> RunAsync(IReadOnlyList<string> arguments, string workingDirectory, TimeSpan? timeout = null) =>
            executor.RunAsync(arguments, workingDirectory, ct, timeout);
    }
}
