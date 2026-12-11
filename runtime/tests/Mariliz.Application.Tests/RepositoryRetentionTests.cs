using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Repositories;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// RW-11: a política de retenção sobre git de verdade. O tempo é o do relógio de teste: preparar cria o ambiente na data dele e
// avançar o relógio o deixa "abandonado". Nada é apagado sem a pessoa escolher, e nada que tenha trabalho a perder.
public sealed class RepositoryRetentionTests : IDisposable
{
    private const string Url = "https://github.com/acme/projeto.git";
    private readonly RepositoryRig _rig = new();
    private string _id = "";

    public void Dispose() => _rig.Dispose();

    private WorkspaceRetention Retention => _rig.Services.Retention;

    private async Task<PreparedWorkspace> PreparedAsync(string branch)
    {
        if (_id.Length == 0)
        {
            _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
            _id = _rig.Authorize();
        }
        var outcome = await _rig.PrepareAsync(branch);
        Assert.Equal(PreparationStates.Ready, outcome.State);
        return outcome.Workspace!;
    }

    private void Age(int days) => _rig.Clock.UtcNow = _rig.Clock.UtcNow.AddDays(days);

    [Fact]
    public async Task Ambiente_seguro_e_abandonado_e_oferecido_e_o_recente_nem_entra_na_conversa()
    {
        var old = await PreparedAsync("spock/app-1-velha");
        Age(20);
        await PreparedAsync("spock/app-2-nova");

        var plan = await Retention.PlanAsync(null, null, CancellationToken.None);

        var candidate = Assert.Single(plan.Workspaces);
        Assert.Equal(old.WorkspaceId, candidate.WorkspaceId);
        Assert.Equal(20, candidate.IdleDays);
        Assert.Equal(1, plan.Recent);
        Assert.Equal(WorkspaceRetention.DefaultIdleDays, plan.MinIdleDays);
    }

    [Fact]
    public async Task Planejar_nunca_apaga_nada()
    {
        var workspace = await PreparedAsync("spock/app-1-velha");
        Age(60);

        await Retention.PlanAsync(null, null, CancellationToken.None);

        Assert.True(Directory.Exists(workspace.WorkingDirectory));
        Assert.Equal(workspace.WorkBranch, _rig.Project.GitOutput("rev-parse", "--abbrev-ref", workspace.WorkBranch));
    }

    [Fact]
    public async Task Ambiente_antigo_com_alteracao_nao_commitada_fica_e_diz_por_que()
    {
        var workspace = await PreparedAsync("spock/app-1-velha");
        File.WriteAllText(Path.Combine(workspace.WorkingDirectory, "meio.txt"), "trabalho pela metade\n");
        Age(30);

        var plan = await Retention.PlanAsync(null, null, CancellationToken.None);

        Assert.Empty(plan.Workspaces);
        var kept = Assert.Single(plan.WorkspacesKept);
        Assert.Contains(kept.Reasons, reason => reason.Contains("não commitadas"));
    }

    [Fact]
    public async Task Ambiente_antigo_com_commit_nao_enviado_fica()
    {
        var workspace = await PreparedAsync("spock/app-1-velha");
        _rig.Lab.Commit(workspace.WorkingDirectory, "feito.txt", "pronto\n", "feito");
        Age(400);

        var plan = await Retention.PlanAsync(null, null, CancellationToken.None);

        Assert.Empty(plan.Workspaces);
        Assert.Contains(Assert.Single(plan.WorkspacesKept).Reasons, reason => reason.Contains("não foram enviados"));
    }

    [Fact]
    public async Task Ambiente_preparado_ha_muito_tempo_mas_mexido_agora_nao_esta_abandonado()
    {
        var workspace = await PreparedAsync("spock/app-1-velha");
        _rig.Lab.Commit(workspace.WorkingDirectory, "feito.txt", "pronto\n", "feito");
        // O relógio de teste fica logo depois do commit (que tem a data real): o ambiente foi mexido agora.
        _rig.Clock.UtcNow = DateTimeOffset.UtcNow.AddHours(1);

        var plan = await Retention.PlanAsync(null, null, CancellationToken.None);

        Assert.Empty(plan.Workspaces);
        Assert.Empty(plan.WorkspacesKept);
        Assert.Equal(1, plan.Recent);
    }

    [Fact]
    public async Task Limpar_remove_so_o_que_a_pessoa_escolheu_e_guarda_a_evidencia()
    {
        var chosen = await PreparedAsync("spock/app-1-velha");
        var other = await PreparedAsync("spock/app-2-outra");
        Age(20);

        var outcome = await Retention.ApplyAsync([chosen.WorkspaceId], [], null, CancellationToken.None);

        var result = Assert.Single(outcome.Results);
        Assert.True(result.Removed);
        Assert.False(Directory.Exists(chosen.WorkingDirectory));
        Assert.True(Directory.Exists(other.WorkingDirectory));
        var evidence = JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(chosen.WorkingDirectory)!, "descartado.json")))!;
        Assert.Equal(DiscardReasons.Retention, evidence["reason"]!.GetValue<string>());
        Assert.Contains(_rig.Audit.Entries, entry => entry.Action == "workspace.discarded");
    }

    [Fact]
    public async Task Pedir_para_limpar_o_que_passou_a_ter_trabalho_nao_apaga_nada()
    {
        var workspace = await PreparedAsync("spock/app-1-velha");
        Age(20);
        var plan = await Retention.PlanAsync(null, null, CancellationToken.None);
        Assert.Single(plan.Workspaces);
        // Depois de a pessoa ver o plano, o trabalho começou.
        File.WriteAllText(Path.Combine(workspace.WorkingDirectory, "novo.txt"), "comecei agora\n");

        var outcome = await Retention.ApplyAsync([workspace.WorkspaceId], [], null, CancellationToken.None);

        var result = Assert.Single(outcome.Results);
        Assert.False(result.Removed);
        Assert.True(File.Exists(Path.Combine(workspace.WorkingDirectory, "novo.txt")));
    }

    [Fact]
    public async Task Id_que_nao_e_candidato_nao_apaga_nada()
    {
        var workspace = await PreparedAsync("spock/app-1-recente");

        var outcome = await Retention.ApplyAsync([workspace.WorkspaceId, "id-inventado"], [], null, CancellationToken.None);

        Assert.All(outcome.Results, result => Assert.False(result.Removed));
        Assert.True(Directory.Exists(workspace.WorkingDirectory));
    }

    [Fact]
    public async Task Pedido_invalido_e_recusado()
    {
        await Assert.ThrowsAsync<ParamException>(() => Retention.ApplyAsync([], [], null, CancellationToken.None));
        await Assert.ThrowsAsync<ParamException>(() => Retention.ApplyAsync([.. Enumerable.Range(0, 51).Select(i => $"w{i}")], [], null, CancellationToken.None));
        await Assert.ThrowsAsync<ParamException>(() => Retention.PlanAsync(null, 0, CancellationToken.None));
        await Assert.ThrowsAsync<ParamException>(() => Retention.PlanAsync(null, 99999, CancellationToken.None));
    }

    // ----- clone gerenciado -----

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
    public async Task Clone_em_uso_por_um_ambiente_fica_mesmo_antigo()
    {
        var (_, folder) = await CloneEnvironmentAsync();
        _rig.Clock.UtcNow = DateTimeOffset.UtcNow.AddDays(90);

        var plan = await Retention.PlanAsync(null, null, CancellationToken.None);

        Assert.Empty(plan.Clones);
        Assert.Contains(Assert.Single(plan.ClonesKept).Reasons, reason => reason.Contains("ambiente(s) de tarefa ainda usam"));
        Assert.True(Directory.Exists(folder));
    }

    [Fact]
    public async Task Clone_sem_ambiente_e_antigo_e_limpo_e_oferecido_e_sai_a_pedido()
    {
        var (workspace, folder) = await CloneEnvironmentAsync();
        var projectId = workspace.ProjectId;
        await _rig.Services.Lifecycle.DiscardAsync(projectId, workspace.WorkBranch, CancellationToken.None);
        _rig.Clock.UtcNow = DateTimeOffset.UtcNow.AddDays(90);

        var plan = await Retention.PlanAsync(null, null, CancellationToken.None);

        var candidate = Assert.Single(plan.Clones);
        Assert.Equal(WorkspaceRetention.CloneMinIdleDays, plan.CloneMinIdleDays);
        var outcome = await Retention.ApplyAsync([], [candidate.CloneId], null, CancellationToken.None);

        Assert.True(Assert.Single(outcome.Results).Removed);
        Assert.False(Directory.Exists(folder));
        Assert.False(_rig.Workspace.IsAuthorized(projectId));
        Assert.Contains(_rig.Audit.Entries, entry => entry.Action == "repository.clone_removed");
    }

    [Fact]
    public async Task Clone_recente_nao_sai_antes_da_idade_minima_dos_clones()
    {
        var (workspace, folder) = await CloneEnvironmentAsync();
        await _rig.Services.Lifecycle.DiscardAsync(workspace.ProjectId, workspace.WorkBranch, CancellationToken.None);
        _rig.Clock.UtcNow = DateTimeOffset.UtcNow.AddDays(10);

        var plan = await Retention.PlanAsync(null, 1, CancellationToken.None);

        Assert.Empty(plan.Clones);
        Assert.Contains(Assert.Single(plan.ClonesKept).Reasons, reason => reason.Contains("só sai com 30"));
        Assert.True(Directory.Exists(folder));
    }

    [Fact]
    public async Task Clone_com_commit_so_local_fica()
    {
        var (workspace, folder) = await CloneEnvironmentAsync();
        await _rig.Services.Lifecycle.DiscardAsync(workspace.ProjectId, workspace.WorkBranch, CancellationToken.None);
        _rig.Lab.Run(Path.Combine(folder, ManagedCloneService.RepositoryFolder), "checkout", "-q", "-b", "so-local");
        _rig.Lab.Commit(Path.Combine(folder, ManagedCloneService.RepositoryFolder), "x.txt", "so aqui\n", "so aqui");
        _rig.Clock.UtcNow = DateTimeOffset.UtcNow.AddDays(90);

        var plan = await Retention.PlanAsync(null, null, CancellationToken.None);

        Assert.Empty(plan.Clones);
        Assert.Contains(Assert.Single(plan.ClonesKept).Reasons, reason => reason.Contains("ainda não foram enviados"));
    }

    [Fact]
    public async Task Pasta_em_repos_que_o_spock_nao_reconhece_como_projeto_nunca_e_apagada()
    {
        var stranger = Path.Combine(_rig.Project.DataDir, ManagedCloneService.Folder, "abcdef123456", ManagedCloneService.RepositoryFolder);
        Directory.CreateDirectory(stranger);
        _rig.Lab.Run(stranger, "init", "-q");
        _rig.Clock.UtcNow = DateTimeOffset.UtcNow.AddDays(400);

        var plan = await Retention.PlanAsync(null, null, CancellationToken.None);
        var outcome = await Retention.ApplyAsync([], ["abcdef123456"], null, CancellationToken.None);

        Assert.Empty(plan.Clones);
        Assert.Contains(Assert.Single(plan.ClonesKept).Reasons, reason => reason.Contains("não reconhece"));
        Assert.False(Assert.Single(outcome.Results).Removed);
        Assert.True(Directory.Exists(stranger));
    }
}
