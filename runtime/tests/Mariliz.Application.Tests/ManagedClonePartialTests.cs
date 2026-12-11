using System.Text.RegularExpressions;
using Mariliz.Application.Ports;
using Mariliz.Application.Repositories;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// Clone parcial (--filter=blob:none) com git de verdade. O "servidor" é um bare local que aceita filtro e é falado por file://, porque num
// clone por caminho comum o git ignora o filtro. O endereço do pedido segue sendo o HTTPS do GitHub: o executor de teste o troca no clone e,
// depois, reescreve o endereço nas buscas. Nada vai à rede; a queda do servidor é real: a pasta do bare some e o git falha de verdade.
// A criação da worktree não é redirecionada: se faltasse arquivo, o git tentaria o github.com de verdade e o teste falharia.
public sealed class ManagedClonePartialTests : IDisposable
{
    private const string Url = "https://github.com/acme/projeto.git";
    private const string Token = "ghp_TokenDeTeste0123456789";
    private readonly RepositoryRig _rig = new();
    private readonly Server _server;

    public ManagedClonePartialTests() => _server = new Server(_rig);

    public void Dispose() => _rig.Dispose();

    private sealed class Server
    {
        private readonly RepositoryRig _rig;
        public string Bare { get; }
        public string FileUrl { get; }
        public string Seed { get; }
        public string Away => Bare + "-fora";

        // develop (HEAD do servidor): vários commits, cada um mudando a.txt e criando um arquivo; release: a.txt diferente e r.txt.
        public Server(RepositoryRig rig, bool lfsAndSubmodules = false)
        {
            _rig = rig;
            Seed = Path.Combine(rig.Lab.Folder, "semente");
            Directory.CreateDirectory(Seed);
            Bare = rig.Lab.InitWithOrigin(Seed, "develop", "release");
            for (var i = 2; i <= 4; i++)
            {
                rig.Lab.Commit(Seed, "a.txt", $"versao {i}\n", $"a {i}");
                rig.Lab.Commit(Seed, $"pasta/arquivo-{i}.txt", $"conteudo {i}\n", $"arquivo {i}");
            }
            if (lfsAndSubmodules)
            {
                rig.Lab.Commit(Seed, ".gitmodules", "[submodule \"x\"]\n\tpath = x\n\turl = https://example.com/x.git\n", "submodulo declarado");
                rig.Lab.Commit(Seed, ".gitattributes", "*.bin filter=lfs diff=lfs merge=lfs -text\n", "lfs");
            }
            rig.Lab.Run(Seed, "push", "-q", "origin", "develop");
            rig.Lab.Run(Seed, "checkout", "-q", "release");
            rig.Lab.Commit(Seed, "a.txt", "versao da release\n", "release");
            rig.Lab.Commit(Seed, "r.txt", "so na release\n", "r");
            rig.Lab.Run(Seed, "push", "-q", "origin", "release");
            rig.Lab.Run(Seed, "checkout", "-q", "develop");
            rig.Lab.Run(Bare, "config", "uploadpack.allowFilter", "true");
            FileUrl = new Uri(Bare).AbsoluteUri;
        }

        public void TakeDown() => Directory.Move(Bare, Away);

        public void BringBack() => Directory.Move(Away, Bare);

        // Clone: troca o endereço do GitHub pelo bare e, depois, devolve o origin ao HTTPS. Buscas (a da base e a dos arquivos sob demanda):
        // o git que o motor chama continua falando com o remoto "origin" de verdade (com o filtro gravado nele); só o endereço é reescrito
        // para essa chamada, por configuração de ambiente, de modo que "remote get-url" segue devolvendo o HTTPS.
        public ProcessResult? Redirect(ProcessSpec spec, bool keepFilter = true)
        {
            if (ScriptedRunner.IsGit(spec, "fetch"))
            {
                var environment = new Dictionary<string, string>(spec.Environment ?? new Dictionary<string, string>());
                var index = environment.TryGetValue("GIT_CONFIG_COUNT", out var count) ? int.Parse(count) : 0;
                environment["GIT_CONFIG_COUNT"] = (index + 1).ToString();
                environment[$"GIT_CONFIG_KEY_{index}"] = $"url.{FileUrl}.insteadOf";
                environment[$"GIT_CONFIG_VALUE_{index}"] = Url;
                return new SystemProcessRunner().RunAsync(spec with { Environment = environment }, CancellationToken.None).GetAwaiter().GetResult();
            }
            if (!ScriptedRunner.IsGit(spec, "clone")) return null;
            var arguments = spec.Arguments.Where(argument => keepFilter || argument != "--filter=blob:none").Select(argument => argument == Url ? FileUrl : argument).ToList();
            var result = new SystemProcessRunner().RunAsync(spec with { Arguments = arguments }, CancellationToken.None).GetAwaiter().GetResult();
            if (result.ExitCode == 0) _rig.Lab.Run(spec.Arguments[^1], "remote", "set-url", "origin", Url);
            return result;
        }
    }

    private static ProcessResult Fail(string stderr) => new(128, "", stderr, false, false);

    private static int Count(RepositoryRig rig, string verb) => rig.Runner.Calls.Count(call => ScriptedRunner.IsGit(call, verb));

    private static string CloneRoot(RepositoryRig rig) =>
        Path.Combine(Directory.EnumerateDirectories(Path.Combine(rig.Project.DataDir, ManagedCloneService.Folder)).Single(), ManagedCloneService.RepositoryFolder);

    private static string CloneRecord(RepositoryRig rig) =>
        Path.Combine(Directory.EnumerateDirectories(Path.Combine(rig.Project.DataDir, ManagedCloneService.Folder)).Single(), "clone.json");

    private Task<PreparationOutcome> PrepareAsync(string branch, string? baseBranch = null, bool fetch = false, RepositoryRig? rig = null) =>
        (rig ?? _rig).PrepareAsync(branch, baseBranch, fetch: fetch, target: new RepositoryRequest(null, Url, null));

    private static IEnumerable<string> Branches(RepositoryRig rig, string root) =>
        rig.Lab.Run(root, "for-each-ref", "--format=%(refname:short)", "refs/heads/spock/").Split('\n', StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public async Task Clone_parcial_tem_o_historico_sem_os_arquivos_antigos_e_a_worktree_abre_com_os_arquivos_certos()
    {
        _rig.Runner.Intercept = spec => _server.Redirect(spec);

        var outcome = await PrepareAsync("spock/app-1-primeira");

        Assert.Equal(PreparationStates.Ready, outcome.State);
        var clone = Assert.Single(_rig.Runner.Calls, call => ScriptedRunner.IsGit(call, "clone"));
        Assert.Contains("--filter=blob:none", clone.Arguments);
        Assert.Contains("--no-recurse-submodules", clone.Arguments);
        Assert.Contains(clone.Arguments, argument => argument.StartsWith("core.hooksPath=", StringComparison.Ordinal));
        var root = CloneRoot(_rig);
        Assert.Equal("true", _rig.Lab.Run(root, "config", "--get", "remote.origin.promisor"));
        // O histórico veio inteiro; o conteúdo dos arquivos antigos, não.
        Assert.Equal("7", _rig.Lab.Run(root, "rev-list", "--count", "origin/develop"));
        Assert.Contains("?", _rig.Lab.Run(root, "rev-list", "--objects", "--missing=print", "origin/develop"));
        Assert.Contains("\"partial\":true", File.ReadAllText(CloneRecord(_rig)));
        Assert.Contains(outcome.Steps, step => step.Id == "clone" && step.Status == StepStatuses.Done && step.Detail!.Contains("modo parcial"));

        var worktree = outcome.Workspace!.WorkingDirectory;
        Assert.Equal("versao 4", File.ReadAllText(Path.Combine(worktree, "a.txt")).Trim());
        Assert.Equal("conteudo 3", File.ReadAllText(Path.Combine(worktree, "pasta", "arquivo-3.txt")).Trim());
        Assert.Equal("", _rig.Lab.Run(worktree, "status", "--porcelain"));
    }

    [Fact]
    public async Task Repetir_devolve_o_mesmo_clone_e_a_segunda_tarefa_nao_baixa_de_novo()
    {
        _rig.Runner.Intercept = spec => _server.Redirect(spec);

        var one = await PrepareAsync("spock/app-1-primeira");
        var two = await PrepareAsync("spock/app-2-segunda");
        var again = await PrepareAsync("spock/app-1-primeira");

        Assert.Equal(1, Count(_rig, "clone"));
        Assert.Equal(one.Workspace!.ProjectId, two.Workspace!.ProjectId);
        Assert.Equal(one.Workspace.WorkingDirectory, again.Workspace!.WorkingDirectory);
        Assert.False(again.Workspace.Created);
        Assert.Equal("versao 4", File.ReadAllText(Path.Combine(two.Workspace.WorkingDirectory, "a.txt")).Trim());
        Assert.Contains(two.Steps, step => step.Id == "locate" && step.Status == StepStatuses.Done);
    }

    [Fact]
    public async Task Base_diferente_da_branch_aberta_tem_os_arquivos_buscados_antes_da_worktree()
    {
        _rig.Runner.Intercept = spec => _server.Redirect(spec);
        await PrepareAsync("spock/app-1-primeira");
        var fetchesBefore = Count(_rig, "fetch");

        var outcome = await PrepareAsync("spock/app-2-release", baseBranch: "release");

        Assert.Equal(PreparationStates.Ready, outcome.State);
        var worktree = outcome.Workspace!.WorkingDirectory;
        Assert.Equal("versao da release", File.ReadAllText(Path.Combine(worktree, "a.txt")).Trim());
        Assert.Equal("so na release", File.ReadAllText(Path.Combine(worktree, "r.txt")).Trim());
        Assert.False(Directory.Exists(Path.Combine(worktree, "pasta")));
        // Os arquivos vieram numa busca nossa (só o que faltava), não no meio do "worktree add".
        var fetches = _rig.Runner.Calls.Where(call => ScriptedRunner.IsGit(call, "fetch")).Skip(fetchesBefore).ToList();
        var blobs = Assert.Single(fetches);
        Assert.Contains("--filter=blob:none", blobs.Arguments);
        Assert.Contains("origin", blobs.Arguments);
        Assert.All(blobs.Arguments.Skip(blobs.Arguments.ToList().IndexOf("origin") + 1), id => Assert.Matches("^[0-9a-f]{40}$", id));
    }

    [Fact]
    public async Task Atualizar_a_base_de_um_clone_parcial_traz_o_commit_novo_e_a_worktree_tem_o_arquivo_novo()
    {
        _rig.Runner.Intercept = spec => _server.Redirect(spec);
        await PrepareAsync("spock/app-1-primeira");
        _rig.Lab.Advance(_server.Bare, "develop", "novo.txt", "do servidor\n");

        var outcome = await PrepareAsync("spock/app-2-segunda", fetch: true);

        Assert.Equal(PreparationStates.Ready, outcome.State);
        Assert.Equal("do servidor", File.ReadAllText(Path.Combine(outcome.Workspace!.WorkingDirectory, "novo.txt")).Trim());
        Assert.Equal(1, Count(_rig, "clone"));
    }

    [Fact]
    public async Task Sem_rede_para_buscar_os_arquivos_a_preparacao_para_antes_de_criar_qualquer_coisa_e_o_clone_continua_valido()
    {
        _rig.Runner.Intercept = spec => _server.Redirect(spec);
        await PrepareAsync("spock/app-1-primeira");
        var root = CloneRoot(_rig);
        var projectId = Assert.Single(_rig.Workspace.Projects()).ProjectId;
        _server.TakeDown();

        var outcome = await PrepareAsync("spock/app-2-release", baseBranch: "release");

        Assert.Equal(PreparationStates.Blocked, outcome.State);
        Assert.Equal(RepositoryErrorCodes.Unreachable, outcome.Code);
        Assert.Contains("parcial", outcome.Message);
        Assert.Contains("internet", outcome.Message);
        Assert.Contains(outcome.Steps, step => step.Id == "files" && step.Status == StepStatuses.Failed);
        Assert.DoesNotContain(outcome.Steps, step => step.Id == "workspace");
        // Nada ficou pela metade: sem branch, sem pasta do ambiente, sem sobra de clone, e o clone segue sendo um repositório utilizável.
        Assert.Equal(["spock/app-1-primeira"], Branches(_rig, root));
        Assert.False(Directory.Exists(TaskEnvironmentService.EnvironmentFolder(_rig.Project.DataDir, projectId, "spock/app-2-release")));
        Assert.Equal("true", _rig.Lab.Run(root, "rev-parse", "--is-inside-work-tree"));
        Assert.Empty(Directory.EnumerateDirectories(Path.GetDirectoryName(root)!, "*.partial-*"));
        Assert.DoesNotContain("github.com/acme", outcome.Message);

        // Voltou a rede: a mesma chamada passa, sem clonar de novo.
        _server.BringBack();
        var retried = await PrepareAsync("spock/app-2-release", baseBranch: "release");
        Assert.Equal(PreparationStates.Ready, retried.State);
        Assert.Equal("so na release", File.ReadAllText(Path.Combine(retried.Workspace!.WorkingDirectory, "r.txt")).Trim());
        Assert.Equal(1, Count(_rig, "clone"));
    }

    [Fact]
    public async Task Clone_completo_de_antes_continua_valido_e_nao_toca_na_rede_para_criar_a_worktree()
    {
        _rig.Runner.Intercept = spec => _server.Redirect(spec, keepFilter: false);
        await PrepareAsync("spock/app-1-primeira");
        var root = CloneRoot(_rig);
        Assert.Throws<InvalidOperationException>(() => _rig.Lab.Run(root, "config", "--get", "remote.origin.promisor"));
        // Registro do formato antigo: sem o campo "partial".
        var record = CloneRecord(_rig);
        File.WriteAllText(record, Regex.Replace(File.ReadAllText(record), ",\"partial\":(true|false)", ""));
        Assert.DoesNotContain("partial", File.ReadAllText(record));
        var fetchesBefore = Count(_rig, "fetch");
        _server.TakeDown();

        var outcome = await PrepareAsync("spock/app-2-release", baseBranch: "release");

        Assert.Equal(PreparationStates.Ready, outcome.State);
        Assert.Equal("so na release", File.ReadAllText(Path.Combine(outcome.Workspace!.WorkingDirectory, "r.txt")).Trim());
        Assert.Equal(fetchesBefore, Count(_rig, "fetch"));
        Assert.Equal(1, Count(_rig, "clone"));
        Assert.DoesNotContain(outcome.Steps, step => step.Id == "clone" && step.Detail!.Contains("modo parcial"));
    }

    [Fact]
    public async Task Servidor_que_nao_aceita_filtro_entrega_os_arquivos_todos_e_a_worktree_nao_busca_nada()
    {
        // O git avisa, ignora o filtro e traz tudo (e ainda assim marca o clone como parcial). Não falta arquivo: nada a buscar depois.
        _rig.Lab.Run(_server.Bare, "config", "uploadpack.allowFilter", "false");
        _rig.Runner.Intercept = spec => _server.Redirect(spec);
        await PrepareAsync("spock/app-1-primeira");
        Assert.DoesNotContain("?", _rig.Lab.Run(CloneRoot(_rig), "rev-list", "--objects", "--missing=print", "--all"));
        _server.TakeDown();

        var outcome = await PrepareAsync("spock/app-2-release", baseBranch: "release");

        Assert.Equal(PreparationStates.Ready, outcome.State);
        Assert.Contains("--filter=blob:none", _rig.Runner.Calls.Single(call => ScriptedRunner.IsGit(call, "clone")).Arguments);
        Assert.Equal(0, Count(_rig, "fetch"));
    }

    [Fact]
    public async Task Clone_parcial_interrompido_no_fim_nao_deixa_pasta_e_a_proxima_tentativa_funciona()
    {
        var interrupt = true;
        _rig.Runner.Intercept = spec =>
        {
            var result = _server.Redirect(spec);
            if (result is not null && interrupt) throw new OperationCanceledException();
            return result;
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PrepareAsync("spock/app-1-primeira"));

        var folder = Path.Combine(_rig.Project.DataDir, ManagedCloneService.Folder);
        Assert.Empty(Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories).Where(path => Path.GetFileName(path).StartsWith("repo", StringComparison.Ordinal)));

        interrupt = false;
        var retried = await PrepareAsync("spock/app-1-primeira");
        Assert.Equal(PreparationStates.Ready, retried.State);
        Assert.Equal("versao 4", File.ReadAllText(Path.Combine(retried.Workspace!.WorkingDirectory, "a.txt")).Trim());
    }

    [Fact]
    public async Task Repositorio_privado_busca_os_arquivos_da_base_com_o_login_do_gh_sem_o_token_aparecer_em_lugar_nenhum()
    {
        using var rig = new RepositoryRig(Token);
        var server = new Server(rig);
        rig.Runner.Intercept = spec =>
        {
            var credentialed = spec.Environment?.ContainsKey("GIT_CONFIG_COUNT") == true;
            if (ScriptedRunner.IsGit(spec, "clone"))
                return credentialed ? server.Redirect(spec) : Fail("remote: Repository not found.\nfatal: Authentication failed");
            // Os arquivos sob demanda do repositório privado também pedem login.
            if (ScriptedRunner.IsGit(spec, "fetch") && spec.Arguments.Contains("--filter=blob:none") && !credentialed)
                return Fail("fatal: Authentication failed for 'https://github.com/acme/projeto.git/'");
            return server.Redirect(spec);
        };
        await PrepareAsync("spock/app-1-primeira", rig: rig);

        var outcome = await PrepareAsync("spock/app-2-release", baseBranch: "release", rig: rig);

        Assert.Equal(PreparationStates.Ready, outcome.State);
        Assert.Equal("so na release", File.ReadAllText(Path.Combine(outcome.Workspace!.WorkingDirectory, "r.txt")).Trim());
        var blobFetches = rig.Runner.Calls.Where(call => ScriptedRunner.IsGit(call, "fetch") && call.Arguments.Contains("--filter=blob:none")).ToList();
        Assert.Equal(2, blobFetches.Count);
        Assert.False(blobFetches[0].Environment!.ContainsKey("GIT_CONFIG_COUNT"));
        Assert.Equal("http.https://github.com/.extraheader", blobFetches[1].Environment!["GIT_CONFIG_KEY_0"]);

        var basic = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("x-access-token:" + Token));
        var everywhere = string.Join('\n', rig.Runner.Calls.SelectMany(call => call.Arguments).Concat(rig.Audit.Entries.Select(entry => entry.Detail)));
        Assert.DoesNotContain(Token, everywhere);
        Assert.DoesNotContain(basic, everywhere);
        Assert.DoesNotContain(Token, File.ReadAllText(CloneRecord(rig)));
        Assert.DoesNotContain(Token, rig.Lab.Run(CloneRoot(rig), "config", "--list"));
    }

    [Fact]
    public async Task Repositorio_privado_sem_login_do_gh_para_com_orientacao_antes_de_criar_a_tarefa()
    {
        using var rig = new RepositoryRig();
        var server = new Server(rig);
        rig.Runner.Intercept = spec =>
        {
            if (ScriptedRunner.IsGit(spec, "fetch") && spec.Arguments.Contains("--filter=blob:none")) return Fail("remote: Repository not found.\nfatal: Authentication failed");
            return server.Redirect(spec);
        };
        await PrepareAsync("spock/app-1-primeira", rig: rig);

        var outcome = await PrepareAsync("spock/app-2-release", baseBranch: "release", rig: rig);

        Assert.Equal(PreparationStates.Blocked, outcome.State);
        Assert.Equal(RepositoryErrorCodes.AccessDenied, outcome.Code);
        Assert.Contains("gh auth login", outcome.Message);
        Assert.Equal(["spock/app-1-primeira"], Branches(rig, CloneRoot(rig)));
    }

    [Fact]
    public async Task Submodulos_e_lfs_seguem_desligados_e_a_resposta_diz_o_que_fazer()
    {
        using var rig = new RepositoryRig();
        var server = new Server(rig, lfsAndSubmodules: true);
        rig.Runner.Intercept = spec => server.Redirect(spec);

        var outcome = await PrepareAsync("spock/app-1-primeira", rig: rig);

        Assert.Equal(PreparationStates.Ready, outcome.State);
        var clone = rig.Runner.Calls.Single(call => ScriptedRunner.IsGit(call, "clone"));
        Assert.Contains("--no-recurse-submodules", clone.Arguments);
        Assert.Equal("1", clone.Environment!["GIT_LFS_SKIP_SMUDGE"]);
        var submodules = Assert.Single(outcome.Steps, step => step.Id == "submodules");
        var lfs = Assert.Single(outcome.Steps, step => step.Id == "lfs");
        Assert.Equal(StepStatuses.Warning, submodules.Status);
        Assert.Contains("não os baixa", submodules.Detail);
        Assert.Contains("baixe-os você mesmo", submodules.Detail);
        Assert.Equal(StepStatuses.Warning, lfs.Status);
        Assert.Contains("só os ponteiros", lfs.Detail);
        Assert.Contains("git lfs pull", lfs.Detail);
        Assert.False(Directory.Exists(Path.Combine(outcome.Workspace!.WorkingDirectory, "x")));
    }
}
