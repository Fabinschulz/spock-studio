using Mariliz.Application.Execution;
using Mariliz.Application.Repositories;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O acompanhamento do agente sobre git de verdade: o Spock vê commits, alterações na pasta e o PR da branch mesmo quando o agente não avisa de nada, e guarda
// o que ele avisa ao lado do environment.json. Nenhuma rede: o provedor é um dublê.
public sealed class AgentActivityServiceTests : IDisposable
{
    private const string Branch = "spock/feat/APP-1-painel";
    private const string Previous = "spock/feat/APP-0-anterior";
    private readonly RepositoryRig _rig = new();
    private AgentPullRequest? _provider;
    private Exception? _providerFailure;

    public void Dispose() => _rig.Dispose();

    private AgentActivityService Service() => new(_rig.Tasks, _rig.Runner, new LocalFileSystem(), _rig.Project.DataDir, _rig.Clock, (_, _, _) =>
        _providerFailure is not null ? throw _providerFailure : Task.FromResult(_provider));

    private async Task<PreparedWorkspace> PrepareAsync(string branch = Branch, string? baseBranch = null)
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();
        var outcome = await _rig.PrepareAsync(branch, baseBranch);
        Assert.True(outcome.State == PreparationStates.Ready, $"{outcome.State}: {outcome.Code} {outcome.Message}");
        return outcome.Workspace!;
    }

    private void CommitIn(PreparedWorkspace workspace, string file, string content)
    {
        File.WriteAllText(Path.Combine(workspace.WorkingDirectory, file), content);
        _rig.Lab.Run(workspace.WorkingDirectory, "add", "-A");
        _rig.Lab.Run(workspace.WorkingDirectory, "commit", "-q", "-m", $"feat: {file}");
    }

    private Task<AgentActivity> ReadAsync(string branch = Branch) => Service().ReadAsync(_rig.ProjectId, branch, CancellationToken.None);

    [Fact]
    public async Task Ambiente_pronto_sem_trabalho_diz_que_ninguem_trabalhou()
    {
        await PrepareAsync();

        var activity = await ReadAsync();

        Assert.Equal(AgentStatuses.None, activity.Status);
        Assert.True(activity.EnvironmentReady);
        Assert.Equal((true, 0, 0), (activity.Work.BranchExists, activity.Work.CommitsAhead, activity.Work.UncommittedFiles));
        Assert.Null(activity.PullRequest);
        Assert.False(activity.Stacked);
    }

    [Fact]
    public async Task Sem_ambiente_o_aviso_e_recusado_e_a_leitura_diz_que_nao_ha_o_que_ver()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();

        var refused = Assert.Throws<EngineException>(() => Service().Record(_rig.ProjectId, Branch, AgentPhases.Started, AgentSignalSources.Agent, "oi"));
        var activity = await ReadAsync();

        Assert.Equal(AgentErrors.NoEnvironment, refused.Code);
        Assert.Equal((AgentStatuses.None, false), (activity.Status, activity.EnvironmentReady));
        Assert.Contains(activity.Limitations, text => text.Contains("não está pronto"));
    }

    [Fact]
    public async Task Alteracao_na_pasta_e_commit_aparecem_sem_o_agente_avisar_de_nada()
    {
        var workspace = await PrepareAsync();
        File.WriteAllText(Path.Combine(workspace.WorkingDirectory, "novo.txt"), "rascunho\n");

        var editing = await ReadAsync();
        CommitIn(workspace, "novo.txt", "rascunho\n");
        var committed = await ReadAsync();

        Assert.Equal(AgentStatuses.Working, editing.Status);
        Assert.Equal((0, 1), (editing.Work.CommitsAhead, editing.Work.UncommittedFiles));
        Assert.NotNull(editing.Work.LastChangeAt);
        Assert.Equal(AgentStatuses.Working, committed.Status);
        Assert.Equal((1, 0), (committed.Work.CommitsAhead, committed.Work.UncommittedFiles));
        Assert.Equal(12, committed.Work.Head!.Length);
        Assert.NotNull(committed.Work.LastCommitAt);
    }

    [Fact]
    public async Task O_aviso_do_agente_fica_ao_lado_do_environment_json_e_vale_na_leitura()
    {
        await PrepareAsync();
        var service = Service();

        service.Record(_rig.ProjectId, Branch, AgentPhases.Started, AgentSignalSources.Agent, "Lendo o ticket", "claude-code");
        service.Record(_rig.ProjectId, Branch, AgentPhases.Progress, AgentSignalSources.Agent, "Plano pronto");
        var working = await ReadAsync();
        service.Record(_rig.ProjectId, Branch, AgentPhases.Done, AgentSignalSources.Agent, "Implementei e rodei os testes");
        var done = await ReadAsync();

        var folder = TaskEnvironmentService.EnvironmentFolder(_rig.Project.DataDir, _rig.ProjectId, Branch);
        Assert.True(File.Exists(Path.Combine(folder, AgentActivityService.RecordFile)));
        Assert.True(File.Exists(Path.Combine(folder, "environment.json")));
        Assert.Equal((AgentStatuses.Working, "claude-code"), (working.Status, working.Agent));
        Assert.Equal(["started", "progress"], working.Milestones.Select(item => item.Phase));
        Assert.Equal(AgentStatuses.Completed, done.Status);
        Assert.Equal("Implementei e rodei os testes", done.Summary);
        Assert.NotNull(done.FinishedAt);
        Assert.Null(done.PullRequest);
    }

    [Fact]
    public async Task Parado_so_depois_de_vinte_minutos_sem_nenhum_sinal()
    {
        await PrepareAsync();
        Service().Record(_rig.ProjectId, Branch, AgentPhases.Started, AgentSignalSources.Agent, "Comecei");

        _rig.Clock.UtcNow = _rig.Clock.UtcNow.AddMinutes(10);
        var recent = await ReadAsync();
        _rig.Clock.UtcNow = _rig.Clock.UtcNow.AddMinutes(30);
        var silent = await ReadAsync();

        Assert.Equal(AgentStatuses.Working, recent.Status);
        Assert.Equal(AgentStatuses.Stalled, silent.Status);
    }

    [Fact]
    public async Task Tarefa_empilhada_conta_so_os_commits_dela_e_o_pull_request_mostra_a_base_da_outra_tarefa()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();
        _rig.Project.Git("switch", "-c", Previous);
        _rig.Project.Write("anterior.txt", "trabalho da tarefa anterior\n");
        _rig.Project.Git("add", "anterior.txt");
        _rig.Project.Git("commit", "-m", "trabalho da tarefa anterior");
        _rig.Project.Git("push", "-q", "origin", Previous);
        _rig.Project.Git("switch", "develop");
        var outcome = await _rig.PrepareAsync(Branch, Previous);
        var workspace = outcome.Workspace!;
        CommitIn(workspace, "painel.txt", "painel\n");
        _provider = new AgentPullRequest(21, "https://example.test/pr/21", "open", Previous, Branch, "provider");

        var activity = await ReadAsync();

        Assert.Equal(1, activity.Work.CommitsAhead);
        Assert.True(activity.Stacked);
        Assert.Equal(Previous, activity.BaseBranch);
        Assert.Equal(AgentStatuses.Completed, activity.Status);
        Assert.Equal((21, Previous, "provider"), (activity.PullRequest!.Number, activity.PullRequest.Base, activity.PullRequest.Source));
    }

    [Fact]
    public async Task O_pull_request_que_so_o_agente_declarou_aparece_como_declarado()
    {
        await PrepareAsync();
        Service().Record(_rig.ProjectId, Branch, AgentPhases.Done, AgentSignalSources.Agent, "Abri o PR", null, 9, "https://example.test/pr/9");

        var activity = await ReadAsync();

        Assert.Equal((9, "declared", "agent"), (activity.PullRequest!.Number, activity.PullRequest.State, activity.PullRequest.Source));
        Assert.Equal(AgentStatuses.Completed, activity.Status);
    }

    [Fact]
    public async Task Provedor_que_nao_responde_nao_derruba_a_leitura_e_fica_dito()
    {
        await PrepareAsync();
        _providerFailure = new HttpRequestException("sem rede");

        var activity = await ReadAsync();

        Assert.Equal(AgentStatuses.None, activity.Status);
        Assert.Contains(activity.Limitations, text => text.Contains("provedor"));
    }

    [Fact]
    public async Task Quem_esta_na_pasta_do_ambiente_e_reconhecido_pelo_environment_json()
    {
        var workspace = await PrepareAsync();
        var nested = Path.Combine(workspace.WorkingDirectory, "src");
        Directory.CreateDirectory(nested);

        var service = Service();

        Assert.Equal((_rig.ProjectId, Branch), service.EnvironmentOf(workspace.WorkingDirectory));
        Assert.Equal((_rig.ProjectId, Branch), service.EnvironmentOf(nested));
        Assert.Null(service.EnvironmentOf(_rig.Project.Root));
        Assert.Null(service.EnvironmentOf(Path.GetTempPath()));
    }

    [Fact]
    public async Task O_sinal_de_vida_grava_no_maximo_uma_vez_por_intervalo_e_so_na_pasta_do_ambiente()
    {
        var workspace = await PrepareAsync();
        var time = new ManualTime();
        var heartbeat = new AgentHeartbeat(Service(), workspace.WorkingDirectory, time);
        var outside = new AgentHeartbeat(Service(), _rig.Project.Root, time);

        heartbeat.Beat("spock_boot", "claude-code");
        var first = Service().RecordOf(_rig.ProjectId, Branch)!;
        _rig.Clock.UtcNow = _rig.Clock.UtcNow.AddSeconds(4);
        time.Advance(TimeSpan.FromSeconds(4));
        heartbeat.Beat("spock_impact", "claude-code");
        var tooSoon = Service().RecordOf(_rig.ProjectId, Branch)!;
        _rig.Clock.UtcNow = _rig.Clock.UtcNow.AddSeconds(20);
        time.Advance(TimeSpan.FromSeconds(20));
        heartbeat.Beat("spock_impact", "claude-code");
        var later = Service().RecordOf(_rig.ProjectId, Branch)!;
        outside.Beat("spock_boot", "claude-code");

        Assert.Equal(first.LastSignalAt, tooSoon.LastSignalAt);
        Assert.True(later.LastSignalAt > first.LastSignalAt);
        Assert.Equal("claude-code", later.Agent);
        Assert.Equal(AgentSignalSources.Mcp, later.Milestones[0].Source);
    }

    [Fact]
    public async Task Branch_que_nao_e_de_tarefa_do_spock_e_recusada()
    {
        await PrepareAsync();

        var refused = Assert.Throws<EngineException>(() => Service().Record(_rig.ProjectId, "main", AgentPhases.Started, AgentSignalSources.Agent, null));

        Assert.Equal(AgentErrors.NotTaskBranch, refused.Code);
    }

    private sealed class ManualTime : TimeProvider
    {
        private long _ticks = 1;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan span) => _ticks += span.Ticks;
    }
}
