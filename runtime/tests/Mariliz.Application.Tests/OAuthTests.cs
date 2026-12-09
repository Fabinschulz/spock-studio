using System.Text.Json.Nodes;
using System.Web;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

public class OAuthPkceAndSessionTests
{
    // Vetor de exemplo do RFC 7636, apêndice B.
    [Fact]
    public void O_desafio_PKCE_confere_com_o_vetor_do_RFC_7636() =>
        Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", Pkce.Challenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"));

    [Fact]
    public void Cada_par_PKCE_e_cada_state_e_novo_e_do_tamanho_que_o_RFC_pede()
    {
        var (verifierA, challengeA) = Pkce.NewPair();
        var (verifierB, _) = Pkce.NewPair();

        Assert.NotEqual(verifierA, verifierB);
        Assert.InRange(verifierA.Length, 43, 128);
        Assert.Equal(Pkce.Challenge(verifierA), challengeA);
        Assert.Matches("^[A-Za-z0-9_-]+$", verifierA);
        Assert.NotEqual(Pkce.NewState(), Pkce.NewState());
    }

    [Fact]
    public void A_sessao_ida_e_volta_pelo_texto_do_cofre()
    {
        var session = new OAuthSession("cid-0001", "acc", "ref", new DateTimeOffset(2026, 12, 9, 15, 0, 0, TimeSpan.Zero), ["a", "b"]);

        Assert.True(OAuthSession.TryParse(session.Serialize(), out var back));
        Assert.Equal(session.ClientId, back.ClientId);
        Assert.Equal("acc", back.AccessToken);
        Assert.Equal("ref", back.RefreshToken);
        Assert.Equal(session.ExpiresAt, back.ExpiresAt);
        Assert.Equal(["a", "b"], back.Scopes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("não é json")]
    [InlineData("{}")]
    [InlineData("{\"v\":2,\"clientId\":\"c\",\"accessToken\":\"a\",\"expiresAt\":\"2026-12-09T15:00:00Z\"}")]
    [InlineData("{\"v\":1,\"clientId\":\"c\",\"expiresAt\":\"2026-12-09T15:00:00Z\"}")]
    [InlineData("{\"v\":1,\"clientId\":\"c\",\"accessToken\":\"a\",\"expiresAt\":\"ontem\"}")]
    [InlineData("ghp_um-token-colado-de-outro-tipo-de-conexao")]
    public void Texto_que_nao_e_uma_sessao_desta_versao_vale_como_ausente(string text) =>
        Assert.False(OAuthSession.TryParse(text, out _));

    [Fact]
    public void Imprimir_a_sessao_nao_mostra_os_tokens()
    {
        var session = new OAuthSession("cid-0001", "ACESSO-SECRETO", "RENOVACAO-SECRETA", DateTimeOffset.UnixEpoch, []);

        var shown = session.ToString();

        Assert.DoesNotContain("ACESSO-SECRETO", shown);
        Assert.DoesNotContain("RENOVACAO-SECRETA", shown);
    }
}

public class OAuthClientTests
{
    private static readonly OAuthProfile Profile = AtlassianOAuth.Profile;
    private static readonly Uri Redirect = new("http://127.0.0.1:53682/callback");

    private readonly FakeClock _clock = new();
    private readonly FakeOAuthServer _server;
    private readonly OAuthClient _client;

    public OAuthClientTests()
    {
        _server = new FakeOAuthServer(() => _clock.UtcNow);
        _client = new OAuthClient(_server, _clock);
    }

    [Fact]
    public async Task Descobre_os_enderecos_pelos_metadados_e_reaproveita_por_seis_horas()
    {
        var server = await _client.DiscoverAsync(Profile, default);

        Assert.Equal("https://auth.atlassian.com/authorize", server.AuthorizationEndpoint.AbsoluteUri);
        Assert.Equal("https://auth.atlassian.com/oauth/token", server.TokenEndpoint.AbsoluteUri);
        Assert.Equal(FakeOAuthServer.Issuer + "/dcr/register", server.RegistrationEndpoint.AbsoluteUri);
        Assert.Equal("https://auth.atlassian.com/oauth/revoke", server.RevocationEndpoint?.AbsoluteUri);

        _clock.UtcNow += TimeSpan.FromHours(5);
        await _client.DiscoverAsync(Profile, default);
        Assert.Equal(1, _server.MetadataCalls);

        _clock.UtcNow += TimeSpan.FromHours(2);
        await _client.DiscoverAsync(Profile, default);
        Assert.Equal(2, _server.MetadataCalls);
    }

    [Fact]
    public async Task Usa_a_forma_do_RFC_8414_quando_o_caminho_acrescentado_nao_existe()
    {
        _server.Rfc8414Only = true;

        var server = await _client.DiscoverAsync(Profile, default);

        Assert.Equal("https://auth.atlassian.com/oauth/token", server.TokenEndpoint.AbsoluteUri);
    }

    // O valor de authorization_servers vem de fora: se apontasse para outro host, o registro e o código iriam para lá.
    [Theory]
    [InlineData("https://evil.example/issuer")]
    [InlineData("http://auth.atlassian.com/ISSUER123")]
    [InlineData("https://auth.atlassian.com.evil.example/x")]
    [InlineData("https://user:pass@auth.atlassian.com/ISSUER123")]
    [InlineData("https://auth.atlassian.com:8443/ISSUER123")]
    public async Task Recusa_um_servidor_de_autorizacao_fora_da_lista_de_hosts(string issuer)
    {
        _server.AuthorizationServer = issuer;

        var error = await Assert.ThrowsAsync<EngineException>(() => _client.DiscoverAsync(Profile, default));

        Assert.Equal("INTEGRATION_INVALID_RESPONSE", error.Code);
        Assert.DoesNotContain(_server.Requests, request => request.Url.Host.Contains("evil", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("token_endpoint", "https://evil.example/token")]
    [InlineData("registration_endpoint", "https://evil.example/register")]
    [InlineData("authorization_endpoint", "http://auth.atlassian.com/authorize")]
    [InlineData("revocation_endpoint", "https://evil.example/revoke")]
    public async Task Recusa_endpoint_dos_metadados_que_aponta_para_fora_da_lista(string field, string address)
    {
        _server.ChangeMetadata = metadata =>
        {
            metadata[field] = address;
            return metadata;
        };

        var error = await Assert.ThrowsAsync<EngineException>(() => _client.DiscoverAsync(Profile, default));

        Assert.Equal("INTEGRATION_INVALID_RESPONSE", error.Code);
    }

    [Fact]
    public async Task Recusa_um_servidor_que_nao_oferece_PKCE_S256()
    {
        _server.OfferPkce = false;

        var error = await Assert.ThrowsAsync<EngineException>(() => _client.DiscoverAsync(Profile, default));

        Assert.Equal("INTEGRATION_INVALID_RESPONSE", error.Code);
    }

    [Fact]
    public async Task Registra_como_cliente_publico_e_descarta_o_segredo_que_o_servidor_devolve()
    {
        var server = await _client.DiscoverAsync(Profile, default);

        var clientId = await _client.RegisterAsync(Profile, server, Redirect, default);

        Assert.Equal(FakeOAuthServer.ClientId, clientId);
        Assert.Equal(Redirect.AbsoluteUri, _server.RegisteredRedirect);
        Assert.Equal("none", _server.RegistrationBody!["token_endpoint_auth_method"]!.GetValue<string>());
        Assert.Equal("Spock Studio", _server.RegistrationBody["client_name"]!.GetValue<string>());
        Assert.DoesNotContain("SEGREDO", clientId, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Registro_recusado_vira_um_erro_do_login_sem_texto_do_servidor()
    {
        var server = await _client.DiscoverAsync(Profile, default);
        _server.RefuseRegistration = true;

        var error = await Assert.ThrowsAsync<EngineException>(() => _client.RegisterAsync(Profile, server, Redirect, default));

        Assert.Equal("INTEGRATION_OAUTH_REJECTED", error.Code);
        Assert.DoesNotContain("invalid_redirect_uri", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_autorizacao_leva_PKCE_state_recurso_e_so_escopos_de_leitura()
    {
        var server = await _client.DiscoverAsync(Profile, default);

        var authorization = _client.BuildAuthorization(Profile, server, FakeOAuthServer.ClientId, Redirect);

        var query = HttpUtility.ParseQueryString(authorization.Url.Query);
        Assert.Equal("auth.atlassian.com", authorization.Url.Host);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal(FakeOAuthServer.ClientId, query["client_id"]);
        Assert.Equal(Redirect.AbsoluteUri, query["redirect_uri"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal(Pkce.Challenge(authorization.CodeVerifier), query["code_challenge"]);
        Assert.Equal(authorization.State, query["state"]);
        Assert.Equal("https://mcp.atlassian.com/v2/mcp", query["resource"]);
        Assert.Equal("consent", query["prompt"]);

        var scopes = query["scope"]!.Split(' ');
        Assert.Contains("offline_access", scopes);
        Assert.Contains("read:jira:agent-interface", scopes);
        Assert.DoesNotContain(scopes, scope => scope.StartsWith("write:", StringComparison.Ordinal) || scope.StartsWith("delete:", StringComparison.Ordinal)
            || scope.StartsWith("manage:", StringComparison.Ordinal));
        Assert.DoesNotContain("client_secret", authorization.Url.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Troca_o_codigo_pelo_verificador_sem_enviar_segredo()
    {
        var server = await _client.DiscoverAsync(Profile, default);
        var authorization = _client.BuildAuthorization(Profile, server, FakeOAuthServer.ClientId, Redirect);
        await _client.RegisterAsync(Profile, server, Redirect, default);
        var code = _server.IssueCode(authorization.Url);

        var session = await _client.ExchangeAsync(Profile, server, FakeOAuthServer.ClientId, code, authorization.CodeVerifier, Redirect, default);

        Assert.Equal("access-1", session.AccessToken);
        Assert.Equal("refresh-1", session.RefreshToken);
        Assert.Equal(_clock.UtcNow + TimeSpan.FromHours(8), session.ExpiresAt);
        Assert.Contains("read:jira:agent-interface", session.Scopes);
        Assert.Equal(FakeOAuthServer.ClientId, session.ClientId);
    }

    [Fact]
    public async Task Codigo_usado_por_outro_verificador_nao_vira_sessao()
    {
        var server = await _client.DiscoverAsync(Profile, default);
        var authorization = _client.BuildAuthorization(Profile, server, FakeOAuthServer.ClientId, Redirect);
        await _client.RegisterAsync(Profile, server, Redirect, default);
        var code = _server.IssueCode(authorization.Url);

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            _client.ExchangeAsync(Profile, server, FakeOAuthServer.ClientId, code, Pkce.NewPair().Verifier, Redirect, default));

        Assert.Equal(IntegrationErrors.AuthFailedCode, error.Code);
    }

    [Theory]
    [InlineData(null, 3600)]
    [InlineData("0", 3600)]
    [InlineData("30", 60)]
    [InlineData("99999999999", 172800)]
    [InlineData("\"7200\"", 7200)]
    [InlineData("7200", 7200)]
    public async Task A_validade_do_acesso_tem_padrao_e_limites(string? expiresIn, int expectedSeconds)
    {
        var server = await _client.DiscoverAsync(Profile, default);
        var authorization = _client.BuildAuthorization(Profile, server, FakeOAuthServer.ClientId, Redirect);
        await _client.RegisterAsync(Profile, server, Redirect, default);
        var code = _server.IssueCode(authorization.Url);
        var custom = new CustomExpiry(_server, expiresIn);

        var session = await new OAuthClient(custom, _clock)
            .ExchangeAsync(Profile, server, FakeOAuthServer.ClientId, code, authorization.CodeVerifier, Redirect, default);

        Assert.Equal(_clock.UtcNow + TimeSpan.FromSeconds(expectedSeconds), session.ExpiresAt);
    }

    [Fact]
    public async Task Servidor_fora_do_ar_vira_indisponivel_sem_texto_da_rede()
    {
        var server = await _client.DiscoverAsync(Profile, default);
        _server.Unreachable = true;

        var error = await Assert.ThrowsAsync<EngineException>(() => _client.RegisterAsync(Profile, server, Redirect, default));

        Assert.Equal("INTEGRATION_UNAVAILABLE", error.Code);
    }

    [Fact]
    public async Task A_renovacao_recusada_pede_para_entrar_de_novo_e_o_resto_e_indisponibilidade()
    {
        var server = await _client.DiscoverAsync(Profile, default);
        var session = new OAuthSession(FakeOAuthServer.ClientId, "a", "refresh-velho", _clock.UtcNow, []);

        var refused = await Assert.ThrowsAsync<EngineException>(() => _client.RefreshAsync(Profile, server, session, default));
        Assert.Equal(IntegrationErrors.ReauthRequiredCode, refused.Code);

        _server.TokenStatus = 503;
        var down = await Assert.ThrowsAsync<EngineException>(() => _client.RefreshAsync(Profile, server, session, default));
        Assert.Equal("INTEGRATION_UNAVAILABLE", down.Code);
    }

    [Fact]
    public async Task Revoga_pelo_token_de_renovacao_e_diz_se_o_servidor_confirmou()
    {
        var server = await _client.DiscoverAsync(Profile, default);
        var session = new OAuthSession(FakeOAuthServer.ClientId, "a", "r", _clock.UtcNow, []);

        Assert.True(await _client.RevokeAsync(Profile, server, session, default));
        Assert.Equal(1, _server.RevokeCalls);

        _server.Unreachable = true;
        Assert.False(await _client.RevokeAsync(Profile, server, session, default));
        Assert.False(await _client.RevokeAsync(Profile, server, session with { RefreshToken = "" }, default));
    }

    // Troca só o expires_in da resposta do token, para provar o padrão e os limites.
    private sealed class CustomExpiry(FakeOAuthServer inner, string? expiresIn) : IOAuthTransport
    {
        public async Task<ConnectorResponse> SendAsync(OAuthRequest request, CancellationToken ct)
        {
            var response = await inner.SendAsync(request, ct);
            if (request.Url.AbsolutePath != "/oauth/token") return response;

            var body = JsonNode.Parse(response.Body)!.AsObject();
            body.Remove("expires_in");
            if (expiresIn is not null) body["expires_in"] = JsonNode.Parse(expiresIn);
            return response with { Body = body.ToJsonString() };
        }
    }
}

public class OAuthTokenProviderTests
{
    private const string Connection = "conn-aaaaaaaaaaaa";
    private static readonly OAuthProfile Profile = AtlassianOAuth.Profile;

    private readonly FakeClock _clock = new();
    private readonly FakeOAuthServer _server;
    private readonly MemoryVault _vault = new();
    private readonly OAuthTokenProvider _provider;

    public OAuthTokenProviderTests()
    {
        _server = new FakeOAuthServer(() => _clock.UtcNow);
        _provider = new OAuthTokenProvider(new OAuthClient(_server, _clock), _vault, _clock);
    }

    private OAuthSession Seed(TimeSpan validFor, string refresh = "refresh-0")
    {
        var session = new OAuthSession(FakeOAuthServer.ClientId, "access-velho", refresh, _clock.UtcNow + validFor, ["offline_access"]);
        _vault.Store(Connection, session.Serialize());
        return session;
    }

    [Fact]
    public async Task Com_o_acesso_valido_usa_o_do_cofre_sem_falar_com_o_servidor()
    {
        Seed(TimeSpan.FromHours(1));

        Assert.Equal("access-velho", await _provider.AccessTokenAsync(Profile, Connection, default));
        Assert.Empty(_server.Requests);
    }

    [Fact]
    public async Task Renova_um_pouco_antes_de_vencer_e_grava_o_par_novo_antes_de_devolver()
    {
        Seed(OAuthTokenProvider.RefreshMargin - TimeSpan.FromSeconds(1));

        var token = await _provider.AccessTokenAsync(Profile, Connection, default);

        Assert.Equal("access-1", token);
        Assert.Equal(1, _server.RefreshCalls);
        Assert.True(OAuthSession.TryParse(_vault.Secrets[Connection], out var stored));
        Assert.Equal("access-1", stored.AccessToken);
        Assert.Equal("refresh-1", stored.RefreshToken);
        Assert.Equal(_clock.UtcNow + TimeSpan.FromHours(8), stored.ExpiresAt);

        // Já renovado, a segunda chamada não vai ao servidor.
        Assert.Equal("access-1", await _provider.AccessTokenAsync(Profile, Connection, default));
        Assert.Equal(1, _server.RefreshCalls);
    }

    // O token de renovação rotaciona: duas renovações em paralelo fariam a segunda usar um token que a primeira já invalidou.
    [Fact]
    public async Task Chamadas_ao_mesmo_tempo_renovam_uma_vez_so_e_todas_recebem_o_mesmo_acesso()
    {
        Seed(TimeSpan.FromSeconds(-1));
        _server.RefreshDelay = TimeSpan.FromMilliseconds(80);

        var tokens = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => _provider.AccessTokenAsync(Profile, Connection, default)));

        Assert.Equal(1, _server.RefreshCalls);
        Assert.All(tokens, token => Assert.Equal("access-1", token));
    }

    [Fact]
    public async Task Conexoes_diferentes_renovam_sem_esperar_uma_pela_outra()
    {
        _vault.Store("conn-bbbbbbbbbbbb", new OAuthSession(FakeOAuthServer.ClientId, "x", "refresh-0", _clock.UtcNow, []).Serialize());
        Seed(TimeSpan.FromSeconds(-1));
        _server.RefreshDelay = TimeSpan.FromMilliseconds(300);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        // O servidor falso só conhece um token de renovação, então uma das duas é recusada; só interessa que não ficaram em fila.
        await Task.WhenAll(
            Attempt(() => _provider.AccessTokenAsync(Profile, Connection, default)),
            Attempt(() => _provider.AccessTokenAsync(Profile, "conn-bbbbbbbbbbbb", default)));

        Assert.True(watch.ElapsedMilliseconds < 550, $"as renovações ficaram em fila: {watch.ElapsedMilliseconds} ms");
        Assert.Equal(2, _server.RefreshCalls);
    }

    private static async Task Attempt(Func<Task> call)
    {
        try
        {
            await call();
        }
        catch (EngineException)
        {
        }
    }

    [Fact]
    public async Task Token_de_renovacao_recusado_pede_para_entrar_de_novo_e_nao_bate_mais_no_servidor()
    {
        Seed(TimeSpan.FromSeconds(-1), refresh: "refresh-revogado");

        var first = await Assert.ThrowsAsync<EngineException>(() => _provider.AccessTokenAsync(Profile, Connection, default));
        var callsAfterFirst = _server.RefreshCalls;
        var second = await Assert.ThrowsAsync<EngineException>(() => _provider.AccessTokenAsync(Profile, Connection, default));

        Assert.Equal(IntegrationErrors.ReauthRequiredCode, first.Code);
        Assert.Equal(IntegrationErrors.ReauthRequiredCode, second.Code);
        Assert.Equal(1, callsAfterFirst);
        Assert.Equal(callsAfterFirst, _server.RefreshCalls);

        Assert.True(OAuthSession.TryParse(_vault.Secrets[Connection], out var stored));
        Assert.False(stored.CanRefresh);
    }

    [Fact]
    public async Task Servidor_fora_do_ar_nao_mexe_na_sessao_guardada()
    {
        var before = Seed(TimeSpan.FromSeconds(-1));
        _server.Unreachable = true;

        var error = await Assert.ThrowsAsync<EngineException>(() => _provider.AccessTokenAsync(Profile, Connection, default));

        Assert.Equal("INTEGRATION_UNAVAILABLE", error.Code);
        Assert.Equal(before.Serialize(), _vault.Secrets[Connection]);
    }

    [Fact]
    public async Task Cancelar_a_chamada_durante_a_renovacao_nao_perde_o_token_novo()
    {
        Seed(TimeSpan.FromSeconds(-1));
        _server.RefreshDelay = TimeSpan.FromMilliseconds(150);
        using var cancel = new CancellationTokenSource();

        var call = _provider.AccessTokenAsync(Profile, Connection, cancel.Token);
        await Task.Delay(40);
        await cancel.CancelAsync();
        await call.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(OAuthSession.TryParse(_vault.Secrets[Connection], out var stored));
        Assert.Equal("refresh-1", stored.RefreshToken);
    }

    // O servidor já trocou o token de renovação; se o cofre recusar a gravação, o antigo não vale mais e perdê-lo obrigaria a entrar de novo.
    [Fact]
    public async Task Se_o_cofre_recusar_a_gravacao_o_token_novo_continua_valendo_neste_processo()
    {
        Seed(TimeSpan.FromSeconds(-1));
        var provider = new OAuthTokenProvider(new OAuthClient(_server, _clock), new VaultThatRefusesWrites(_vault), _clock);

        await Assert.ThrowsAsync<IOException>(() => provider.AccessTokenAsync(Profile, Connection, default));
        var token = await provider.AccessTokenAsync(Profile, Connection, default);

        Assert.Equal("access-1", token);
        Assert.Equal(1, _server.RefreshCalls);
    }

    [Fact]
    public async Task Sem_sessao_no_cofre_a_conexao_esta_sem_credencial()
    {
        var error = await Assert.ThrowsAsync<EngineException>(() => _provider.AccessTokenAsync(Profile, Connection, default));

        Assert.Equal("CONNECTION_DISCONNECTED", error.Code);

        _vault.Store(Connection, "ghp_token-colado-de-outra-conexao");
        error = await Assert.ThrowsAsync<EngineException>(() => _provider.AccessTokenAsync(Profile, Connection, default));
        Assert.Equal("CONNECTION_DISCONNECTED", error.Code);
    }

    [Fact]
    public async Task Sem_token_de_renovacao_o_acesso_vencido_pede_para_entrar_de_novo()
    {
        Seed(TimeSpan.FromSeconds(-1), refresh: "");

        var error = await Assert.ThrowsAsync<EngineException>(() => _provider.AccessTokenAsync(Profile, Connection, default));

        Assert.Equal(IntegrationErrors.ReauthRequiredCode, error.Code);
        Assert.Empty(_server.Requests);
    }

    [Fact]
    public async Task Sair_da_conta_revoga_no_servidor_e_apaga_do_cofre_e_da_memoria()
    {
        Seed(TimeSpan.FromHours(1));
        await _provider.AccessTokenAsync(Profile, Connection, default);

        var revoked = await _provider.SignOutAsync(Profile, Connection, default);

        Assert.True(revoked);
        Assert.Equal(1, _server.RevokeCalls);
        Assert.False(_vault.Secrets.ContainsKey(Connection));
        var error = await Assert.ThrowsAsync<EngineException>(() => _provider.AccessTokenAsync(Profile, Connection, default));
        Assert.Equal("CONNECTION_DISCONNECTED", error.Code);
    }

    [Fact]
    public async Task Sair_da_conta_apaga_do_computador_mesmo_se_o_servidor_nao_responder()
    {
        Seed(TimeSpan.FromHours(1));
        _server.Unreachable = true;

        var revoked = await _provider.SignOutAsync(Profile, Connection, default);

        Assert.False(revoked);
        Assert.False(_vault.Secrets.ContainsKey(Connection));
    }

    [Fact]
    public async Task Os_tokens_nao_aparecem_em_nenhuma_mensagem_de_erro()
    {
        Seed(TimeSpan.FromSeconds(-1), refresh: "REFRESH-QUE-NAO-PODE-VAZAR");
        var messages = new List<string>();

        foreach (var action in new Func<Task>[]
                 {
                     () => _provider.AccessTokenAsync(Profile, Connection, default),
                     () => _provider.AccessTokenAsync(Profile, Connection, default)
                 })
        {
            var error = await Assert.ThrowsAsync<EngineException>(action);
            messages.Add(error.Message);
        }

        Assert.All(messages, message => Assert.DoesNotContain("REFRESH-QUE-NAO-PODE-VAZAR", message, StringComparison.Ordinal));
    }

    private sealed class VaultThatRefusesWrites(MemoryVault inner) : Mariliz.Application.Integrations.ISecretVault
    {
        public bool Available => true;
        public void Store(string connectionId, string secret) => throw new IOException("disco recusou");
        public bool TryRead(string connectionId, out string secret) => inner.TryRead(connectionId, out secret);
        public void Remove(string connectionId) => inner.Remove(connectionId);
    }
}

public class OAuthLoginTests
{
    private static readonly OAuthProfile Profile = AtlassianOAuth.Profile;

    private readonly FakeClock _clock = new();
    private readonly FakeOAuthServer _server;
    private readonly FakeCallbackHost _host = new();
    private readonly OAuthLogin _login;

    public OAuthLoginTests()
    {
        _server = new FakeOAuthServer(() => _clock.UtcNow);
        _login = new OAuthLogin(new OAuthClient(_server, _clock), _host);
    }

    [Fact]
    public async Task O_login_registra_o_retorno_da_porta_aberta_e_troca_o_codigo_por_uma_sessao()
    {
        var pending = await _login.BeginAsync(Profile, default);
        var code = _server.IssueCode(pending.AuthorizationUrl);
        _host.Listener.Reply = state => new Dictionary<string, string> { ["code"] = code, ["state"] = state };

        var session = await pending.CompleteAsync(OAuthLogin.DefaultTimeout, default);

        Assert.Equal(_host.Listener.RedirectUri.AbsoluteUri, _server.RegisteredRedirect);
        Assert.Equal("access-1", session.AccessToken);
        Assert.Equal("refresh-1", session.RefreshToken);
        Assert.True(_host.Listener.Disposed);
        Assert.Equal("auth.atlassian.com", pending.AuthorizationUrl.Host);
    }

    [Fact]
    public async Task Recusar_no_navegador_vira_um_erro_proprio_e_libera_a_porta()
    {
        var pending = await _login.BeginAsync(Profile, default);
        _host.Listener.Reply = state => new Dictionary<string, string> { ["error"] = "access_denied", ["state"] = state };

        var error = await Assert.ThrowsAsync<EngineException>(() => pending.CompleteAsync(OAuthLogin.DefaultTimeout, default));

        Assert.Equal("INTEGRATION_OAUTH_DENIED", error.Code);
        Assert.True(_host.Listener.Disposed);
        Assert.Equal(0, _server.ExchangeCalls);
    }

    [Fact]
    public async Task Retorno_sem_codigo_ou_com_outro_state_nao_chega_a_trocar_nada()
    {
        var pending = await _login.BeginAsync(Profile, default);

        _host.Listener.Reply = state => new Dictionary<string, string> { ["state"] = state };
        var withoutCode = await Assert.ThrowsAsync<EngineException>(() => pending.CompleteAsync(OAuthLogin.DefaultTimeout, default));

        var second = await _login.BeginAsync(Profile, default);
        _host.Listener.Reply = _ => new Dictionary<string, string> { ["code"] = "c", ["state"] = "outro-state" };
        var wrongState = await Assert.ThrowsAsync<EngineException>(() => second.CompleteAsync(OAuthLogin.DefaultTimeout, default));

        Assert.Equal("INTEGRATION_OAUTH_DENIED", withoutCode.Code);
        Assert.Equal("INTEGRATION_OAUTH_DENIED", wrongState.Code);
        Assert.Equal(0, _server.ExchangeCalls);
    }

    [Fact]
    public async Task O_navegador_que_nao_volta_a_tempo_vira_timeout()
    {
        var pending = await _login.BeginAsync(Profile, default);
        _host.Listener.Failure = IntegrationErrors.OAuthTimeout();

        var error = await Assert.ThrowsAsync<EngineException>(() => pending.CompleteAsync(TimeSpan.FromMilliseconds(10), default));

        Assert.Equal("INTEGRATION_OAUTH_TIMEOUT", error.Code);
        Assert.True(_host.Listener.Disposed);
    }

    [Fact]
    public async Task Registro_recusado_nao_deixa_a_porta_aberta()
    {
        _server.RefuseRegistration = true;

        var error = await Assert.ThrowsAsync<EngineException>(() => _login.BeginAsync(Profile, default));

        Assert.Equal("INTEGRATION_OAUTH_REJECTED", error.Code);
        Assert.True(_host.Listener.Disposed);
    }

    [Fact]
    public async Task Descoberta_que_falha_nem_abre_a_porta()
    {
        _server.Unreachable = true;

        await Assert.ThrowsAsync<EngineException>(() => _login.BeginAsync(Profile, default));

        Assert.Equal(0, _host.Opened);
    }

    // OAuth precisa de POST; os conectores de dados não. Os dois contratos ficam separados.
    [Fact]
    public void A_porta_dos_conectores_de_dados_continua_so_de_leitura() =>
        Assert.Equal(["GetAsync"], typeof(IConnectorTransport).GetMethods().Select(method => method.Name));
}
