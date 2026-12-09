using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Web;
using Mariliz.Application.Execution;
using Mariliz.Application.Audit;
using Mariliz.Application.Integrations;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// O login com a conta do provedor, do pedido ao término: criar, cancelar, perder a autorização, entrar de novo, desconectar e remover.
public class OAuthConnectionTests
{
    [Fact]
    public async Task Entrar_cria_a_conexao_com_a_conta_o_site_e_os_escopos_concedidos_e_o_token_so_fica_no_cofre()
    {
        using var h = new OAuthHubHarness();

        var connection = await h.SignInAsync();

        Assert.Equal(CredentialSources.OAuth, connection.CredentialSource);
        Assert.Equal(ConnectionStatus.Connected, connection.Status);
        Assert.Equal("Conta Atlassian em acme.atlassian.net", connection.Account);
        Assert.Equal(new Dictionary<string, string> { ["site"] = OAuthHubHarness.Site, ["accessMode"] = "oauth" }, connection.Settings);
        Assert.Equal(["offline_access", "read:jira:agent-interface", "read:me", "search:jira:agent-interface"], connection.Scopes.Order(StringComparer.Ordinal));

        var stored = Assert.Single(h.Vault.Secrets);
        Assert.Equal(connection.Id, stored.Key);
        Assert.True(OAuthSession.TryParse(stored.Value, out var session));
        var disk = h.EverythingOnDisk();
        Assert.DoesNotContain(session.AccessToken, disk);
        Assert.DoesNotContain(session.RefreshToken, disk);
        Assert.DoesNotContain(session.AccessToken, string.Join("\n", h.Audit.Entries.Select(e => e.Detail)));
        Assert.Contains(h.Audit.Entries, e => e.Action == AuditActions.ConnectionCreated && e.Detail.Contains("\"credentialSource\":\"oauth\""));
    }

    [Fact]
    public async Task O_pedido_devolve_so_o_endereco_de_autorizacao_com_PKCE_e_o_retorno_em_127_0_0_1()
    {
        using var h = new OAuthHubHarness();

        var reply = h.Request("connection.oauth.begin", new JsonObject
        {
            ["provider"] = "jira", ["name"] = "Jira pela conta", ["settings"] = new JsonObject { ["site"] = OAuthHubHarness.Site }
        });

        var login = reply["result"]!["login"]!.AsObject();
        var url = new Uri(login["authorizationUrl"]!.GetValue<string>());
        var query = HttpUtility.ParseQueryString(url.Query);
        Assert.Equal("auth.atlassian.com", url.Host);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal("http://127.0.0.1:53682/callback", query["redirect_uri"]);
        Assert.Equal("https://mcp.atlassian.com/v2/mcp", query["resource"]);
        Assert.StartsWith("login-", login["loginId"]!.GetValue<string>());
        var text = reply.ToJsonString();
        Assert.DoesNotContain("SEGREDO-QUE-NAO-PODE-APARECER", text);
        Assert.DoesNotContain("code_verifier", text);

        h.Request("connection.oauth.cancel", new JsonObject { ["loginId"] = login["loginId"]!.GetValue<string>() });
        await h.CompletedAsync(login["loginId"]!.GetValue<string>());
    }

    [Fact]
    public async Task O_teste_da_conexao_usa_o_token_de_acesso_como_Bearer_e_sem_pedir_credencial()
    {
        using var h = new OAuthHubHarness();
        var connection = await h.SignInAsync();
        h.Mcp.Requests.Clear();

        var tested = await h.Hub.Connections.TestAsync(connection.Id, CancellationToken.None);

        Assert.Equal(ConnectionStatus.Connected, tested.Status);
        Assert.All(h.Mcp.Requests, request => Assert.StartsWith("Bearer access-", request.Headers!["Authorization"]));
    }

    [Fact]
    public async Task Cancelar_solta_a_porta_nao_cria_conexao_e_avisa_o_cancelamento()
    {
        using var h = new OAuthHubHarness();
        var start = await h.BeginAsync();

        Assert.True(h.Hub.OAuth!.Cancel(start.LoginId));
        var done = await h.CompletedAsync(start.LoginId);

        Assert.Equal(OAuthConnectionService.Cancelled, done["status"]!.GetValue<string>());
        Assert.Empty(h.Hub.Connections.List());
        Assert.Empty(h.Vault.Secrets);
        Assert.True(h.Callback.Listeners[0].Disposed);
        Assert.False(h.Hub.OAuth.Cancel(start.LoginId));
    }

    [Fact]
    public async Task Passado_o_prazo_o_login_falha_com_o_codigo_de_prazo_e_nada_e_gravado()
    {
        using var h = new OAuthHubHarness(TimeSpan.FromMilliseconds(80));
        var start = await h.BeginAsync();

        var done = await h.CompletedAsync(start.LoginId);

        Assert.Equal(OAuthConnectionService.Failed, done["status"]!.GetValue<string>());
        Assert.Equal("INTEGRATION_OAUTH_TIMEOUT", done["error"]!.GetValue<string>());
        Assert.Empty(h.Hub.Connections.List());
        Assert.True(h.Callback.Listeners[0].Disposed);
    }

    [Fact]
    public async Task Recusar_no_navegador_falha_com_o_codigo_de_recusa()
    {
        using var h = new OAuthHubHarness();
        var start = await h.BeginAsync();

        h.Callback.Listeners[0].Return(new Dictionary<string, string> { ["error"] = "access_denied" });
        var done = await h.CompletedAsync(start.LoginId);

        Assert.Equal("INTEGRATION_OAUTH_DENIED", done["error"]!.GetValue<string>());
        Assert.Empty(h.Hub.Connections.List());
    }

    [Fact]
    public async Task Um_segundo_login_cancela_o_primeiro_e_so_um_fica_pendente()
    {
        using var h = new OAuthHubHarness();
        var first = await h.BeginAsync("Primeira");
        var second = await h.BeginAsync("Segunda");

        var cancelled = await h.CompletedAsync(first.LoginId);
        Assert.Equal(OAuthConnectionService.Cancelled, cancelled["status"]!.GetValue<string>());

        h.Approve(second);
        var done = await h.CompletedAsync(second.LoginId);
        Assert.Equal(OAuthConnectionService.Connected, done["status"]!.GetValue<string>());
        Assert.Equal("Segunda", Assert.Single(h.Hub.Connections.List()).Name);
    }

    [Fact]
    public async Task Se_o_provedor_aceita_o_login_mas_a_conferencia_falha_a_autorizacao_nao_fica_pela_metade()
    {
        using var h = new OAuthHubHarness();
        h.Mcp.FailWith = 401;
        var start = await h.BeginAsync();

        h.Approve(start);
        var done = await h.CompletedAsync(start.LoginId);

        Assert.Equal(OAuthConnectionService.Failed, done["status"]!.GetValue<string>());
        Assert.Empty(h.Hub.Connections.List());
        Assert.Empty(h.Vault.Secrets);
        Assert.Equal(1, h.Auth.RevokeCalls);
    }

    [Fact]
    public async Task Sem_cofre_protegido_o_login_nem_comeca()
    {
        using var h = new OAuthHubHarness();
        h.Vault.Available = false;

        var refused = await Assert.ThrowsAsync<EngineException>(() => h.BeginAsync());

        Assert.Equal("CREDENTIAL_VAULT_UNAVAILABLE", refused.Code);
        Assert.Empty(h.Callback.Listeners);
    }

    [Fact]
    public async Task Provedor_sem_login_pela_conta_recusa_e_o_site_invalido_tambem()
    {
        using var h = new OAuthHubHarness();

        var github = await Assert.ThrowsAsync<EngineException>(() =>
            h.Hub.OAuth!.BeginAsync(IntegrationProviders.GitHub, "GitHub", new Dictionary<string, string>(), null, CancellationToken.None));
        var site = await Assert.ThrowsAsync<EngineException>(() =>
            h.Hub.OAuth!.BeginAsync(IntegrationProviders.Jira, "Jira", new Dictionary<string, string> { ["site"] = "https://evil.example" }, null, CancellationToken.None));

        Assert.Equal("INTEGRATION_OAUTH_UNSUPPORTED", github.Code);
        Assert.Equal("INTEGRATION_SETTINGS_INVALID", site.Code);
        Assert.Empty(h.Callback.Listeners);
    }

    [Fact]
    public async Task Nao_ha_credencial_a_trocar_numa_conexao_pela_conta()
    {
        using var h = new OAuthHubHarness();
        var connection = await h.SignInAsync();

        var refused = await Assert.ThrowsAsync<EngineException>(() => h.Hub.Connections.RotateAsync(connection.Id, "um-token-qualquer", CancellationToken.None));

        Assert.Equal("INTEGRATION_OAUTH_NO_SECRET", refused.Code);
    }

    [Fact]
    public async Task Entrar_de_novo_mantem_o_registro_os_vinculos_e_troca_so_a_autorizacao()
    {
        using var h = new OAuthHubHarness();
        var connection = await h.SignInAsync();
        var integration = await h.Hub.Projects.LinkAsync(h.ProjectId, connection.Id, "APP", [DataKinds.Issues], CancellationToken.None);
        var before = h.Vault.Secrets[connection.Id];

        // A autorização some do provedor: a renovação é recusada e só entrar de novo resolve.
        h.Clock.UtcNow += TimeSpan.FromHours(9);
        h.Auth.TokenStatus = 400;
        var lost = await h.Hub.Connections.TestAsync(connection.Id, CancellationToken.None);
        Assert.Equal(ConnectionStatus.Error, lost.Status);
        Assert.Equal(IntegrationErrors.ReauthRequiredCode, lost.LastError!.Code);

        h.Auth.TokenStatus = 200;
        var start = await h.BeginAsync(connectionId: connection.Id);
        h.Approve(start);
        var done = await h.CompletedAsync(start.LoginId);

        Assert.Equal(connection.Id, done["connectionId"]!.GetValue<string>());
        var again = h.Hub.Connections.Require(connection.Id);
        Assert.Equal(ConnectionStatus.Connected, again.Status);
        Assert.Null(again.LastError);
        Assert.Equal(connection.Name, again.Name);
        Assert.Equal(integration.Id, Assert.Single(h.Hub.Projects.List(h.ProjectId)).Id);
        Assert.NotEqual(before, h.Vault.Secrets[connection.Id]);
        Assert.Single(h.Hub.Connections.List());
        Assert.Contains(h.Audit.Entries, e => e.Action == AuditActions.ConnectionCredentialUpdated);
    }

    [Fact]
    public async Task Entrar_de_novo_numa_conexao_que_nao_existe_recusa_sem_abrir_a_porta()
    {
        using var h = new OAuthHubHarness();

        var missing = await Assert.ThrowsAsync<EngineException>(() => h.BeginAsync(connectionId: "conn-naoexiste01"));

        Assert.Equal("CONNECTION_NOT_FOUND", missing.Code);
        Assert.Empty(h.Callback.Listeners);
    }

    [Fact]
    public async Task Desconectar_revoga_no_provedor_apaga_o_cofre_e_mantem_registro_e_vinculos()
    {
        using var h = new OAuthHubHarness();
        var connection = await h.SignInAsync();
        await h.Hub.Projects.LinkAsync(h.ProjectId, connection.Id, "APP", [DataKinds.Issues], CancellationToken.None);

        var disconnected = await h.Hub.Connections.DisconnectAsync(connection.Id, CancellationToken.None);

        Assert.Equal(ConnectionStatus.Disconnected, disconnected.Status);
        Assert.Equal(1, h.Auth.RevokeCalls);
        Assert.Empty(h.Vault.Secrets);
        Assert.Single(h.Hub.Projects.List(h.ProjectId));
        Assert.Contains(h.Audit.Entries, e => e.Action == AuditActions.ConnectionDisconnected && e.Detail.Contains("\"revoked\":true"));
        var refused = await Assert.ThrowsAsync<EngineException>(() => h.Hub.Connections.TestAsync(connection.Id, CancellationToken.None));
        Assert.Equal("CONNECTION_DISCONNECTED", refused.Code);
    }

    [Fact]
    public async Task Desconectar_com_o_provedor_fora_do_ar_apaga_do_computador_do_mesmo_jeito()
    {
        using var h = new OAuthHubHarness();
        var connection = await h.SignInAsync();
        h.Auth.Unreachable = true;

        var disconnected = await h.Hub.Connections.DisconnectAsync(connection.Id, CancellationToken.None);

        Assert.Equal(ConnectionStatus.Disconnected, disconnected.Status);
        Assert.Empty(h.Vault.Secrets);
        Assert.Contains(h.Audit.Entries, e => e.Action == AuditActions.ConnectionDisconnected && e.Detail.Contains("\"revoked\":false"));
    }

    [Fact]
    public async Task Remover_revoga_e_apaga_mas_so_depois_de_conferir_que_nenhum_projeto_usa()
    {
        using var h = new OAuthHubHarness();
        var connection = await h.SignInAsync();
        var integration = await h.Hub.Projects.LinkAsync(h.ProjectId, connection.Id, "APP", [DataKinds.Issues], CancellationToken.None);

        var inUse = await Assert.ThrowsAsync<EngineException>(() => h.Hub.Connections.RemoveAsync(connection.Id, CancellationToken.None));
        Assert.Equal("CONNECTION_IN_USE", inUse.Code);
        Assert.Equal(0, h.Auth.RevokeCalls);
        Assert.Single(h.Vault.Secrets);

        h.Hub.Projects.Unlink(h.ProjectId, integration.Id);
        await h.Hub.Connections.RemoveAsync(connection.Id, CancellationToken.None);

        Assert.Equal(1, h.Auth.RevokeCalls);
        Assert.Empty(h.Vault.Secrets);
        Assert.Empty(h.Hub.Connections.List());
    }

    [Fact]
    public async Task A_renovacao_silenciosa_e_a_perda_da_autorizacao_ficam_na_trilha_sem_token()
    {
        using var h = new OAuthHubHarness();
        var connection = await h.SignInAsync();
        var integration = await h.Hub.Projects.LinkAsync(h.ProjectId, connection.Id, "APP", [DataKinds.Issues], CancellationToken.None);

        h.Clock.UtcNow += TimeSpan.FromHours(9);
        await h.Hub.Connections.TestAsync(connection.Id, CancellationToken.None);
        Assert.Single(h.Audit.Entries, e => e.Action == AuditActions.ConnectionOAuthRenewed);

        h.Clock.UtcNow += TimeSpan.FromHours(9);
        h.Auth.TokenStatus = 400;
        await h.Hub.Sync.RunToEndAsync(h.ProjectId, integration.Id, CancellationToken.None);
        await h.Hub.Sync.RunToEndAsync(h.ProjectId, integration.Id, CancellationToken.None);

        // Só a primeira falha marca a perda: a segunda encontra a conexão já com erro.
        Assert.Single(h.Audit.Entries, e => e.Action == AuditActions.ConnectionAuthLost);
        Assert.Equal(ConnectionStatus.Error, h.Hub.Connections.Require(connection.Id).Status);
        Assert.DoesNotContain("access-", string.Join("\n", h.Audit.Entries.Select(e => e.Detail)));
        Assert.DoesNotContain("refresh-", string.Join("\n", h.Audit.Entries.Select(e => e.Detail)));
    }

    [Fact]
    public async Task A_conexao_pela_conta_sincroniza_pelo_servidor_MCP_com_o_Bearer_da_sessao()
    {
        using var h = new OAuthHubHarness();
        h.Mcp.Issues.Add(FakeAtlassianMcp.Issue("APP-1", "Em andamento", "indeterminate", "2026-11-05T10:00:00.000-0300"));
        var connection = await h.SignInAsync();
        var integration = await h.Hub.Projects.LinkAsync(h.ProjectId, connection.Id, "APP", [DataKinds.Issues], CancellationToken.None);

        var sync = await h.Hub.Sync.RunToEndAsync(h.ProjectId, integration.Id, CancellationToken.None);

        Assert.Equal(1, sync.Fetched);
        Assert.Null(sync.Error);
        Assert.Equal(ConnectionStatus.Connected, h.Hub.Connections.Require(connection.Id).Status);
    }

    [Fact]
    public async Task O_catalogo_do_Jira_oferece_o_login_pela_conta_com_o_aviso_do_prazo_e_o_do_GitHub_nao()
    {
        using var h = new OAuthHubHarness();

        var connectors = h.Request("integration.catalog", new JsonObject())["result"]!["connectors"]!.AsArray();

        var jira = connectors.Single(c => c!["provider"]!.GetValue<string>() == "jira")!["oauth"]!.AsObject();
        Assert.Contains(jira["limits"]!.AsArray(), limit => limit!.GetValue<string>().Contains("prazo", StringComparison.Ordinal));
        Assert.Equal(["site"], jira["settings"]!.AsArray().Select(f => f!["name"]!.GetValue<string>()));
        Assert.Contains("offline_access", jira["scopes"]!.AsArray().Select(s => s!.GetValue<string>()));
        Assert.Null(connectors.Single(c => c!["provider"]!.GetValue<string>() == "github")!["oauth"]);
    }

    private static readonly bool Update = Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1";

    // A interface confere os mesmos arquivos com o Zod. Para regenerar depois de uma mudança deliberada: MARILIZ_UPDATE_GOLDEN=1.
    [Fact]
    public async Task Respostas_e_avisos_do_login_conferem_com_as_fixtures_do_contrato()
    {
        using var h = new OAuthHubHarness();
        var begun = h.Request("connection.oauth.begin", new JsonObject
        {
            ["provider"] = "jira", ["name"] = "Jira pela conta", ["settings"] = new JsonObject { ["site"] = OAuthHubHarness.Site }
        })["result"]!.AsObject();
        var loginId = begun["login"]!["loginId"]!.GetValue<string>();
        h.Approve(new OAuthLoginStart(loginId, begun["login"]!["authorizationUrl"]!.GetValue<string>(), h.Clock.UtcNow));
        var completed = await h.CompletedAsync(loginId);
        var connectionId = completed["connectionId"]!.GetValue<string>();
        var connection = h.Request("connection.test", new JsonObject { ["connectionId"] = connectionId })["result"]!.AsObject();

        using var timedOut = new OAuthHubHarness(TimeSpan.FromMilliseconds(50));
        var second = await timedOut.BeginAsync();
        var failed = await timedOut.CompletedAsync(second.LoginId);

        string Fixed(JsonNode node) => Regex.Replace(Regex.Replace(Regex.Replace(Regex.Replace(
            node.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }),
            "login-[0-9a-f]{12}", "login-0123456789ab"), "conn-[0-9a-f]{12}", "conn-000000000003"),
            "state=[^&\"]+", "state=state-1"), "code_challenge=[^&\"]+", "code_challenge=challenge-1");

        var scenarios = new Dictionary<string, JsonNode>
        {
            ["oauth-login"] = begun,
            ["oauth-connection"] = connection,
            ["oauth-completed"] = new JsonObject { ["type"] = OAuthConnectionService.CompletedEvent, ["runId"] = loginId, ["data"] = completed },
            ["oauth-completed-timeout"] = new JsonObject { ["type"] = OAuthConnectionService.CompletedEvent, ["runId"] = second.LoginId, ["data"] = failed }
        };

        foreach (var (name, result) in scenarios)
        {
            var actual = Fixed(result).Replace("\r\n", "\n");
            // O prazo e o horário saem do relógio de teste: o que se confere é o formato.
            actual = Regex.Replace(actual, "\"expiresAt\": \"[^\"]+\"", "\"expiresAt\": \"2026-11-10T12:05:00+00:00\"");
            var path = ContractFiles.Path_("fixtures", "integrations", name + ".json");
            if (Update || !File.Exists(path))
            {
                File.WriteAllText(path, actual + "\n");
                continue;
            }
            Assert.True(actual == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
                $"{name}: a resposta mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1 e ajuste o Zod da interface.");
        }
    }
}
