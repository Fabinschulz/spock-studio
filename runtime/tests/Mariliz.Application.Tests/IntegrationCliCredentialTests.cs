using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// O login do gh como segunda forma de conectar o GitHub: o Spock pede o token ao gh a cada uso e nunca o grava.
public class IntegrationCliCredentialTests
{
    private static JsonObject CliCreate(string provider = "github") => new()
    {
        ["provider"] = provider, ["name"] = "GitHub pelo gh", ["credentialSource"] = "cli"
    };

    [Fact]
    public void Conexao_pelo_gh_e_criada_sem_credencial_e_sem_gravar_o_token()
    {
        using var h = new IntegrationHarness();

        var created = h.Request("connection.create", CliCreate());

        var connection = created["result"]!["connection"]!;
        Assert.Equal("cli", connection["credentialSource"]!.GetValue<string>());
        Assert.Equal("octo", connection["account"]!.GetValue<string>());
        Assert.Equal("connected", connection["status"]!.GetValue<string>());
        Assert.Empty(h.Vault.Secrets);
        Assert.DoesNotContain(FakeGitHub.Token, created.ToJsonString());
        Assert.DoesNotContain(FakeGitHub.Token, h.Request("connection.list", new JsonObject()).ToJsonString());
        Assert.DoesNotContain(FakeGitHub.Token, h.EverythingOnDisk());
        Assert.DoesNotContain(h.Audit.Entries, e => e.Detail.Contains(FakeGitHub.Token));
        Assert.Contains(h.Audit.Entries, e => e.Action == "connection.created" && e.Detail.Contains("\"credentialSource\":\"cli\""));
    }

    [Fact]
    public void Conexao_pelo_gh_nao_precisa_do_cofre()
    {
        using var h = new IntegrationHarness();
        h.Vault.Available = false;

        var created = h.Request("connection.create", CliCreate());

        Assert.Equal("connected", created["result"]!["connection"]!["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task O_token_e_lido_do_gh_a_cada_uso_e_vai_no_cabecalho_da_chamada()
    {
        using var h = new IntegrationHarness();
        await h.Hub.Connections.CreateFromCliAsync(IntegrationProviders.GitHub, "GitHub pelo gh", CancellationToken.None);
        var afterCreate = h.Cli.Reads;

        var connection = h.Hub.Connections.List().Single();
        await h.Hub.Connections.TestAsync(connection.Id, CancellationToken.None);
        var integration = await h.Hub.Projects.LinkAsync(h.ProjectId, connection.Id, FakeGitHub.Repository, [DataKinds.Issues], CancellationToken.None);
        var sync = await h.SyncAsync(integration);

        Assert.Equal(SyncStatus.Succeeded, sync.Status);
        Assert.True(h.Cli.Reads >= afterCreate + 3, "cada uso lê o login de novo");
        Assert.All(h.Transport.Requests, request => Assert.Equal("Bearer " + FakeGitHub.Token, request.Headers["Authorization"]));
        Assert.Empty(h.Vault.Secrets);
    }

    [Theory]
    [InlineData("INTEGRATION_CLI_NOT_INSTALLED")]
    [InlineData("INTEGRATION_CLI_NOT_SIGNED_IN")]
    [InlineData("INTEGRATION_CLI_FAILED")]
    public void Sem_o_gh_utilizavel_a_conexao_nao_e_criada_e_o_motivo_vai_a_pessoa(string code)
    {
        using var h = new IntegrationHarness();
        h.Cli.Failure = new EngineException(code, "motivo");

        var refused = h.Request("connection.create", CliCreate());

        Assert.Equal(code, refused["error"]!["code"]!.GetValue<string>());
        Assert.Empty(h.Hub.Connections.List());
        Assert.Empty(h.Transport.Requests);
    }

    [Fact]
    public async Task Token_do_gh_recusado_pelo_provedor_nao_deixa_rastro()
    {
        using var h = new IntegrationHarness();
        h.Cli.Token = "gho_token-vencido-0000";

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            h.Hub.Connections.CreateFromCliAsync(IntegrationProviders.GitHub, "GitHub pelo gh", CancellationToken.None));

        Assert.Equal("INTEGRATION_AUTH_FAILED", error.Code);
        Assert.DoesNotContain("gho_token-vencido-0000", error.Message);
        Assert.Empty(h.Hub.Connections.List());
    }

    [Fact]
    public async Task Gh_deslogado_depois_marca_a_conexao_com_erro_e_reconectar_le_o_login_de_novo()
    {
        using var h = new IntegrationHarness();
        var connection = await h.Hub.Connections.CreateFromCliAsync(IntegrationProviders.GitHub, "GitHub pelo gh", CancellationToken.None);

        h.Cli.Failure = IntegrationErrors.CliNotSignedIn();
        var tested = await h.Hub.Connections.TestAsync(connection.Id, CancellationToken.None);
        Assert.Equal(ConnectionStatus.Error, tested.Status);
        Assert.Equal(IntegrationErrors.CliNotSignedInCode, tested.LastError!.Code);

        h.Cli.Failure = null;
        var reconnected = await h.Hub.Connections.RotateAsync(connection.Id, "", CancellationToken.None);
        Assert.Equal(ConnectionStatus.Connected, reconnected.Status);
        Assert.Null(reconnected.LastError);
        Assert.Equal(CredentialSources.Cli, reconnected.CredentialSource);
    }

    [Fact]
    public async Task Desconectar_uma_conexao_pelo_gh_nao_mexe_no_cofre_e_reconectar_a_reabre()
    {
        using var h = new IntegrationHarness();
        var other = await h.ConnectGitHubAsync("GitHub com token");
        var connection = await h.Hub.Connections.CreateFromCliAsync(IntegrationProviders.GitHub, "GitHub pelo gh", CancellationToken.None);

        var disconnected = await h.Hub.Connections.DisconnectAsync(connection.Id, CancellationToken.None);

        Assert.Equal(ConnectionStatus.Disconnected, disconnected.Status);
        Assert.Equal(FakeGitHub.Token, h.Vault.Secrets[other.Id]);
        var refused = await Assert.ThrowsAsync<EngineException>(() => h.Hub.Connections.TestAsync(connection.Id, CancellationToken.None));
        Assert.Equal("CONNECTION_DISCONNECTED", refused.Code);

        var back = await h.Hub.Connections.RotateAsync(connection.Id, "", CancellationToken.None);
        Assert.Equal(ConnectionStatus.Connected, back.Status);

        h.Hub.Connections.Remove(connection.Id);
        Assert.Equal(FakeGitHub.Token, h.Vault.Secrets[other.Id]);
    }

    [Fact]
    public async Task Trocar_a_credencial_de_uma_conexao_com_token_continua_exigindo_o_token()
    {
        using var h = new IntegrationHarness();
        var connection = await h.ConnectGitHubAsync();

        var error = await Assert.ThrowsAsync<EngineException>(() => h.Hub.Connections.RotateAsync(connection.Id, "", CancellationToken.None));

        Assert.Equal("INTEGRATION_SECRET_REJECTED", error.Code);
    }

    [Fact]
    public void Provedor_sem_login_de_ferramenta_recusa_o_pedido_pelo_gh()
    {
        using var h = new IntegrationHarness();

        var refused = h.Request("connection.create", CliCreate("jira"));

        Assert.Equal("INTEGRATION_CLI_UNSUPPORTED", refused["error"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public void Origem_de_credencial_desconhecida_e_recusada_no_protocolo()
    {
        using var h = new IntegrationHarness();
        var request = CliCreate();
        request["credentialSource"] = "senha";

        var refused = h.Request("connection.create", request);

        Assert.NotNull(refused["error"]);
        Assert.Empty(h.Hub.Connections.List());
    }

    [Fact]
    public void Catalogo_diz_que_so_o_github_oferece_o_login_do_gh()
    {
        using var h = new IntegrationHarness();

        var connectors = h.Request("integration.catalog", new JsonObject())["result"]!["connectors"]!.AsArray();

        Assert.NotNull(connectors.Single(c => c!["provider"]!.GetValue<string>() == "github")!["cli"]!["label"]);
        Assert.Null(connectors.Single(c => c!["provider"]!.GetValue<string>() == "jira")!["cli"]);
    }

    [Fact]
    public void Conexao_gravada_antes_do_campo_vale_como_token()
    {
        const string Old = """
            {"id":"conn-abc","provider":"github","name":"GitHub","account":"octo","status":"connected","scopes":[],"settings":{},
             "connectedAt":"2026-11-10T12:00:00+00:00","checkedAt":"2026-11-10T12:00:00+00:00","lastSyncAt":null,"lastError":null,
             "connectorVersion":"1.0.0"}
            """;

        var connection = JsonSerializer.Deserialize<IntegrationConnection>(Old, IntegrationJson.Options)!;

        Assert.Equal(CredentialSources.Token, connection.CredentialSource);
    }

    [Fact]
    public async Task Leitor_pede_o_token_ao_gh_sem_shell_e_tira_a_quebra_de_linha()
    {
        var runner = new FakeRunner(_ => new ProcessResult(0, FakeGitHub.Token + Environment.NewLine, "", false, false));

        var token = await new CliCredentialReader(runner).ReadAsync(IntegrationProviders.GitHub, CancellationToken.None);

        Assert.Equal(FakeGitHub.Token, token);
        var spec = Assert.Single(runner.Specs);
        Assert.Equal("gh", spec.Executable);
        Assert.Equal(["auth", "token", "--hostname", "github.com"], spec.Arguments);
        Assert.Null(spec.StandardInput);
    }

    [Theory]
    [InlineData(-1, "", false, true, "INTEGRATION_CLI_NOT_INSTALLED")]
    [InlineData(1, "", false, false, "INTEGRATION_CLI_NOT_SIGNED_IN")]
    [InlineData(0, "", false, false, "INTEGRATION_CLI_NOT_SIGNED_IN")]
    [InlineData(-1, "", true, false, "INTEGRATION_CLI_FAILED")]
    [InlineData(0, "dois tokens\nem linhas", false, false, "INTEGRATION_CLI_FAILED")]
    [InlineData(0, "curto", false, false, "INTEGRATION_CLI_FAILED")]
    public async Task Leitor_traduz_cada_falha_do_gh_sem_citar_o_que_ele_escreveu(
        int exitCode, string output, bool timedOut, bool notFound, string code)
    {
        var runner = new FakeRunner(_ => new ProcessResult(exitCode, output, "gh: segredo-do-ambiente", timedOut, notFound));

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            new CliCredentialReader(runner).ReadAsync(IntegrationProviders.GitHub, CancellationToken.None));

        Assert.Equal(code, error.Code);
        Assert.DoesNotContain("segredo-do-ambiente", error.Message);
    }

    [Fact]
    public async Task Leitor_so_atende_o_github()
    {
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            new CliCredentialReader(new FakeRunner(_ => new ProcessResult(0, FakeGitHub.Token, "", false, false)))
                .ReadAsync(IntegrationProviders.Jira, CancellationToken.None));

        Assert.Equal("INTEGRATION_CLI_UNSUPPORTED", error.Code);
    }

    private sealed class FakeRunner(Func<ProcessSpec, ProcessResult> reply) : IProcessRunner
    {
        public List<ProcessSpec> Specs { get; } = [];

        public Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken ct)
        {
            Specs.Add(spec);
            return Task.FromResult(reply(spec));
        }
    }
}
