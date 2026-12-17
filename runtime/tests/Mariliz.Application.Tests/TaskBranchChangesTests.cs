using System.Text.Json;
using Mariliz.Application.PullRequestOps;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O rascunho do PR lê o diff real da branch da tarefa (git e worktree de verdade) e fica só com nomes e contagens.
public sealed class TaskBranchChangesTests : IDisposable
{
    private const string Branch = "spock/feat/abc-1-frete";
    private readonly TempProject _project = new();
    private readonly string _projectId;
    private readonly TaskEnvironmentService _environments;
    private readonly TaskBranchChanges _reader;

    public TaskBranchChangesTests()
    {
        _project.Write("src/velho.txt", "um\ndois\n");
        _project.Write("src/muda.txt", "a\nb\nc\n");
        _project.Write("docs/sai.md", "sai\n");
        _project.Git("init", "-q", "-b", "main");
        _project.Git("config", "core.autocrlf", "false");
        _project.Git("add", "-A");
        _project.GitAt("2026-01-01T00:00:00Z", "commit", "-q", "-m", "base");
        var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = workspace.Authorize(_project.Root).Project!.ProjectId;
        var runner = new SystemProcessRunner();
        var files = new LocalProjectFilesFactory();
        _environments = new TaskEnvironmentService(workspace, runner, files, new LocalFileSystem(), _project.DataDir, new FakeClock());
        _reader = new TaskBranchChanges(workspace, _environments, new GitChangeReader(runner, files));
    }

    public void Dispose() => _project.Dispose();

    private static void GitIn(string directory, params string[] args)
    {
        var info = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var arg in new[] { "-c", "user.name=teste", "-c", "user.email=teste@example.com", "-c", "commit.gpgsign=false" }.Concat(args)) info.ArgumentList.Add(arg);
        using var process = System.Diagnostics.Process.Start(info)!;
        var drained = System.Threading.Tasks.Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
        process.WaitForExit();
        drained.GetAwaiter().GetResult();
        Assert.Equal(0, process.ExitCode);
    }

    [Fact]
    public async Task Le_criados_modificados_e_removidos_da_branch_so_com_nomes_e_contagens()
    {
        var env = await _environments.PrepareAsync(_projectId, Branch, "TAREFA: ABC-1\n", CancellationToken.None);
        var worktree = env.WorktreePath!;
        Directory.CreateDirectory(Path.Combine(worktree, "src"));
        File.WriteAllText(Path.Combine(worktree, "src", "novo.txt"), "CONTEUDO-SECRETO-DO-ARQUIVO\nlinha 2\n");
        File.WriteAllText(Path.Combine(worktree, "src", "muda.txt"), "a\nB\nc\nd\n");
        File.Delete(Path.Combine(worktree, "docs", "sai.md"));
        GitIn(worktree, "add", "-A");
        GitIn(worktree, "commit", "-q", "-m", "frete");

        var changes = await _reader.ReadAsync(_projectId, Branch, CancellationToken.None);

        Assert.NotNull(changes);
        Assert.Equal(("src/muda.txt", FileStatuses.Modified, 2, 1), Selected(changes, "src/muda.txt"));
        Assert.Equal(("src/novo.txt", FileStatuses.Added, 2, 0), Selected(changes, "src/novo.txt"));
        Assert.Equal(("docs/sai.md", FileStatuses.Deleted, 0, 1), Selected(changes, "docs/sai.md"));
        Assert.Equal(3, changes.Files.Count);
        Assert.False(changes.Truncated);
        Assert.Matches("^[0-9a-f]{40}$", changes.HeadCommit);
        // O resultado carrega só nomes e contagens: o conteúdo do arquivo não está em lugar nenhum dele.
        Assert.DoesNotContain("CONTEUDO-SECRETO-DO-ARQUIVO", JsonSerializer.Serialize(changes));
    }

    [Fact]
    public async Task Alteracao_so_na_worktree_sem_commit_nao_entra_porque_o_PR_leva_so_o_commitado()
    {
        var env = await _environments.PrepareAsync(_projectId, Branch, "TAREFA: ABC-1\n", CancellationToken.None);
        File.WriteAllText(Path.Combine(env.WorktreePath!, "src", "muda.txt"), "x\n");

        var changes = await _reader.ReadAsync(_projectId, Branch, CancellationToken.None);

        Assert.NotNull(changes);
        Assert.Empty(changes.Files);
    }

    [Fact]
    public async Task Sem_ambiente_pronto_para_a_branch_a_resposta_e_nula_e_nao_inventa_arquivos()
    {
        Assert.Null(await _reader.ReadAsync(_projectId, "spock/feat/outra", CancellationToken.None));
        Assert.Null(await _reader.ReadAsync("p-inexistente01", "spock/feat/outra", CancellationToken.None));
    }

    private static (string Path, string Status, int Added, int Removed) Selected(DraftChanges changes, string path)
    {
        var file = Assert.Single(changes.Files, item => item.Path == path);
        return (file.Path, file.Status, file.Added, file.Removed);
    }
}
