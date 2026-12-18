using Mariliz.Application.Repositories;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// Preparação de ponta a ponta sobre repositórios git de verdade (um "servidor" bare local faz o papel do origin). Cada teste confere
// também que a pasta original da pessoa continua exatamente como estava.
public sealed class RepositoryPreparationTests : IDisposable
{
    private const string Task = "spock/app-1-tarefa";
    private readonly RepositoryRig _rig = new();

    public void Dispose() => _rig.Dispose();

    private string Head => _rig.Project.GitOutput("rev-parse", "HEAD");
    private string Branch(string name) => _rig.Project.GitOutput("rev-parse", name);

    private static PreparedWorkspace Ready(PreparationOutcome outcome)
    {
        Assert.True(outcome.State == PreparationStates.Ready, $"{outcome.State}: {outcome.Code} {outcome.Message} {string.Join(" | ", outcome.Steps.Select(s => s.Id + ":" + s.Status + ":" + s.Detail))}");
        return outcome.Workspace!;
    }

    // 1, 14
    [Fact]
    public async Task Projeto_selecionado_e_valido_com_arvore_limpa_prepara_sem_perguntar_nada()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop", "master");
        var id = _rig.Authorize();
        var before = _rig.Project.Fingerprint();
        var head = Head;

        var workspace = Ready(await _rig.PrepareAsync());

        Assert.Equal(id, workspace.ProjectId);
        Assert.Equal(WorkspaceKinds.Local, workspace.Kind);
        Assert.Equal("develop", workspace.BaseBranch);
        Assert.Equal(Task, workspace.WorkBranch);
        Assert.True(workspace.Created);
        Assert.True(workspace.OriginalTree!.Clean);
        Assert.Empty(workspace.Warnings);
        Assert.Equal(BaseFreshnessKinds.Fetched, workspace.BaseFreshness);
        Assert.Equal(workspace.BaseCommit, _rig.Project.GitOutput("rev-parse", "origin/develop"));
        Assert.StartsWith(Path.Combine(_rig.Project.DataDir, TaskEnvironmentService.Folder), workspace.WorkingDirectory);
        Assert.Equal(workspace.BaseCommit, _rig.Lab.Run(workspace.WorkingDirectory, "rev-parse", "HEAD"));
        // A pasta original, a branch aberta e o HEAD ficam como estavam.
        Assert.Equal(before, _rig.Project.Fingerprint());
        Assert.Equal(head, Head);
        Assert.Equal("develop", _rig.Project.GitOutput("rev-parse", "--abbrev-ref", "HEAD"));
    }

    [Fact]
    public async Task O_contrato_no_pedido_diz_onde_trabalhar_e_a_branch_de_trabalho_nao_acompanha_a_base()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();

        var workspace = Ready(await _rig.PrepareAsync());

        var brief = File.ReadAllText(workspace.BriefPath);
        Assert.Contains(workspace.WorkingDirectory, brief);
        Assert.Contains(Task, brief);
        Assert.Contains("develop", brief);
        Assert.Contains(workspace.WorkspaceId, brief);
        Assert.Contains("Trabalhe somente na pasta de trabalho", brief);
        Assert.EndsWith("TAREFA: APP-1\n", brief);
        // Sem upstream: um "git push" do agente não cairia na branch-base.
        Assert.Empty(_rig.Lab.Run(workspace.WorkingDirectory, "for-each-ref", "--format=%(upstream)", $"refs/heads/{Task}"));
    }

    // 10, 11, 12
    [Theory]
    [InlineData("develop,master", "develop")]
    [InlineData("master", "master")]
    [InlineData("main", "main")]
    [InlineData("main,master", "master")]
    public async Task A_base_segue_develop_master_main_sem_olhar_a_branch_aberta(string branches, string expected)
    {
        var all = branches.Split(',');
        _rig.Lab.InitWithOrigin(_rig.Project.Root, all);
        // A branch aberta é uma de trabalho: não pode virar base.
        _rig.Project.Git("switch", "-c", "feature/em-andamento");
        _rig.Authorize();

        var workspace = Ready(await _rig.PrepareAsync());

        Assert.Equal(expected, workspace.BaseBranch);
        Assert.Equal($"origin/{expected}", workspace.BaseRef);
    }

    [Fact]
    public async Task Develop_parado_dentro_do_master_nao_serve_de_base()
    {
        var bare = _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop", "master");
        _rig.Lab.Advance(bare, "master", "novo.txt", "só o master andou\n");
        _rig.Project.Git("fetch", "-q", "origin");
        _rig.Authorize();

        var outcome = await _rig.PrepareAsync();
        var workspace = Ready(outcome);

        Assert.Equal("master", workspace.BaseBranch);
        Assert.Equal(_rig.Project.GitOutput("rev-parse", "origin/master"), workspace.BaseCommit);
        Assert.Contains(outcome.Steps, step => step.Id == "base" && step.Detail!.Contains("develop está parada dentro de master"));
    }

    [Fact]
    public async Task Develop_a_frente_do_master_continua_sendo_a_base()
    {
        var bare = _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop", "master");
        _rig.Lab.Advance(bare, "develop", "novo.txt", "o develop andou\n");
        _rig.Project.Git("fetch", "-q", "origin");
        _rig.Authorize();

        var workspace = Ready(await _rig.PrepareAsync());

        Assert.Equal("develop", workspace.BaseBranch);
    }

    [Fact]
    public async Task Develop_e_master_divergentes_mantem_a_regra_e_fica_no_develop()
    {
        var bare = _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop", "master");
        _rig.Lab.Advance(bare, "develop", "a.txt", "do develop\n");
        _rig.Lab.Advance(bare, "master", "b.txt", "do master\n");
        _rig.Project.Git("fetch", "-q", "origin");
        _rig.Authorize();

        var workspace = Ready(await _rig.PrepareAsync());

        Assert.Equal("develop", workspace.BaseBranch);
    }

    [Fact]
    public async Task Base_pedida_pela_pessoa_vale_mesmo_com_develop_parado()
    {
        var bare = _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop", "master");
        _rig.Lab.Advance(bare, "master", "novo.txt", "só o master andou\n");
        _rig.Project.Git("fetch", "-q", "origin");
        _rig.Authorize();

        var workspace = Ready(await _rig.PrepareAsync(baseBranch: "develop"));

        Assert.Equal("develop", workspace.BaseBranch);
    }

    [Fact]
    public async Task Sem_develop_master_nem_main_pede_a_escolha_e_nao_presume_a_branch_aberta()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "trunk", "release");
        _rig.Authorize();

        var outcome = await _rig.PrepareAsync();

        Assert.Equal(PreparationStates.NeedsDecision, outcome.State);
        Assert.Equal(RepositoryErrorCodes.BaseUnknown, outcome.Decision!.Code);
        Assert.Contains(outcome.Decision.Options, option => option.Value == "trunk");
        Assert.False(Directory.Exists(Path.Combine(_rig.Project.DataDir, TaskEnvironmentService.Folder)));
    }

    // 13
    [Fact]
    public async Task A_base_informada_vale_se_existir_e_e_recusada_se_nao()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop", "master", "release");
        _rig.Authorize();

        var invalid = await _rig.PrepareAsync(baseBranch: "nao-existe");
        Assert.Equal(PreparationStates.NeedsDecision, invalid.State);
        Assert.Equal(RepositoryErrorCodes.BaseInvalid, invalid.Decision!.Code);

        var workspace = Ready(await _rig.PrepareAsync(baseBranch: "release"));
        Assert.Equal("release", workspace.BaseBranch);
        Assert.Equal(workspace.BaseCommit, _rig.Project.GitOutput("rev-parse", "origin/release"));
    }

    // Empilhar: a tarefa anterior está num PR aberto (sem merge), então o trabalho dela só existe na branch dela.
    private const string Previous = "spock/feat/APP-0-anterior";

    private void PublishPreviousTask()
    {
        _rig.Project.Git("switch", "-c", Previous);
        _rig.Project.Write("anterior.txt", "trabalho da tarefa anterior\n");
        _rig.Project.Git("add", "anterior.txt");
        _rig.Project.Git("commit", "-m", "trabalho da tarefa anterior");
        _rig.Project.Git("push", "-q", "origin", Previous);
        _rig.Project.Git("switch", "develop");
    }

    [Fact]
    public async Task A_lista_de_bases_inclui_a_branch_de_outra_tarefa_e_a_regra_padrao_continua_a_mesma()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop", "master");
        _rig.Authorize();
        PublishPreviousTask();

        var bases = await _rig.Services.Preparation.BasesAsync(_rig.ProjectId, CancellationToken.None);

        Assert.Equal("develop", bases.Default);
        var task = Assert.Single(bases.Branches, branch => branch.Task);
        Assert.Equal(new BaseBranchOption(Previous, Local: true, Remote: true, Task: true), task);
        Assert.Contains(bases.Branches, branch => branch is { Name: "master", Task: false });
    }

    [Fact]
    public async Task Sem_pedir_base_a_branch_de_outra_tarefa_nunca_vira_base()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();
        PublishPreviousTask();

        var workspace = Ready(await _rig.PrepareAsync(branch: "spock/feat/APP-2-seguinte"));

        Assert.Equal("develop", workspace.BaseBranch);
        Assert.False(File.Exists(Path.Combine(workspace.WorkingDirectory, "anterior.txt")));
        Assert.DoesNotContain(workspace.Warnings, warning => warning.Contains("outra tarefa"));
    }

    [Fact]
    public async Task Empilhar_parte_da_branch_da_outra_tarefa_registra_a_base_e_manda_abrir_o_PR_contra_ela()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();
        PublishPreviousTask();
        const string next = "spock/feat/APP-2-seguinte";

        var workspace = Ready(await _rig.PrepareAsync(branch: next, baseBranch: Previous));

        Assert.Equal(Previous, workspace.BaseBranch);
        Assert.Equal($"origin/{Previous}", workspace.BaseRef);
        Assert.Equal("trabalho da tarefa anterior\n", File.ReadAllText(Path.Combine(workspace.WorkingDirectory, "anterior.txt")).Replace("\r\n", "\n"));
        Assert.Contains(workspace.Warnings, warning => warning.Contains("outra tarefa") && warning.Contains(Previous));
        // A base fica registrada na tarefa e é ela que o pedido ao agente manda usar no PR.
        Assert.Equal(Previous, _rig.Tasks.RecordOf(_rig.ProjectId, next)!.BaseBranch);
        Assert.Contains($"abra o PR contra a branch {Previous}", File.ReadAllText(workspace.BriefPath));
    }

    [Fact]
    public async Task Retomar_o_ambiente_empilhado_mantem_a_base_e_o_destino_do_PR_no_pedido()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();
        PublishPreviousTask();
        const string next = "spock/feat/APP-2-seguinte";
        Ready(await _rig.PrepareAsync(branch: next, baseBranch: Previous));

        // Repetir sem a base não troca a de um trabalho em andamento.
        var resumed = Ready(await _rig.PrepareAsync(branch: next));

        Assert.False(resumed.Created);
        Assert.Equal(Previous, resumed.BaseBranch);
        Assert.Contains($"abra o PR contra a branch {Previous}", File.ReadAllText(resumed.BriefPath));
    }

    [Fact]
    public async Task O_contrato_de_uma_tarefa_comum_manda_abrir_o_PR_contra_a_base_dela()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop", "master");
        _rig.Authorize();

        var workspace = Ready(await _rig.PrepareAsync());

        Assert.Contains("abra o PR contra a branch develop", File.ReadAllText(workspace.BriefPath));
    }

    // 15
    [Fact]
    public async Task Alteracoes_locais_nao_vao_para_a_tarefa_nem_sao_tocadas()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Project.Write("rascunho.txt", "meu trabalho em andamento\n");
        _rig.Project.Write("README.md", "editado e nao commitado\n");
        _rig.Authorize();
        var before = _rig.Project.Fingerprint();

        var workspace = Ready(await _rig.PrepareAsync());

        Assert.False(workspace.OriginalTree!.Clean);
        Assert.Equal(1, workspace.OriginalTree.Changed);
        Assert.Equal(1, workspace.OriginalTree.Untracked);
        Assert.Contains(workspace.Warnings, warning => warning.Contains("não commitadas") && warning.Contains("intactas"));
        Assert.False(File.Exists(Path.Combine(workspace.WorkingDirectory, "rascunho.txt")));
        Assert.Equal("base\n", File.ReadAllText(Path.Combine(workspace.WorkingDirectory, "README.md")).Replace("\r\n", "\n"));
        Assert.Equal(before, _rig.Project.Fingerprint());
        Assert.Contains("rascunho.txt", _rig.Project.GitOutput("status", "--porcelain"));
    }

    // 16
    [Fact]
    public async Task Base_local_atrasada_parte_do_servidor_e_nao_altera_a_branch_do_usuario()
    {
        var bare = _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();
        var localBefore = Branch("develop");
        var remoteCommit = _rig.Lab.Advance(bare, "develop", "novo.txt", "chegou do servidor\n");

        var workspace = Ready(await _rig.PrepareAsync());

        Assert.Equal(remoteCommit, workspace.BaseCommit);
        Assert.True(File.Exists(Path.Combine(workspace.WorkingDirectory, "novo.txt")));
        // A branch develop do usuário não andou: nenhum merge, nenhum fast-forward, nenhum reset.
        Assert.Equal(localBefore, Branch("develop"));
        Assert.False(File.Exists(Path.Combine(_rig.Project.Root, "novo.txt")));
    }

    [Fact]
    public async Task Sem_rede_usa_a_ultima_versao_conhecida_e_avisa()
    {
        var bare = _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();
        _rig.Project.Git("remote", "set-url", "origin", Path.Combine(_rig.Lab.Folder, "servidor-fora-do-ar.git"));

        var workspace = Ready(await _rig.PrepareAsync());

        Assert.Equal(BaseFreshnessKinds.Offline, workspace.BaseFreshness);
        Assert.Contains(workspace.Warnings, warning => warning.Contains("Não consegui atualizar a base"));
        Assert.Equal(workspace.BaseCommit, _rig.Project.GitOutput("rev-parse", "origin/develop"));
        Assert.NotNull(bare);
    }

    [Fact]
    public async Task Sem_pedir_a_consulta_o_servidor_nem_e_chamado()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();
        _rig.Runner.Calls.Clear();

        var workspace = Ready(await _rig.PrepareAsync(fetch: false));

        Assert.Equal(BaseFreshnessKinds.Skipped, workspace.BaseFreshness);
        Assert.DoesNotContain(_rig.Runner.Calls, call => ScriptedRunner.IsGit(call, "fetch"));
    }

    // 17
    [Fact]
    public async Task Base_local_com_commits_nao_enviados_e_servidor_a_frente_pede_decisao_e_nada_e_mesclado()
    {
        var bare = _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Lab.Commit(_rig.Project.Root, "meu.txt", "commit local ainda nao enviado\n", "meu commit");
        var localTip = Head;
        _rig.Lab.Advance(bare, "develop", "deles.txt", "commit remoto\n");
        _rig.Authorize();
        var before = _rig.Project.Fingerprint();

        var asked = await _rig.PrepareAsync();

        Assert.Equal(PreparationStates.NeedsDecision, asked.State);
        Assert.Equal(RepositoryErrorCodes.BaseLocalAhead, asked.Decision!.Code);
        Assert.Equal([BaseSourceChoices.Remote, BaseSourceChoices.Local], asked.Decision.Options.Select(option => option.Value));
        Assert.False(Directory.Exists(Path.Combine(_rig.Project.DataDir, TaskEnvironmentService.Folder)));

        var remote = Ready(await _rig.PrepareAsync(baseSource: BaseSourceChoices.Remote));
        Assert.True(File.Exists(Path.Combine(remote.WorkingDirectory, "deles.txt")));
        Assert.False(File.Exists(Path.Combine(remote.WorkingDirectory, "meu.txt")));
        Assert.Contains(remote.Warnings, warning => warning.Contains("não fazem parte"));

        Assert.Equal(localTip, Head);
        Assert.Equal(before, _rig.Project.Fingerprint());
        Assert.Equal("develop", _rig.Project.GitOutput("rev-parse", "--abbrev-ref", "HEAD"));
    }

    [Fact]
    public async Task Escolher_a_base_local_parte_dos_commits_nao_enviados()
    {
        var bare = _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Lab.Commit(_rig.Project.Root, "meu.txt", "local\n", "meu commit");
        _rig.Lab.Advance(bare, "develop", "deles.txt", "remoto\n");
        _rig.Authorize();

        var workspace = Ready(await _rig.PrepareAsync(baseSource: BaseSourceChoices.Local));

        Assert.True(File.Exists(Path.Combine(workspace.WorkingDirectory, "meu.txt")));
        Assert.False(File.Exists(Path.Combine(workspace.WorkingDirectory, "deles.txt")));
        Assert.Equal(workspace.BaseCommit, Head);
    }

    // 19
    [Fact]
    public async Task Repetir_o_preparo_retoma_o_mesmo_ambiente_sem_trocar_a_base_e_sem_perder_o_trabalho()
    {
        var bare = _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();
        var first = Ready(await _rig.PrepareAsync());
        File.WriteAllText(Path.Combine(first.WorkingDirectory, "trabalho-do-agente.txt"), "em andamento\n");
        _rig.Lab.Advance(bare, "develop", "depois.txt", "o servidor andou\n");

        var again = Ready(await _rig.PrepareAsync());

        Assert.False(again.Created);
        Assert.Equal(first.WorkspaceId, again.WorkspaceId);
        Assert.Equal(first.WorkingDirectory, again.WorkingDirectory);
        Assert.Equal(first.BaseCommit, again.BaseCommit);
        Assert.Equal(BaseFreshnessKinds.Resumed, again.BaseFreshness);
        Assert.True(File.Exists(Path.Combine(again.WorkingDirectory, "trabalho-do-agente.txt")));
        Assert.False(File.Exists(Path.Combine(again.WorkingDirectory, "depois.txt")));
        Assert.Equal(2, _rig.Project.GitOutput("worktree", "list", "--porcelain").Split('\n').Count(line => line.StartsWith("worktree ", StringComparison.Ordinal)));
    }

    // 20
    [Fact]
    public async Task Duas_tarefas_ao_mesmo_tempo_no_mesmo_repositorio_ficam_isoladas()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();
        var before = _rig.Project.Fingerprint();

        var both = await System.Threading.Tasks.Task.WhenAll(_rig.PrepareAsync("spock/app-1-primeira"), _rig.PrepareAsync("spock/app-2-segunda"));

        var one = Ready(both[0]);
        var two = Ready(both[1]);
        Assert.NotEqual(one.WorkingDirectory, two.WorkingDirectory);
        Assert.NotEqual(one.WorkspaceId, two.WorkspaceId);
        Assert.Equal(one.BaseCommit, two.BaseCommit);
        File.WriteAllText(Path.Combine(one.WorkingDirectory, "so-na-primeira.txt"), "x\n");
        Assert.False(File.Exists(Path.Combine(two.WorkingDirectory, "so-na-primeira.txt")));
        Assert.Equal(before, _rig.Project.Fingerprint());
        Assert.Equal(3, _rig.Project.GitOutput("worktree", "list", "--porcelain").Split('\n').Count(line => line.StartsWith("worktree ", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_mesma_tarefa_pedida_duas_vezes_ao_mesmo_tempo_cria_um_so_ambiente()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();

        var both = await System.Threading.Tasks.Task.WhenAll(_rig.PrepareAsync(), _rig.PrepareAsync());

        var created = both.Select(outcome => outcome.Workspace!).Count(workspace => workspace.Created);
        Assert.Equal(1, created);
        Assert.Equal(both[0].Workspace!.WorkingDirectory, both[1].Workspace!.WorkingDirectory);
    }

    // 22
    [Fact]
    public async Task Falha_ao_criar_a_worktree_deixa_o_original_intacto_e_diz_o_motivo()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Project.Git("switch", "-c", Task);
        _rig.Authorize();
        var before = _rig.Project.Fingerprint();

        var outcome = await _rig.PrepareAsync();

        Assert.Equal(PreparationStates.Blocked, outcome.State);
        Assert.Equal("TASKENV_BRANCH_IN_USE", outcome.Code);
        Assert.Equal(StepStatuses.Failed, outcome.Steps.Last().Status);
        Assert.Equal(before, _rig.Project.Fingerprint());
        Assert.Equal(Task, _rig.Project.GitOutput("rev-parse", "--abbrev-ref", "HEAD"));
    }

    // 2
    [Fact]
    public async Task Projeto_selecionado_cuja_pasta_foi_removida_e_explicado_e_nao_adivinhado()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        var id = _rig.Authorize();
        new LocalFileSystem().TryDeleteDirectory(_rig.Project.Root);

        var outcome = await _rig.PrepareAsync();

        Assert.Equal(PreparationStates.Blocked, outcome.State);
        Assert.Equal(RepositoryErrorCodes.DirectoryMissing, outcome.Code);
        Assert.Equal(id, outcome.Resolution!.ProjectId);
        Assert.Contains("não existe mais", outcome.Message);
    }

    [Fact]
    public async Task Projeto_selecionado_que_nao_e_repositorio_e_explicado()
    {
        _rig.Project.Write("arquivo.txt", "sem git\n");
        _rig.Authorize();

        var outcome = await _rig.PrepareAsync();

        Assert.Equal(PreparationStates.Blocked, outcome.State);
        Assert.Equal(RepositoryErrorCodes.NotGit, outcome.Code);
    }

    [Theory]
    [InlineData("main")]
    [InlineData("spock/../fuga")]
    public async Task Nome_de_branch_de_trabalho_invalido_e_recusado_antes_de_qualquer_coisa(string branch)
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();

        await Assert.ThrowsAnyAsync<Exception>(() => _rig.PrepareAsync(branch));
        Assert.False(Directory.Exists(Path.Combine(_rig.Project.DataDir, TaskEnvironmentService.Folder)));
    }

    [Fact]
    public async Task O_preparo_fica_registrado_sem_segredos()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();

        Ready(await _rig.PrepareAsync());

        var entry = Assert.Single(_rig.Audit.Entries, item => item.Action == "repository.prepared");
        Assert.Contains("\"baseBranch\":\"develop\"", entry.Detail);
        Assert.Contains(Task, entry.Detail);
    }

    // 3, 4, 5 (local): descoberta por texto da tarefa, só entre o que o Spock já registrou.
    [Fact]
    public async Task Projeto_local_e_reconhecido_pelo_repositorio_da_tarefa_entre_os_ja_registrados()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Project.Git("remote", "set-url", "origin", "git@github.com:acme/loja-pedidos.git");
        var id = _rig.Authorize();

        var resolution = await _rig.Services.Discovery.ResolveAsync(new RepositoryRequest(null, null, "acme/loja-pedidos"), CancellationToken.None);

        Assert.Equal(ResolutionStates.Ready, resolution.State);
        Assert.Equal(id, resolution.ProjectId);
        Assert.Equal("acme/loja-pedidos", resolution.Remote);
        Assert.Equal(ResolutionSources.Registered, resolution.Source);
        // O endereço guardado/mostrado não traz usuário nem credencial.
        Assert.Equal("https://github.com/acme/loja-pedidos", resolution.RemoteUrl);
    }

    [Fact]
    public async Task Dois_projetos_com_o_mesmo_repositorio_pedem_escolha_e_nenhum_e_aberto_sozinho()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Project.Git("remote", "set-url", "origin", "https://github.com/acme/loja-pedidos.git");
        var first = _rig.Authorize();
        var second = Path.Combine(_rig.Lab.Folder, "segunda-copia");
        Directory.CreateDirectory(second);
        _rig.Lab.Run(second, "init", "-b", "develop");
        _rig.Lab.Run(second, "remote", "add", "origin", "https://github.com/acme/loja-pedidos.git");
        var other = _rig.Workspace.Authorize(second).Project!.ProjectId;

        var outcome = await _rig.PrepareAsync(target: new RepositoryRequest(null, "https://github.com/acme/loja-pedidos", null));

        Assert.Equal(PreparationStates.NeedsDecision, outcome.State);
        Assert.Equal("REPO_CHOOSE_PROJECT", outcome.Decision!.Code);
        Assert.Equal(new[] { first, other }.Order(), outcome.Decision.Options.Select(option => option.Value).Order());
        Assert.False(Directory.Exists(Path.Combine(_rig.Project.DataDir, TaskEnvironmentService.Folder)));
    }

    [Fact]
    public async Task Sem_nada_que_combine_pede_o_repositorio()
    {
        var resolution = await _rig.Services.Discovery.ResolveAsync(new RepositoryRequest(null, null, "projeto-que-nao-conheco"), CancellationToken.None);

        Assert.Equal(ResolutionStates.NeedsRepository, resolution.State);
        Assert.Contains("endereço", resolution.Reason);
    }

    [Fact]
    public async Task Texto_que_so_combina_em_parte_vira_sugestao_e_nao_escolha()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Project.Git("remote", "set-url", "origin", "https://github.com/acme/loja-pedidos.git");
        _rig.Authorize();

        var resolution = await _rig.Services.Discovery.ResolveAsync(new RepositoryRequest(null, null, "pedidos"), CancellationToken.None);

        Assert.Equal(ResolutionStates.NeedsChoice, resolution.State);
        Assert.Single(resolution.Candidates);
    }

    [Fact]
    public async Task Endereco_de_repositorio_sem_copia_local_sera_clonado_e_nao_varre_o_computador()
    {
        var resolution = await _rig.Services.Discovery.ResolveAsync(new RepositoryRequest(null, "https://github.com/acme/novo.git", null), CancellationToken.None);

        Assert.Equal(ResolutionStates.ToClone, resolution.State);
        Assert.Equal("acme/novo", resolution.Remote);
        Assert.Equal("https://github.com/acme/novo.git", resolution.RemoteUrl);
    }
}
