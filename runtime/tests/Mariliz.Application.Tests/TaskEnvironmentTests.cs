using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// BP-23, fatia 3: o Spock prepara a worktree da tarefa, na pasta de dados e a pedido da pessoa. Os repositórios são git de verdade:
// o que se confere é o que o git fez no projeto, não um dublê dele.
public sealed class TaskEnvironmentTests : IDisposable
{
    private const string Branch = "spock/app-123-corrigir-timeout";
    private readonly TempProject _project = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly string _projectId;
    private readonly TaskEnvironmentService _service;

    public TaskEnvironmentTests()
    {
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = _workspace.Authorize(_project.Root).Project!.ProjectId;
        _service = new TaskEnvironmentService(_workspace, new SystemProcessRunner(), new LocalProjectFilesFactory(), new LocalFileSystem(), _project.DataDir, new FakeClock());
    }

    public void Dispose() => _project.Dispose();

    private void Init()
    {
        _project.Git("init", "-b", "main");
        _project.Write("README.md", "oi\n");
        _project.Git("-c", "core.autocrlf=false", "add", "-A");
        _project.Git("-c", "core.autocrlf=false", "-c", "commit.gpgsign=false", "commit", "-q", "-m", "base");
    }

    private static async Task<EngineException> Refused(Func<Task> action) => await Assert.ThrowsAsync<EngineException>(action);

    [Fact]
    public async Task Prepara_a_worktree_fora_do_projeto_sem_mexer_no_que_a_pessoa_tem_aberto()
    {
        Init();
        _project.Write("rascunho.txt", "meu trabalho em andamento\n");
        var before = _project.Fingerprint();

        var env = await _service.PrepareAsync(_projectId, Branch, "TAREFA: APP-123\n", CancellationToken.None);

        Assert.True(env.Created);
        Assert.Equal("ready", env.State);
        Assert.Equal("main", env.Base);
        Assert.StartsWith(Path.Combine(_project.DataDir, TaskEnvironmentService.Folder), env.WorktreePath);
        Assert.False(env.WorktreePath!.StartsWith(_project.Root, StringComparison.OrdinalIgnoreCase));
        Assert.True(File.Exists(Path.Combine(env.WorktreePath, "README.md")));
        Assert.Equal("TAREFA: APP-123\n", File.ReadAllText(env.BriefPath!));
        // O pedido fica ao lado da worktree, nunca dentro dela.
        Assert.DoesNotContain(env.WorktreePath, env.BriefPath);

        Assert.Equal(before, _project.Fingerprint());
        Assert.Equal("main", _project.GitOutput("rev-parse", "--abbrev-ref", "HEAD"));
        Assert.Contains("rascunho.txt", _project.GitOutput("status", "--porcelain"));
        Assert.Equal(_project.GitOutput("rev-parse", "main"), _project.GitOutput("rev-parse", Branch));
    }

    [Fact]
    public async Task Repetir_o_preparo_devolve_o_mesmo_ambiente_e_so_atualiza_o_pedido()
    {
        Init();
        var first = await _service.PrepareAsync(_projectId, Branch, "primeiro", CancellationToken.None);
        File.WriteAllText(Path.Combine(first.WorktreePath!, "mudanca.txt"), "trabalho do agente\n");

        var again = await _service.PrepareAsync(_projectId, Branch, "segundo", CancellationToken.None);

        Assert.False(again.Created);
        Assert.Equal(first.WorktreePath, again.WorktreePath);
        Assert.Equal("segundo\n", File.ReadAllText(again.BriefPath!));
        Assert.True(File.Exists(Path.Combine(first.WorktreePath!, "mudanca.txt")));
        Assert.Equal(2, _project.GitOutput("worktree", "list", "--porcelain").Split('\n').Count(line => line.StartsWith("worktree ", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task O_estado_diz_ausente_antes_e_pronto_depois()
    {
        Init();
        Assert.Equal("absent", (await _service.StatusAsync(_projectId, Branch, CancellationToken.None)).State);

        await _service.PrepareAsync(_projectId, Branch, "pedido", CancellationToken.None);

        var status = await _service.StatusAsync(_projectId, Branch, CancellationToken.None);
        Assert.Equal("ready", status.State);
        Assert.False(status.Created);
        Assert.Equal("main", status.Base);
    }

    [Fact]
    public async Task Uma_branch_que_ja_existe_e_aproveitada_sem_ser_recriada()
    {
        Init();
        _project.Git("branch", Branch);

        var env = await _service.PrepareAsync(_projectId, Branch, "pedido", CancellationToken.None);

        Assert.True(env.Created);
        Assert.Equal($"refs/heads/{Branch}", env.Base);
        Assert.Equal(Branch, _project.GitOutput("-C", env.WorktreePath!, "rev-parse", "--abbrev-ref", "HEAD"));
    }

    [Fact]
    public async Task Branch_aberta_na_pasta_do_projeto_e_recusada_sem_criar_nada()
    {
        Init();
        _project.Git("switch", "-c", Branch);

        var error = await Refused(() => _service.PrepareAsync(_projectId, Branch, "pedido", CancellationToken.None));

        Assert.Equal("TASKENV_BRANCH_IN_USE", error.Code);
        Assert.Equal("absent", (await _service.StatusAsync(_projectId, Branch, CancellationToken.None)).State);
    }

    [Fact]
    public void O_caminho_do_ambiente_e_curto_mesmo_com_a_branch_no_tamanho_maximo()
    {
        var longest = "spock/" + new string('a', 72) + ".b";
        var folder = TaskEnvironmentService.EnvironmentFolder("D", "p-e89a65f07963", longest);

        // 20 letras do nome, o hífen e seis de hash: nada do projeto nem o resto da branch entra no caminho.
        Assert.Equal(Path.Combine("D", "tasks").Length + 1 + 20 + 1 + 6, folder.Length);
        Assert.DoesNotContain("p-e89a65f07963", folder);
    }

    [Fact]
    public void Branches_que_so_diferem_depois_do_trecho_legivel_ou_em_outro_projeto_nao_dividem_a_pasta()
    {
        var one = TaskEnvironmentService.EnvironmentFolder("D", "p-1", "spock/app-123-corrigir-o-timeout-do-cliente-a");
        var other = TaskEnvironmentService.EnvironmentFolder("D", "p-1", "spock/app-123-corrigir-o-timeout-do-cliente-b");
        var elsewhere = TaskEnvironmentService.EnvironmentFolder("D", "p-2", "spock/app-123-corrigir-o-timeout-do-cliente-a");

        Assert.Equal(3, new[] { one, other, elsewhere }.Distinct().Count());
        Assert.Equal(one, TaskEnvironmentService.EnvironmentFolder("D", "p-1", "spock/app-123-corrigir-o-timeout-do-cliente-a"));
        // O trecho legível nunca termina em separador solto: o Windows não aceita pasta com ponto no fim.
        Assert.DoesNotContain(".-", TaskEnvironmentService.EnvironmentFolder("D", "p-1", "spock/abcdefghijklmnopqrs.-x"));
    }

    [Fact]
    public async Task Uma_pasta_que_nao_e_worktree_no_lugar_nao_e_apagada()
    {
        Init();
        var squatter = Path.Combine(TaskEnvironmentService.EnvironmentFolder(_project.DataDir, _projectId, Branch), "worktree");
        Directory.CreateDirectory(squatter);
        File.WriteAllText(Path.Combine(squatter, "de-outra-pessoa.txt"), "nao apague\n");

        var error = await Refused(() => _service.PrepareAsync(_projectId, Branch, "pedido", CancellationToken.None));

        Assert.Equal("TASKENV_PATH_TAKEN", error.Code);
        Assert.True(File.Exists(Path.Combine(squatter, "de-outra-pessoa.txt")));
    }

    [Fact]
    public async Task Pasta_sem_git_diz_que_nao_e_repositorio()
    {
        var error = await Refused(() => _service.PrepareAsync(_projectId, Branch, "pedido", CancellationToken.None));

        Assert.Equal("TASKENV_NOT_REPOSITORY", error.Code);
        Assert.False(Directory.Exists(Path.Combine(_project.DataDir, TaskEnvironmentService.Folder)));
    }

    [Fact]
    public async Task Os_hooks_do_projeto_nao_rodam_na_criacao_da_worktree()
    {
        Init();
        var hook = Path.Combine(_project.Root, ".git", "hooks", "post-checkout");
        File.WriteAllText(hook, "#!/bin/sh\ntouch hook-rodou\n");
        // Fora do Windows o git só roda hook executável; sem isso o controle abaixo não provaria nada.
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        // Controle: sem o cuidado do Spock, o hook roda e deixa a marca; é isso que o preparo precisa evitar.
        var control = Path.Combine(_project.DataDir, "controle");
        _project.Git("worktree", "add", "-b", "controle", control);
        Assert.True(File.Exists(Path.Combine(control, "hook-rodou")), "o hook de controle deveria ter rodado");

        var env = await _service.PrepareAsync(_projectId, Branch, "pedido", CancellationToken.None);

        Assert.False(File.Exists(Path.Combine(env.WorktreePath!, "hook-rodou")));
    }

    [Theory]
    [InlineData("main")]
    [InlineData("spock/")]
    [InlineData("spock/../fuga")]
    [InlineData("spock/com espaco")]
    [InlineData("spock/termina.lock")]
    [InlineData("-c")]
    public async Task Branch_fora_do_formato_e_recusada_antes_de_tocar_no_git(string branch)
    {
        Init();

        await Assert.ThrowsAsync<ParamException>(() => _service.PrepareAsync(_projectId, branch, "pedido", CancellationToken.None));
        await Assert.ThrowsAsync<ParamException>(() => _service.StatusAsync(_projectId, branch, CancellationToken.None));
        Assert.False(Directory.Exists(Path.Combine(_project.DataDir, TaskEnvironmentService.Folder)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Pedido_vazio_e_recusado(string brief)
    {
        Init();
        await Assert.ThrowsAsync<ParamException>(() => _service.PrepareAsync(_projectId, Branch, brief, CancellationToken.None));
    }

    [Fact]
    public async Task Fixture_de_contrato_do_ambiente_da_tarefa()
    {
        Init();
        var handler = new TaskEnvironmentRequestHandler(_service);
        // O ambiente nasce por `repo.prepare`; o protocolo só o lê, por `taskenv.status`.
        await _service.PrepareAsync(_projectId, Branch, "TAREFA: APP-123\n", CancellationToken.None);
        var asked = new System.Text.Json.Nodes.JsonObject { ["projectId"] = _projectId, ["branch"] = Branch };
        var result = await handler.HandleAsync(ProtocolMethods.TaskEnvironmentStatus, new RequestParams(asked), CancellationToken.None);

        // Caminhos e id do projeto mudam por máquina: a fixture guarda só o formato.
        var text = result.ToJsonString(new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).Replace(_projectId, "p-000000000001").ReplaceLineEndings("\n");
        text = text.Replace(_project.DataDir.Replace("\\", "\\\\"), "<dados>").Replace("\\\\", "/");
        // O hash da pasta sai do id do projeto, que também muda por máquina.
        text = text.Replace(Path.GetFileName(TaskEnvironmentService.EnvironmentFolder(_project.DataDir, _projectId, Branch)), "app-123-corrigir-tim-0a1b2c");

        var path = ContractFiles.Path_("fixtures", "taskenv", "status.json");
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text + "\n");
            return;
        }

        Assert.True(text == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            "taskenv.status: a resposta mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1 e ajuste o Zod da interface.");
    }

    [Fact]
    public async Task Projeto_nao_autorizado_nao_prepara_nada()
    {
        Init();
        await Assert.ThrowsAnyAsync<Exception>(() => _service.PrepareAsync("p-naoexiste0000", Branch, "pedido", CancellationToken.None));
        Assert.False(Directory.Exists(Path.Combine(_project.DataDir, TaskEnvironmentService.Folder)));
    }
}
