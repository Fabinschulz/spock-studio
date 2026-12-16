using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Repositories;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O clone gerenciado. O git é o de verdade; o "servidor" é um repositório bare local. O endereço do pedido é sempre o HTTPS do GitHub
// (é o único que o Spock aceita) e o executor de teste o redireciona para o bare local só no momento do clone. Nada vai à rede, e por isso
// a autenticação do GitHub e a recusa por falta de permissão são simuladas no executor: isso prova o que o Spock manda e como reage, não
// o que o GitHub responde.
public sealed class ManagedCloneTests : IDisposable
{
    private const string Url = "https://github.com/acme/projeto.git";
    private const string Token = "ghp_TokenDeTeste0123456789";
    private readonly RepositoryRig _rig;
    private readonly string _bare;

    public ManagedCloneTests()
    {
        _rig = new RepositoryRig();
        var seed = Path.Combine(_rig.Lab.Folder, "semente");
        Directory.CreateDirectory(seed);
        _bare = _rig.Lab.InitWithOrigin(seed, "develop", "master");
    }

    public void Dispose() => _rig.Dispose();

    private static ProcessResult Fail(string stderr) => new(128, "", stderr, false, false);

    private static string TargetOf(ProcessSpec spec) => spec.Arguments[^1];

    // Troca o endereço do GitHub pelo bare local e, depois do clone, devolve o origin ao endereço HTTPS (que é o que o git guardaria).
    private ProcessResult? RedirectClone(ProcessSpec spec)
    {
        if (!ScriptedRunner.IsGit(spec, "clone")) return null;
        var arguments = spec.Arguments.Select(argument => argument == Url ? _bare : argument).ToList();
        var result = new SystemProcessRunner().RunAsync(spec with { Arguments = arguments }, CancellationToken.None).GetAwaiter().GetResult();
        if (result.ExitCode == 0) _rig.Lab.Run(TargetOf(spec), "remote", "set-url", "origin", Url);
        return result;
    }

    private Task<PreparationOutcome> PrepareFromUrlAsync(string branch = "spock/app-1-tarefa", string url = Url) =>
        _rig.PrepareAsync(branch, fetch: false, target: new RepositoryRequest(null, url, null));

    private int Clones => _rig.Runner.Calls.Count(call => ScriptedRunner.IsGit(call, "clone"));

    // 7, 18 (clone temporário) e o isolamento do diretório pessoal
    [Fact]
    public async Task Url_manual_clona_para_a_pasta_do_spock_e_prepara_a_tarefa_no_clone()
    {
        _rig.Runner.Intercept = RedirectClone;

        var outcome = await PrepareFromUrlAsync();

        var workspace = outcome.Workspace!;
        Assert.Equal(PreparationStates.Ready, outcome.State);
        Assert.Equal(WorkspaceKinds.Clone, workspace.Kind);
        Assert.Equal("develop", workspace.BaseBranch);
        Assert.Equal(Url, workspace.RepositoryUrl);
        var repos = Path.Combine(_rig.Project.DataDir, ManagedCloneService.Folder);
        var clone = Assert.Single(Directory.EnumerateDirectories(repos));
        Assert.True(Directory.Exists(Path.Combine(clone, ManagedCloneService.RepositoryFolder, ".git")));
        Assert.StartsWith(Path.Combine(_rig.Project.DataDir, TaskEnvironmentService.Folder), workspace.WorkingDirectory);
        Assert.DoesNotContain(Directory.EnumerateDirectories(clone), name => Path.GetFileName(name).Contains(".partial-"));
        // O clone vira um projeto do Spock (é por ele que Boot, índice e Harness enxergam o repositório).
        Assert.Contains(_rig.Workspace.Projects(), project => project.ProjectId == workspace.ProjectId);
        Assert.Contains(outcome.Steps, step => step.Id == "clone" && step.Status == StepStatuses.Done);
        Assert.False(File.Exists(Path.Combine(workspace.WorkingDirectory, ".gitmodules")));
    }

    [Fact]
    public async Task Uma_segunda_tarefa_no_mesmo_repositorio_reaproveita_o_clone()
    {
        _rig.Runner.Intercept = RedirectClone;

        var one = await PrepareFromUrlAsync("spock/app-1-primeira");
        var two = await PrepareFromUrlAsync("spock/app-2-segunda");

        Assert.Equal(1, Clones);
        Assert.Equal(one.Workspace!.ProjectId, two.Workspace!.ProjectId);
        Assert.NotEqual(one.Workspace.WorkingDirectory, two.Workspace.WorkingDirectory);
        Assert.Contains(two.Steps, step => step.Id == "locate" && step.Status == StepStatuses.Done);
    }

    [Fact]
    public async Task O_clone_sai_com_hooks_desligados_sem_submodulos_sem_lfs_e_sem_protocolos_perigosos()
    {
        _rig.Runner.Intercept = RedirectClone;

        await PrepareFromUrlAsync();

        var clone = _rig.Runner.Calls.Single(call => ScriptedRunner.IsGit(call, "clone"));
        Assert.Contains("--no-recurse-submodules", clone.Arguments);
        Assert.Contains("protocol.ext.allow=never", clone.Arguments);
        Assert.Contains(clone.Arguments, argument => argument.StartsWith("core.hooksPath=", StringComparison.Ordinal));
        Assert.Contains("filter.lfs.required=false", clone.Arguments);
        Assert.Equal("1", clone.Environment!["GIT_LFS_SKIP_SMUDGE"]);
        Assert.Equal("0", clone.Environment["GIT_TERMINAL_PROMPT"]);
        // O endereço vem depois de "--": nunca é lido como opção.
        Assert.Equal("--", clone.Arguments[^3]);
        Assert.Equal(Url, clone.Arguments[^2]);
    }

    [Fact]
    public async Task Em_producao_o_clone_recusa_o_protocolo_file()
    {
        using var strict = new RepositoryRig(allowLocalSources: false);
        strict.Runner.Intercept = spec => ScriptedRunner.IsGit(spec, "clone") ? Fail("fatal: unable to access: Could not resolve host: github.com") : null;

        await strict.PrepareAsync(fetch: false, target: new RepositoryRequest(null, Url, null));

        var clone = strict.Runner.Calls.Single(call => ScriptedRunner.IsGit(call, "clone"));
        Assert.Contains("protocol.file.allow=never", clone.Arguments);
    }

    [Fact]
    public async Task Submodulos_e_lfs_sao_avisados_e_nao_baixados()
    {
        var seed = Path.Combine(_rig.Lab.Folder, "com-extras");
        Directory.CreateDirectory(seed);
        _rig.Lab.InitWithOrigin(seed, "develop");
        _rig.Lab.Commit(seed, ".gitmodules", "[submodule \"x\"]\n\tpath = x\n\turl = https://example.com/x.git\n", "submodulo declarado");
        _rig.Lab.Commit(seed, ".gitattributes", "*.bin filter=lfs diff=lfs merge=lfs -text\n", "lfs");
        _rig.Lab.Run(seed, "push", "-q", "origin", "develop");
        var bare = _rig.Lab.Run(seed, "remote", "get-url", "origin");
        _rig.Runner.Intercept = spec =>
        {
            if (!ScriptedRunner.IsGit(spec, "clone")) return null;
            var result = new SystemProcessRunner().RunAsync(spec with { Arguments = [.. spec.Arguments.Select(argument => argument == Url ? bare : argument)] }, CancellationToken.None).GetAwaiter().GetResult();
            if (result.ExitCode == 0) _rig.Lab.Run(TargetOf(spec), "remote", "set-url", "origin", Url);
            return result;
        };

        var outcome = await PrepareFromUrlAsync();

        Assert.Equal(PreparationStates.Ready, outcome.State);
        Assert.Contains(outcome.Steps, step => step.Id == "submodules" && step.Status == StepStatuses.Warning);
        Assert.Contains(outcome.Steps, step => step.Id == "lfs" && step.Status == StepStatuses.Warning);
        Assert.False(Directory.Exists(Path.Combine(outcome.Workspace!.WorkingDirectory, "x")));
    }

    // 18
    [Fact]
    public async Task Clone_interrompido_nao_deixa_clone_pela_metade_e_a_proxima_tentativa_funciona()
    {
        var fail = true;
        _rig.Runner.Intercept = spec =>
        {
            if (!ScriptedRunner.IsGit(spec, "clone")) return null;
            if (fail)
            {
                // O processo escreveu parte do clone e caiu.
                Directory.CreateDirectory(TargetOf(spec));
                File.WriteAllText(Path.Combine(TargetOf(spec), "metade.txt"), "x");
                throw new OperationCanceledException();
            }
            return RedirectClone(spec);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PrepareFromUrlAsync());

        var folder = Path.Combine(_rig.Project.DataDir, ManagedCloneService.Folder);
        Assert.Empty(Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories).Where(path => Path.GetFileName(path).StartsWith("repo", StringComparison.Ordinal)));

        fail = false;
        var retried = await PrepareFromUrlAsync();
        Assert.Equal(PreparationStates.Ready, retried.State);
    }

    [Fact]
    public async Task Sobra_de_um_clone_parcial_de_uma_execucao_que_morreu_e_limpa_na_proxima_tentativa()
    {
        var remote = RepositoryRemoteParser.Parse(Url);
        var folder = Path.Combine(_rig.Project.DataDir, ManagedCloneService.Folder, ManagedCloneService.IdOf(remote));
        var stale = Path.Combine(folder, ManagedCloneService.RepositoryFolder + ".partial-deadbeef");
        Directory.CreateDirectory(Path.Combine(stale, ".git", "objects"));
        File.WriteAllText(Path.Combine(stale, ".git", "objects", "pack-1"), "lixo");
        File.SetAttributes(Path.Combine(stale, ".git", "objects", "pack-1"), FileAttributes.ReadOnly);
        _rig.Runner.Intercept = RedirectClone;

        var outcome = await PrepareFromUrlAsync();

        Assert.Equal(PreparationStates.Ready, outcome.State);
        Assert.False(Directory.Exists(stale));
    }

    [Fact]
    public async Task Pasta_no_lugar_do_clone_que_nao_e_o_clone_nao_e_apagada()
    {
        var remote = RepositoryRemoteParser.Parse(Url);
        var squatter = Path.Combine(_rig.Project.DataDir, ManagedCloneService.Folder, ManagedCloneService.IdOf(remote), ManagedCloneService.RepositoryFolder);
        Directory.CreateDirectory(squatter);
        File.WriteAllText(Path.Combine(squatter, "de-outra-pessoa.txt"), "nao apague\n");
        _rig.Runner.Intercept = RedirectClone;

        var outcome = await PrepareFromUrlAsync();

        Assert.Equal(PreparationStates.Blocked, outcome.State);
        Assert.Equal(RepositoryErrorCodes.ClonePathTaken, outcome.Code);
        Assert.True(File.Exists(Path.Combine(squatter, "de-outra-pessoa.txt")));
        Assert.Equal(0, Clones);
    }

    // 9
    [Theory]
    [InlineData("remote: Repository not found.\nfatal: Authentication failed for 'https://github.com/acme/projeto.git/'", RepositoryErrorCodes.AccessDenied)]
    [InlineData("fatal: could not read Username for 'https://github.com': terminal prompts disabled", RepositoryErrorCodes.AccessDenied)]
    [InlineData("fatal: unable to access 'https://github.com/acme/projeto.git/': Could not resolve host: github.com", RepositoryErrorCodes.Unreachable)]
    [InlineData("fatal: algo que o git nunca disse antes", RepositoryErrorCodes.CloneFailed)]
    public async Task Repositorio_inacessivel_explica_o_motivo_e_nao_deixa_nada(string stderr, string code)
    {
        _rig.Runner.Intercept = spec => ScriptedRunner.IsGit(spec, "clone") ? Fail(stderr) : null;

        var outcome = await PrepareFromUrlAsync();

        Assert.Equal(PreparationStates.Blocked, outcome.State);
        Assert.Equal(code, outcome.Code);
        Assert.Equal(StepStatuses.Failed, outcome.Steps.Last().Status);
        var folder = Path.Combine(_rig.Project.DataDir, ManagedCloneService.Folder);
        Assert.Empty(Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories).Where(path => Path.GetFileName(path).StartsWith("repo", StringComparison.Ordinal)));
        Assert.Empty(_rig.Workspace.Projects());
        // O texto cru do git, com o endereço, não vai à interface.
        Assert.DoesNotContain("github.com/acme", outcome.Message);
    }

    [Fact]
    public async Task Acesso_negado_sem_login_do_gh_orienta_a_entrar_e_nao_tenta_de_novo()
    {
        _rig.Runner.Intercept = spec => ScriptedRunner.IsGit(spec, "clone") ? Fail("fatal: Authentication failed") : null;

        var outcome = await PrepareFromUrlAsync();

        Assert.Equal(RepositoryErrorCodes.AccessDenied, outcome.Code);
        Assert.Contains("gh auth login", outcome.Message);
        Assert.Equal(1, Clones);
    }

    // 8
    [Fact]
    public async Task Repositorio_privado_com_login_do_gh_clona_sem_o_token_aparecer_em_argumento_arquivo_ou_registro()
    {
        using var rig = new RepositoryRig(Token);
        var seed = Path.Combine(rig.Lab.Folder, "semente");
        Directory.CreateDirectory(seed);
        var bare = rig.Lab.InitWithOrigin(seed, "develop");
        var asked = new List<IReadOnlyDictionary<string, string>?>();
        rig.Runner.Intercept = spec =>
        {
            if (!ScriptedRunner.IsGit(spec, "clone")) return null;
            asked.Add(spec.Environment);
            if (spec.Environment?.ContainsKey("GIT_CONFIG_COUNT") != true) return Fail("remote: Repository not found.\nfatal: Authentication failed");
            var result = new SystemProcessRunner().RunAsync(spec with { Arguments = [.. spec.Arguments.Select(argument => argument == Url ? bare : argument)] }, CancellationToken.None).GetAwaiter().GetResult();
            if (result.ExitCode == 0) rig.Lab.Run(TargetOf(spec), "remote", "set-url", "origin", Url);
            return result;
        };

        var outcome = await rig.PrepareAsync(fetch: false, target: new RepositoryRequest(null, Url, null));

        Assert.Equal(PreparationStates.Ready, outcome.State);
        Assert.Equal(2, asked.Count);
        Assert.False(asked[0]!.ContainsKey("GIT_CONFIG_COUNT"));
        var header = asked[1]!["GIT_CONFIG_VALUE_0"];
        Assert.Equal("AUTHORIZATION: basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("x-access-token:" + Token)), header);
        // A chave da configuração vale só para o github.com: o token não segue para outro servidor.
        Assert.Equal("http.https://github.com/.extraheader", asked[1]!["GIT_CONFIG_KEY_0"]);

        var everywhere = string.Join('\n', rig.Runner.Calls.SelectMany(call => call.Arguments).Concat(rig.Audit.Entries.Select(entry => entry.Detail)));
        Assert.DoesNotContain(Token, everywhere);
        Assert.DoesNotContain(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("x-access-token:" + Token)), everywhere);
        var clone = Directory.EnumerateDirectories(Path.Combine(rig.Project.DataDir, ManagedCloneService.Folder)).Single();
        Assert.DoesNotContain(Token, File.ReadAllText(Path.Combine(clone, "clone.json")));
        Assert.DoesNotContain(Token, rig.Lab.Run(Path.Combine(clone, ManagedCloneService.RepositoryFolder), "config", "--list"));
        Assert.Equal(Url, rig.Lab.Run(Path.Combine(clone, ManagedCloneService.RepositoryFolder), "remote", "get-url", "origin"));
    }

    [Fact]
    public async Task O_token_do_github_nunca_e_enviado_a_outro_servidor()
    {
        using var rig = new RepositoryRig(Token);
        rig.Runner.Intercept = spec => ScriptedRunner.IsGit(spec, "clone") ? Fail("fatal: Authentication failed") : null;

        var outcome = await rig.PrepareAsync(fetch: false, target: new RepositoryRequest(null, "https://gitlab.com/acme/projeto.git", null));

        Assert.Equal(RepositoryErrorCodes.AccessDenied, outcome.Code);
        Assert.Single(rig.Runner.Calls, call => ScriptedRunner.IsGit(call, "clone"));
        Assert.All(rig.Runner.Calls, call => Assert.False(call.Environment?.ContainsKey("GIT_CONFIG_COUNT") == true));
    }

    [Fact]
    public async Task O_servico_de_clone_recusa_endereco_com_credencial_ou_fora_de_https_mesmo_chamado_direto()
    {
        var service = new ManagedCloneService(new GitExecutor(new SystemProcessRunner(), "x"), new GitHubGitAuth(null), new LocalFileSystem(), _rig.Project.DataDir, allowLocalSources: false);

        foreach (var url in new[] { "https://token@github.com/acme/projeto.git", "http://github.com/acme/projeto.git", "file:///tmp/x", "ext::sh -c id", "C:\\repos\\x" })
        {
            var error = await Assert.ThrowsAsync<EngineException>(() =>
                service.EnsureAsync(new RepositoryRemote(RepositoryProviders.Other, "github.com", "acme", "projeto", url), CancellationToken.None));
            Assert.Equal(RepositoryRemoteParser.InvalidCode, error.Code);
        }
        Assert.False(Directory.Exists(Path.Combine(_rig.Project.DataDir, ManagedCloneService.Folder)));
    }

    [Fact]
    public void A_pasta_do_clone_vem_do_hash_do_repositorio_e_nao_do_texto_informado()
    {
        var service = new ManagedCloneService(new GitExecutor(new SystemProcessRunner(), "x"), new GitHubGitAuth(null), new LocalFileSystem(), _rig.Project.DataDir);

        var folder = service.FolderOf(RepositoryRemoteParser.Parse("https://github.com/Acme/Projeto.git"));

        Assert.StartsWith(Path.Combine(_rig.Project.DataDir, ManagedCloneService.Folder) + Path.DirectorySeparatorChar, folder);
        Assert.Matches("^[0-9a-f]{12}$", Path.GetFileName(folder));
        Assert.Equal(folder, service.FolderOf(RepositoryRemoteParser.Parse("git@github.com:acme/projeto")));
    }
}
