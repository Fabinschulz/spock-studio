using System.Text;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Repositories;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// RW-14: de onde vem a credencial do git no GitHub. A conexão feita em Serviços vale antes do login do gh, e se o servidor negar com uma
// delas o Spock tenta a outra. O servidor é um bare local e a "negação" é simulada no executor: isto prova qual credencial o Spock manda e
// em que ordem, e que nenhum token aparece em argumento, arquivo ou registro; não prova o que o GitHub real responde.
public sealed class ManagedCloneCredentialTests : IDisposable
{
    private const string Url = "https://github.com/acme/projeto.git";
    private const string ConnectionToken = "ghp_TokenDaConexao0123456789";
    private const string CliToken = "ghp_TokenDoGh9876543210";
    private readonly FakeAccessSource _access = new((ConnectionToken, "connection"), (CliToken, "cli"));
    private readonly RepositoryRig _rig;
    private readonly string _bare;
    private readonly List<string?> _tokensSent = [];

    public ManagedCloneCredentialTests()
    {
        _rig = new RepositoryRig(access: _access);
        var seed = Path.Combine(_rig.Lab.Folder, "semente");
        Directory.CreateDirectory(seed);
        _bare = _rig.Lab.InitWithOrigin(seed, "develop", "master");
    }

    public void Dispose() => _rig.Dispose();

    private static ProcessResult Fail(string stderr) => new(128, "", stderr, false, false);

    private static string? TokenOf(ProcessSpec spec)
    {
        if (spec.Environment is null || !spec.Environment.TryGetValue("GIT_CONFIG_VALUE_0", out var header)) return null;
        var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(header["AUTHORIZATION: basic ".Length..]));
        return decoded["x-access-token:".Length..];
    }

    // Só os tokens em `accepted` abrem o repositório; os outros recebem 403, como um token revogado ou sem permissão.
    private void Serve(params string[] accepted) => _rig.Runner.Intercept = spec =>
    {
        if (!ScriptedRunner.IsGit(spec, "clone")) return null;
        var token = TokenOf(spec);
        _tokensSent.Add(token);
        if (token is null) return Fail("remote: Repository not found.\nfatal: Authentication failed");
        if (!accepted.Contains(token)) return Fail("fatal: unable to access 'https://github.com/acme/projeto.git/': The requested URL returned error: 403");
        var arguments = spec.Arguments.Select(argument => argument == Url ? _bare : argument).ToList();
        var result = new SystemProcessRunner().RunAsync(spec with { Arguments = arguments }, CancellationToken.None).GetAwaiter().GetResult();
        if (result.ExitCode == 0) _rig.Lab.Run(spec.Arguments[^1], "remote", "set-url", "origin", Url);
        return result;
    };

    private Task<PreparationOutcome> PrepareAsync() =>
        _rig.PrepareAsync("spock/app-1-tarefa", fetch: false, target: new RepositoryRequest(null, Url, null));

    private string Everywhere() => string.Join('\n',
        _rig.Runner.Calls.SelectMany(call => call.Arguments).Concat(_rig.Audit.Entries.Select(entry => entry.Detail)));

    [Fact]
    public async Task A_conexao_do_servicos_vale_antes_do_login_do_gh()
    {
        Serve(ConnectionToken, CliToken);

        var outcome = await PrepareAsync();

        Assert.Equal(PreparationStates.Ready, outcome.State);
        // Primeiro sem credencial, depois a conexão: o login do gh nem chega a ser tentado.
        Assert.Equal([null, ConnectionToken], _tokensSent);
        Assert.Contains(_rig.Audit.Entries, entry => entry.Action == "repository.cloned" && entry.Detail!.Contains("\"credentialSource\":\"connection\""));
    }

    [Fact]
    public async Task Token_da_conexao_recusado_cai_no_login_do_gh()
    {
        Serve(CliToken);

        var outcome = await PrepareAsync();

        Assert.Equal(PreparationStates.Ready, outcome.State);
        Assert.Equal([null, ConnectionToken, CliToken], _tokensSent);
        Assert.Contains(_rig.Audit.Entries, entry => entry.Action == "repository.cloned" && entry.Detail!.Contains("\"credentialSource\":\"cli\""));
        // Nem o token que falhou nem o que funcionou saem do ambiente do processo.
        var everywhere = Everywhere();
        foreach (var token in new[] { ConnectionToken, CliToken })
        {
            Assert.DoesNotContain(token, everywhere);
            Assert.DoesNotContain(Convert.ToBase64String(Encoding.UTF8.GetBytes("x-access-token:" + token)), everywhere);
        }

        var clone = Directory.EnumerateDirectories(Path.Combine(_rig.Project.DataDir, ManagedCloneService.Folder)).Single();
        Assert.DoesNotContain(ConnectionToken, File.ReadAllText(Path.Combine(clone, "clone.json")));
        Assert.DoesNotContain(CliToken, File.ReadAllText(Path.Combine(clone, "clone.json")));
        Assert.DoesNotContain(CliToken, _rig.Lab.Run(Path.Combine(clone, ManagedCloneService.RepositoryFolder), "config", "--list"));
    }

    [Fact]
    public async Task Todas_as_credenciais_recusadas_orientam_a_conectar_e_nao_deixam_nada()
    {
        Serve();

        var outcome = await PrepareAsync();

        Assert.Equal(PreparationStates.Blocked, outcome.State);
        Assert.Equal(RepositoryErrorCodes.AccessDenied, outcome.Code);
        Assert.Contains("Serviços", outcome.Message);
        Assert.Contains("gh auth login", outcome.Message);
        Assert.Equal([null, ConnectionToken, CliToken], _tokensSent);
        var folder = Path.Combine(_rig.Project.DataDir, ManagedCloneService.Folder);
        Assert.Empty(Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories).Where(path => Path.GetFileName(path).StartsWith("repo", StringComparison.Ordinal)));
        Assert.Empty(_rig.Workspace.Projects());
    }

    [Fact]
    public async Task Falha_de_rede_com_a_primeira_credencial_nao_troca_de_credencial()
    {
        _rig.Runner.Intercept = spec =>
        {
            if (!ScriptedRunner.IsGit(spec, "clone")) return null;
            var token = TokenOf(spec);
            _tokensSent.Add(token);
            return token is null
                ? Fail("fatal: Authentication failed")
                : Fail("fatal: unable to access 'https://github.com/acme/projeto.git/': Could not resolve host: github.com");
        };

        var outcome = await PrepareAsync();

        Assert.Equal(RepositoryErrorCodes.Unreachable, outcome.Code);
        Assert.Equal([null, ConnectionToken], _tokensSent);
    }

    [Fact]
    public async Task Repositorio_publico_nem_le_as_credenciais()
    {
        _rig.Runner.Intercept = spec =>
        {
            if (!ScriptedRunner.IsGit(spec, "clone")) return null;
            var arguments = spec.Arguments.Select(argument => argument == Url ? _bare : argument).ToList();
            var result = new SystemProcessRunner().RunAsync(spec with { Arguments = arguments }, CancellationToken.None).GetAwaiter().GetResult();
            if (result.ExitCode == 0) _rig.Lab.Run(spec.Arguments[^1], "remote", "set-url", "origin", Url);
            return result;
        };

        var outcome = await PrepareAsync();

        Assert.Equal(PreparationStates.Ready, outcome.State);
        Assert.Equal(0, _access.Reads);
        Assert.Contains(_rig.Audit.Entries, entry => entry.Action == "repository.cloned" && entry.Detail!.Contains("\"authenticated\":false"));
    }

    [Fact]
    public async Task A_credencial_so_vale_para_o_github_com()
    {
        var auth = new GitHubGitAuth(_access);

        Assert.Empty(await auth.CandidatesAsync("gitlab.com", CancellationToken.None));
        Assert.Empty(await auth.CandidatesAsync("github.com.malicioso.example", CancellationToken.None));
        Assert.Equal(0, _access.Reads);
        Assert.Equal(["connection", "cli"], (await auth.CandidatesAsync("GitHub.com", CancellationToken.None)).Select(item => item.Source));
    }

    [Fact]
    public async Task Falha_que_nao_e_de_acesso_nao_gasta_credencial()
    {
        var auth = new GitHubGitAuth(_access);
        var attempts = 0;

        var result = await auth.RetryDeniedAsync("github.com", Fail("fatal: algo que o git nunca disse antes"),
            _ => { attempts++; return Task.FromResult(Fail("x")); }, CancellationToken.None);

        Assert.Equal(0, attempts);
        Assert.Equal(0, _access.Reads);
        Assert.Null(result.Source);
    }

    // ----- de onde as credenciais saem -----

    [Fact]
    public async Task A_fonte_lista_conexao_e_gh_na_ordem_e_sem_repetir_o_mesmo_token()
    {
        using var harness = new IntegrationHarness();
        await harness.ConnectGitHubAsync();
        var source = new GitHubAccessSource(harness.Hub.Connections, harness.Cli);

        harness.Cli.Token = FakeGitHub.Token;
        var same = await source.AcquireAllAsync(CancellationToken.None);
        harness.Cli.Token = "ghp_outro-token-do-gh-0002";
        var different = await source.AcquireAllAsync(CancellationToken.None);
        harness.Cli.Failure = IntegrationErrors.CliNotSignedIn();
        var withoutCli = await source.AcquireAllAsync(CancellationToken.None);

        Assert.Equal(["connection"], same.Select(item => item.Source));
        Assert.Equal(["connection", "cli"], different.Select(item => item.Source));
        Assert.Equal(["connection"], withoutCli.Select(item => item.Source));
    }

    [Fact]
    public async Task Sem_conexao_so_o_gh_e_sem_nenhum_dos_dois_nada()
    {
        using var harness = new IntegrationHarness();
        var source = new GitHubAccessSource(harness.Hub.Connections, harness.Cli);

        Assert.Equal(["cli"], (await source.AcquireAllAsync(CancellationToken.None)).Select(item => item.Source));

        harness.Cli.Failure = IntegrationErrors.CliNotSignedIn();
        Assert.Empty(await source.AcquireAllAsync(CancellationToken.None));
    }
}
