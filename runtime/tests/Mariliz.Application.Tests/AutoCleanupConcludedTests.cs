using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Repositories;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// A limpeza automática com tarefa concluída e clone gerenciado, sobre git de verdade: o ambiente de uma tarefa concluída sai sem esperar a
// idade, e o clone que ficou sem ambiente sai junto, sem esperar os 30 dias. Em nenhum caso sai o que tem trabalho a perder.
public sealed class AutoCleanupConcludedTests : IDisposable
{
    private const string Url = "https://github.com/acme/projeto.git";
    private readonly Concluded _concluded = new();
    private readonly RepositoryRig _rig;

    public AutoCleanupConcludedTests() => _rig = new RepositoryRig(concluded: _concluded);

    public void Dispose() => _rig.Dispose();

    private sealed class Concluded : IConcludedTasks
    {
        private readonly HashSet<(string, string)> _done = [];
        public void Add(string projectId, string branch) => _done.Add((projectId, branch));
        public bool IsConcluded(string projectId, string branch) => _done.Contains((projectId, branch));
    }

    private AutoCleanupService Auto => _rig.Services.AutoCleanup;

    private async Task<(PreparedWorkspace Workspace, string CloneFolder)> CloneEnvironmentAsync()
    {
        var seed = Path.Combine(_rig.Lab.Folder, "semente");
        Directory.CreateDirectory(seed);
        var bare = _rig.Lab.InitWithOrigin(seed, "develop");
        _rig.Runner.Intercept = spec =>
        {
            if (!ScriptedRunner.IsGit(spec, "clone")) return null;
            var arguments = spec.Arguments.Select(argument => argument == Url ? bare : argument).ToList();
            var result = new SystemProcessRunner().RunAsync(spec with { Arguments = arguments }, CancellationToken.None).GetAwaiter().GetResult();
            if (result.ExitCode == 0) _rig.Lab.Run(spec.Arguments[^1], "remote", "set-url", "origin", Url);
            return result;
        };
        var outcome = await _rig.PrepareAsync("spock/app-1-clone", fetch: false, target: new RepositoryRequest(null, Url, null));
        Assert.Equal(PreparationStates.Ready, outcome.State);
        var folder = Directory.EnumerateDirectories(Path.Combine(_rig.Project.DataDir, ManagedCloneService.Folder)).Single();
        return (outcome.Workspace!, folder);
    }

    [Fact]
    public async Task Tarefa_concluida_tira_o_ambiente_e_o_clone_sem_esperar_a_idade()
    {
        var (workspace, folder) = await CloneEnvironmentAsync();
        _concluded.Add(workspace.ProjectId, workspace.WorkBranch);

        var state = await Auto.RunIfDueAsync(CancellationToken.None);

        Assert.True(state.Ran);
        Assert.Equal(workspace.WorkBranch, Assert.Single(state.LastRun!.Removed).Branch);
        Assert.Equal("acme/projeto", Assert.Single(state.LastRun.Clones!).Repository);
        Assert.Empty(state.LastRun.Failed);
        Assert.False(Directory.Exists(workspace.WorkingDirectory));
        Assert.False(Directory.Exists(folder));
        Assert.False(_rig.Workspace.IsAuthorized(workspace.ProjectId));
        Assert.Contains(_rig.Audit.Entries, entry => entry.Action == "repository.clone_removed");
    }

    [Fact]
    public async Task Tarefa_em_andamento_e_recente_fica_com_o_ambiente_e_o_clone()
    {
        var (workspace, folder) = await CloneEnvironmentAsync();

        var state = await Auto.RunIfDueAsync(CancellationToken.None);

        Assert.True(state.Ran);
        Assert.Empty(state.LastRun!.Removed);
        Assert.Empty(state.LastRun.Clones!);
        Assert.True(Directory.Exists(workspace.WorkingDirectory));
        Assert.True(Directory.Exists(folder));
    }

    [Fact]
    public async Task Tarefa_concluida_com_alteracao_por_commitar_fica_e_o_clone_tambem()
    {
        var (workspace, folder) = await CloneEnvironmentAsync();
        _concluded.Add(workspace.ProjectId, workspace.WorkBranch);
        File.WriteAllText(Path.Combine(workspace.WorkingDirectory, "meio.txt"), "trabalho pela metade\n");

        var state = await Auto.RunIfDueAsync(CancellationToken.None);

        Assert.Empty(state.LastRun!.Removed);
        Assert.Empty(state.LastRun.Clones!);
        Assert.True(Directory.Exists(workspace.WorkingDirectory));
        Assert.True(Directory.Exists(folder));
    }

    [Fact]
    public async Task Clone_sem_ambiente_nenhum_sai_sem_esperar_os_30_dias()
    {
        var (workspace, folder) = await CloneEnvironmentAsync();
        await _rig.Services.Lifecycle.DiscardAsync(workspace.ProjectId, workspace.WorkBranch, CancellationToken.None);

        var state = await Auto.RunIfDueAsync(CancellationToken.None);

        Assert.Equal("acme/projeto", Assert.Single(state.LastRun!.Clones!).Repository);
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public async Task Clone_com_commit_so_local_fica_mesmo_sem_ambiente()
    {
        var (workspace, folder) = await CloneEnvironmentAsync();
        await _rig.Services.Lifecycle.DiscardAsync(workspace.ProjectId, workspace.WorkBranch, CancellationToken.None);
        var root = Path.Combine(folder, ManagedCloneService.RepositoryFolder);
        _rig.Lab.Run(root, "checkout", "-q", "-b", "so-local");
        _rig.Lab.Commit(root, "x.txt", "so aqui\n", "so aqui");

        var state = await Auto.RunIfDueAsync(CancellationToken.None);

        Assert.Empty(state.LastRun!.Clones!);
        Assert.True(Directory.Exists(folder));
    }

    [Fact]
    public async Task A_limpeza_pedida_pela_pessoa_continua_esperando_a_idade_mesmo_com_tarefa_concluida()
    {
        var (workspace, _) = await CloneEnvironmentAsync();
        _concluded.Add(workspace.ProjectId, workspace.WorkBranch);

        var plan = await _rig.Services.Retention.PlanAsync(null, null, CancellationToken.None);

        Assert.Empty(plan.Workspaces);
        Assert.Equal(1, plan.Recent);
    }

    [Fact]
    public async Task Desligada_pela_pessoa_nem_a_tarefa_concluida_apaga_nada()
    {
        var (workspace, folder) = await CloneEnvironmentAsync();
        _concluded.Add(workspace.ProjectId, workspace.WorkBranch);
        Auto.Configure(false, null);

        var state = await Auto.RunIfDueAsync(CancellationToken.None);

        Assert.False(state.Ran);
        Assert.True(Directory.Exists(workspace.WorkingDirectory));
        Assert.True(Directory.Exists(folder));
    }
}
