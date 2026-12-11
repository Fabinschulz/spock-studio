using System.Text;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Repositories;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// RW-13b: submódulos e LFS só quando a pessoa pede. Os submódulos são git de verdade: o "servidor" é um bare local e o endereço no
// .gitmodules é o HTTPS do GitHub, que o executor de teste troca pelo bare só no `submodule update`. O LFS é falado com o git-lfs
// simulado no executor (versão, lista e `lfs pull`): isso prova o que o Spock decide e manda, não o que um servidor LFS faz.
public sealed class WorktreeExtrasTests : IDisposable
{
    private const string LibUrl = "https://github.com/acme/lib.git";
    private readonly RepositoryRig _rig = new();
    private readonly string _libBare;
    private string _id = "";

    public WorktreeExtrasTests()
    {
        var work = Path.Combine(_rig.Lab.Folder, "lib-work");
        Directory.CreateDirectory(work);
        _rig.Lab.Run(work, "init", "-b", "main");
        _rig.Lab.Commit(work, "lib.txt", "da biblioteca\n", "lib");
        _libBare = Path.Combine(_rig.Lab.Folder, "lib.git");
        _rig.Lab.Run(_rig.Lab.Folder, "clone", "-q", "--bare", work, _libBare);
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _id = _rig.Authorize();
    }

    public void Dispose() => _rig.Dispose();

    // Registra um submódulo no projeto (gitlink no índice, .gitmodules com o endereço dado) e envia ao "servidor".
    private void Declare(string path, string url, string? sha = null)
    {
        sha ??= _rig.Lab.Run(Path.Combine(_rig.Lab.Folder, "lib-work"), "rev-parse", "HEAD");
        _rig.Lab.Run(_rig.Project.Root, "update-index", "--add", "--cacheinfo", $"160000,{sha},{path}");
        var modules = Path.Combine(_rig.Project.Root, ".gitmodules");
        File.AppendAllText(modules, $"[submodule \"{path}\"]\n\tpath = {path}\n\turl = {url}\n", new UTF8Encoding(false));
        _rig.Lab.Run(_rig.Project.Root, "add", ".gitmodules");
        _rig.Lab.Run(_rig.Project.Root, "commit", "-q", "-m", "submodulo " + path);
        _rig.Lab.Run(_rig.Project.Root, "push", "-q", "origin", "develop");
    }

    // O executor de teste manda o endereço do GitHub para o bare local, só no `submodule update`.
    private void Serve() => _rig.Runner.Intercept = spec =>
    {
        if (!ScriptedRunner.IsGit(spec, "submodule") || !spec.Arguments.Contains("update")) return null;
        return new SystemProcessRunner().RunAsync(spec with { Arguments = ["-c", $"url.{_libBare}.insteadOf={LibUrl}", .. spec.Arguments] }, CancellationToken.None).GetAwaiter().GetResult();
    };

    private int SubmoduleUpdates => _rig.Runner.Calls.Count(call => ScriptedRunner.IsGit(call, "submodule") && call.Arguments.Contains("update"));

    private static PreparationStep Step(PreparationOutcome outcome, string id) => outcome.Steps.Single(step => step.Id == id);

    [Fact]
    public async Task Sem_pedir_o_submodulo_nao_e_baixado_nem_aparece_passo()
    {
        Declare("libs/lib", LibUrl);
        Serve();

        var outcome = await _rig.PrepareAsync();

        Assert.Equal(PreparationStates.Ready, outcome.State);
        Assert.DoesNotContain(outcome.Steps, step => step.Id is "submodules" or "lfs");
        Assert.Equal(0, SubmoduleUpdates);
        Assert.False(File.Exists(Path.Combine(outcome.Workspace!.WorkingDirectory, "libs", "lib", "lib.txt")));
    }

    [Fact]
    public async Task Pedido_baixa_o_submodulo_so_na_pasta_da_tarefa_com_o_endereco_conferido()
    {
        Declare("libs/lib", LibUrl);
        Serve();

        var outcome = await _rig.PrepareAsync(submodules: true);

        Assert.Equal(PreparationStates.Ready, outcome.State);
        Assert.Equal(StepStatuses.Done, Step(outcome, "submodules").Status);
        Assert.Contains("1 submódulo", Step(outcome, "submodules").Detail);
        Assert.Equal("da biblioteca", File.ReadAllText(Path.Combine(outcome.Workspace!.WorkingDirectory, "libs", "lib", "lib.txt")).Trim());
        // A pasta original do projeto não ganhou submódulo nenhum.
        Assert.False(File.Exists(Path.Combine(_rig.Project.Root, "libs", "lib", "lib.txt")));
        // O git recebeu o endereço que o Spock conferiu, os protocolos perigosos desligados e os hooks fora.
        var update = _rig.Runner.Calls.Single(call => ScriptedRunner.IsGit(call, "submodule") && call.Arguments.Contains("update"));
        Assert.Contains($"submodule.libs/lib.url={LibUrl}", update.Arguments);
        Assert.Contains("protocol.ext.allow=never", update.Arguments);
        Assert.Contains(update.Arguments, argument => argument.StartsWith("core.hooksPath=", StringComparison.Ordinal));
        Assert.Contains(_rig.Audit.Entries, entry => entry.Action == "repository.prepared" && entry.Detail!.Contains("\"submodules\":true"));
    }

    [Theory]
    [InlineData("https://gitlab.com/acme/lib.git")]
    [InlineData("http://github.com/acme/lib.git")]
    [InlineData("git@github.com:acme/lib.git")]
    [InlineData("acme/lib")]
    [InlineData("ssh://git@github.com/acme/lib.git")]
    [InlineData("file:///tmp/qualquer")]
    [InlineData("ext::sh -c touch% /tmp/pwned")]
    [InlineData("https://user:senha@github.com/acme/lib.git")]
    [InlineData("https://github.com.malicioso.example/acme/lib.git")]
    public async Task Endereco_que_nao_e_https_github_com_nunca_e_entregue_ao_git(string url)
    {
        Declare("libs/lib", url);
        Serve();

        var outcome = await _rig.PrepareAsync(submodules: true);

        Assert.Equal(PreparationStates.Ready, outcome.State);
        Assert.Equal(StepStatuses.Warning, Step(outcome, "submodules").Status);
        Assert.Contains("não baixados por segurança", Step(outcome, "submodules").Detail);
        Assert.Equal(0, SubmoduleUpdates);
    }

    [Theory]
    [InlineData("../fora")]
    [InlineData("a/../../fora")]
    [InlineData("/abs/fora")]
    [InlineData("-opcao")]
    [InlineData("lib/.git/x")]
    public async Task Caminho_de_submodulo_fora_da_pasta_e_recusado(string path)
    {
        // O gitlink só existe no índice para caminhos que o git aceita; aqui o .gitmodules mente sobre um submódulo legítimo.
        Declare("libs/lib", LibUrl);
        var modules = Path.Combine(_rig.Project.Root, ".gitmodules");
        File.WriteAllText(modules, File.ReadAllText(modules).Replace("path = libs/lib", $"path = {path}"), new UTF8Encoding(false));
        _rig.Lab.Run(_rig.Project.Root, "commit", "-q", "-am", "caminho torto");
        _rig.Lab.Run(_rig.Project.Root, "push", "-q", "origin", "develop");
        Serve();

        var outcome = await _rig.PrepareAsync(submodules: true);

        Assert.Equal(PreparationStates.Ready, outcome.State);
        Assert.Equal(0, SubmoduleUpdates);
    }

    [Fact]
    public async Task Entrada_no_gitmodules_sem_gitlink_e_ignorada()
    {
        var modules = Path.Combine(_rig.Project.Root, ".gitmodules");
        File.WriteAllText(modules, $"[submodule \"x\"]\n\tpath = x\n\turl = {LibUrl}\n", new UTF8Encoding(false));
        _rig.Lab.Run(_rig.Project.Root, "add", ".gitmodules");
        _rig.Lab.Run(_rig.Project.Root, "commit", "-q", "-m", "so o arquivo");
        _rig.Lab.Run(_rig.Project.Root, "push", "-q", "origin", "develop");
        Serve();

        var outcome = await _rig.PrepareAsync(submodules: true);

        Assert.Equal(0, SubmoduleUpdates);
        Assert.Equal(StepStatuses.Warning, Step(outcome, "submodules").Status);
    }

    [Fact]
    public async Task Repositorio_sem_submodulos_diz_que_nao_ha()
    {
        var outcome = await _rig.PrepareAsync(submodules: true);

        Assert.Equal(StepStatuses.Skipped, Step(outcome, "submodules").Status);
        Assert.Equal(0, SubmoduleUpdates);
    }

    [Fact]
    public async Task Falha_do_git_num_submodulo_nao_derruba_a_preparacao()
    {
        Declare("libs/lib", LibUrl);
        _rig.Runner.Intercept = spec => ScriptedRunner.IsGit(spec, "submodule") && spec.Arguments.Contains("update")
            ? new ProcessResult(1, "", "fatal: unable to access 'https://github.com/acme/lib.git/': Could not resolve host: github.com", false, false)
            : null;

        var outcome = await _rig.PrepareAsync(submodules: true);

        Assert.Equal(PreparationStates.Ready, outcome.State);
        Assert.Equal(StepStatuses.Warning, Step(outcome, "submodules").Status);
        Assert.Contains("falharam", Step(outcome, "submodules").Detail);
        // Rede fora do ar não gasta credencial: só uma tentativa.
        Assert.Equal(1, SubmoduleUpdates);
    }

    [Fact]
    public async Task Retomar_o_ambiente_nao_baixa_nada_de_novo()
    {
        Declare("libs/lib", LibUrl);
        Serve();
        await _rig.PrepareAsync();

        var resumed = await _rig.PrepareAsync(submodules: true, lfs: true);

        Assert.Equal(StepStatuses.Skipped, Step(resumed, "submodules").Status);
        Assert.Equal(StepStatuses.Skipped, Step(resumed, "lfs").Status);
        Assert.Equal(0, SubmoduleUpdates);
    }

    // ----- descartar um ambiente com submódulos -----

    private async Task<PreparedWorkspace> WithSubmoduleAsync()
    {
        Declare("libs/lib", LibUrl);
        Serve();
        var outcome = await _rig.PrepareAsync(submodules: true);
        Assert.Equal(StepStatuses.Done, Step(outcome, "submodules").Status);
        return outcome.Workspace!;
    }

    [Fact]
    public async Task Ambiente_com_submodulo_limpo_e_descartado_sem_force()
    {
        var workspace = await WithSubmoduleAsync();

        var result = await _rig.Services.Lifecycle.DiscardAsync(_id, "spock/app-1-tarefa", CancellationToken.None);

        Assert.True(result.Discarded);
        Assert.False(Directory.Exists(workspace.WorkingDirectory));
        Assert.DoesNotContain(_rig.Runner.Calls, call => call.Arguments.Contains("--force") || call.Arguments.Contains("-f"));
        Assert.Empty(await _rig.Services.Lifecycle.ListAsync(_id, CancellationToken.None) is { Count: > 0 } list ? list.Where(entry => entry.State == WorkspaceStates.Ready) : []);
    }

    [Fact]
    public async Task Submodulo_com_arquivo_novo_nao_e_descartado()
    {
        var workspace = await WithSubmoduleAsync();
        File.WriteAllText(Path.Combine(workspace.WorkingDirectory, "libs", "lib", "meu.txt"), "trabalho\n");

        var assessment = await _rig.Services.Lifecycle.AssessAsync(_id, "spock/app-1-tarefa", CancellationToken.None);

        Assert.False(assessment.Safe);
        await Assert.ThrowsAsync<EngineException>(() => _rig.Services.Lifecycle.DiscardAsync(_id, "spock/app-1-tarefa", CancellationToken.None));
        Assert.True(File.Exists(Path.Combine(workspace.WorkingDirectory, "libs", "lib", "meu.txt")));
    }

    [Fact]
    public async Task Commit_so_no_submodulo_nao_e_descartado_e_diz_por_que()
    {
        var workspace = await WithSubmoduleAsync();
        var sub = Path.Combine(workspace.WorkingDirectory, "libs", "lib");
        _rig.Lab.Run(sub, "checkout", "-q", "-b", "minha-correcao");
        _rig.Lab.Commit(sub, "fix.txt", "correcao\n", "correcao no submodulo");
        _rig.Lab.Run(sub, "checkout", "-q", "--detach", _rig.Lab.Run(sub, "rev-parse", "origin/main"));

        var assessment = await _rig.Services.Lifecycle.AssessAsync(_id, "spock/app-1-tarefa", CancellationToken.None);

        Assert.False(assessment.Safe);
        Assert.Contains(assessment.Reasons, reason => reason.Contains("submódulo"));
        await Assert.ThrowsAsync<EngineException>(() => _rig.Services.Lifecycle.DiscardAsync(_id, "spock/app-1-tarefa", CancellationToken.None));
        Assert.True(Directory.Exists(workspace.WorkingDirectory));
    }

    // ----- LFS -----

    private void WithLfsAttributes()
    {
        _rig.Lab.Commit(_rig.Project.Root, ".gitattributes", "*.bin filter=lfs diff=lfs merge=lfs -text\n", "lfs");
        _rig.Lab.Run(_rig.Project.Root, "push", "-q", "origin", "develop");
    }

    private static ProcessResult Ok(string output = "") => new(0, output, "", false, false);

    private static string Listing(long size, bool downloaded = false) =>
        $$"""{"files":[{"name":"a.bin","size":{{size}},"checkout":true,"downloaded":{{downloaded.ToString().ToLowerInvariant()}},"oid_type":"sha256","oid":"x","version":"v"}]}""";

    private List<ProcessSpec> Lfs(Func<ProcessSpec, ProcessResult?> script)
    {
        var seen = new List<ProcessSpec>();
        _rig.Runner.Intercept = spec =>
        {
            if (spec.Executable != "git" || !spec.Arguments.Contains("lfs")) return null;
            seen.Add(spec);
            return script(spec);
        };
        return seen;
    }

    private static bool Is(ProcessSpec spec, string verb) => spec.Arguments.Contains(verb);

    [Fact]
    public async Task Lfs_em_repositorio_que_nao_usa_diz_que_nao_ha_e_nao_chama_o_git_lfs()
    {
        var calls = Lfs(_ => Ok());

        var outcome = await _rig.PrepareAsync(lfs: true);

        Assert.Equal(StepStatuses.Skipped, Step(outcome, "lfs").Status);
        Assert.Empty(calls);
    }

    [Fact]
    public async Task Lfs_sem_o_git_lfs_instalado_orienta_e_nao_derruba_a_preparacao()
    {
        WithLfsAttributes();
        Lfs(spec => Is(spec, "version") ? new ProcessResult(1, "", "git: 'lfs' is not a git command.", false, false) : Ok());

        var outcome = await _rig.PrepareAsync(lfs: true);

        Assert.Equal(PreparationStates.Ready, outcome.State);
        Assert.Equal(StepStatuses.Warning, Step(outcome, "lfs").Status);
        Assert.Contains("não está instalado", Step(outcome, "lfs").Detail);
    }

    [Fact]
    public async Task Lfs_acima_do_limite_de_tamanho_nao_baixa_nada()
    {
        WithLfsAttributes();
        var calls = Lfs(spec => Is(spec, "ls-files") ? Ok(Listing(WorktreeExtras.MaxLfsBytes + 1)) : Ok());

        var outcome = await _rig.PrepareAsync(lfs: true);

        Assert.Equal(StepStatuses.Warning, Step(outcome, "lfs").Status);
        Assert.Contains("limite", Step(outcome, "lfs").Detail);
        Assert.DoesNotContain(calls, call => Is(call, "pull"));
    }

    [Theory]
    [InlineData("não é json")]
    [InlineData("{\"files\":[{\"name\":\"a.bin\",\"downloaded\":false}]}")]
    public async Task Lfs_sem_saber_o_tamanho_nao_baixa_nada(string listing)
    {
        WithLfsAttributes();
        var calls = Lfs(spec => Is(spec, "ls-files") ? Ok(listing) : Ok());

        var outcome = await _rig.PrepareAsync(lfs: true);

        Assert.Equal(StepStatuses.Warning, Step(outcome, "lfs").Status);
        Assert.DoesNotContain(calls, call => Is(call, "pull"));
    }

    [Fact]
    public async Task Lfs_dentro_do_limite_baixa_sem_pular_o_smudge_e_sem_token_em_argumento()
    {
        WithLfsAttributes();
        var calls = Lfs(spec => Is(spec, "ls-files") ? Ok(Listing(5 * 1024 * 1024)) : Ok());

        var outcome = await _rig.PrepareAsync(lfs: true);

        Assert.Equal(StepStatuses.Done, Step(outcome, "lfs").Status);
        Assert.Contains("5 MB", Step(outcome, "lfs").Detail);
        var pull = calls.Single(call => Is(call, "pull"));
        Assert.False(pull.Environment!.ContainsKey("GIT_LFS_SKIP_SMUDGE"));
        Assert.Contains("protocol.ext.allow=never", pull.Arguments);
    }

    [Fact]
    public async Task Lfs_negado_sem_credencial_repete_com_a_conexao_e_o_token_so_vai_no_ambiente()
    {
        const string Token = "ghp_TokenLfs0123456789";
        using var rig = new RepositoryRig(access: new FakeAccessSource((Token, "connection")));
        rig.Lab.InitWithOrigin(rig.Project.Root, "develop");
        rig.Authorize();
        rig.Lab.Commit(rig.Project.Root, ".gitattributes", "*.bin filter=lfs diff=lfs merge=lfs -text\n", "lfs");
        rig.Lab.Run(rig.Project.Root, "push", "-q", "origin", "develop");
        var pulls = new List<ProcessSpec>();
        rig.Runner.Intercept = spec =>
        {
            if (spec.Executable != "git" || !spec.Arguments.Contains("lfs")) return null;
            if (spec.Arguments.Contains("ls-files")) return Ok(Listing(1024));
            if (!spec.Arguments.Contains("pull")) return Ok();
            pulls.Add(spec);
            return spec.Environment?.ContainsKey("GIT_CONFIG_COUNT") == true ? Ok() : new ProcessResult(2, "", "batch response: Authorization error: https://github.com/acme/projeto.git/info/lfs/objects/batch", false, false);
        };

        var outcome = await rig.PrepareAsync(lfs: true);

        Assert.Equal(StepStatuses.Done, outcome.Steps.Single(step => step.Id == "lfs").Status);
        Assert.Equal(2, pulls.Count);
        Assert.DoesNotContain(Token, string.Join('\n', rig.Runner.Calls.SelectMany(call => call.Arguments)));
    }

    // ----- unidade: o endereço que o git vai usar -----

    [Theory]
    [InlineData("https://github.com/acme/lib.git", null, "https://github.com/acme/lib.git")]
    [InlineData("HTTPS://GitHub.com/acme/lib", null, "https://github.com/acme/lib.git")]
    [InlineData("../lib.git", "https://github.com/acme/app.git", "https://github.com/acme/lib.git")]
    [InlineData("./lib.git", "https://github.com/acme/app.git", null)]
    [InlineData("../../outro/lib.git", "https://github.com/acme/app.git", "https://github.com/outro/lib.git")]
    [InlineData("../../../x.git", "https://github.com/acme/app.git", null)]
    [InlineData("../lib.git", "git@github.com:acme/app.git", null)]
    [InlineData("../lib.git", null, null)]
    [InlineData("../lib.git", "https://gitlab.com/acme/app.git", null)]
    [InlineData("", null, null)]
    public void Endereco_resolvido_so_existe_para_https_github_com(string declared, string? origin, string? expected) =>
        Assert.Equal(expected, WorktreeExtras.ResolveUrl(declared, origin));
}
