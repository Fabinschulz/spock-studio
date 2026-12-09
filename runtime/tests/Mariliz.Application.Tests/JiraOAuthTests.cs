using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

public class McpClientTests
{
    private readonly FakeClock _clock = new();
    private readonly FakeAtlassianMcp _server = new();
    private readonly McpClient _client;

    public McpClientTests() => _client = new McpClient(_server, AtlassianOAuth.Profile, _clock);

    private static JsonObject Args() => new() { ["cloudId"] = FakeAtlassianMcp.SiteHost, ["jql"] = "project = \"APP\"", ["maxResults"] = 5, ["view"] = "full" };

    [Fact]
    public async Task Abre_a_sessao_com_Bearer_e_versao_do_protocolo_e_leva_o_id_da_sessao_nas_chamadas_seguintes()
    {
        var session = await _client.OpenAsync(FakeAtlassianMcp.AccessToken, default);
        var user = await session.CallToolAsync(McpClient.UserInfoTool, new JsonObject(), default);

        Assert.Equal("712020:conta-de-teste", user["accountId"]!.GetValue<string>());
        Assert.Equal(["initialize", "notifications/initialized", "tools/call"], _server.Bodies.Select(b => b["method"]!.GetValue<string>()));
        Assert.All(_server.Requests, r =>
        {
            Assert.Equal("https://mcp.atlassian.com/v2/mcp", r.Url.AbsoluteUri);
            Assert.Equal("POST", r.Method);
            Assert.Equal("Bearer " + FakeAtlassianMcp.AccessToken, r.Headers!["Authorization"]);
            Assert.Equal("2025-06-18", r.Headers["MCP-Protocol-Version"]);
        });
        Assert.False(_server.Requests[0].Headers!.ContainsKey("Mcp-Session-Id"));
        Assert.All(_server.Requests.Skip(1), r => Assert.Equal(FakeAtlassianMcp.SessionId, r.Headers!["Mcp-Session-Id"]));
        Assert.False(_server.Bodies[1].ContainsKey("id"));
    }

    [Fact]
    public async Task Le_a_resposta_em_fluxo_de_eventos_do_mesmo_jeito()
    {
        _server.EventStream = true;

        var session = await _client.OpenAsync(FakeAtlassianMcp.AccessToken, default);
        var data = await session.CallToolAsync(McpClient.SearchTool, Args(), default);

        Assert.Empty(data["issues"]!.AsArray());
    }

    [Theory]
    [InlineData("executeWrite")]
    [InlineData("executeDestructive")]
    [InlineData("discover")]
    [InlineData("createJiraIssue")]
    public async Task So_chama_as_ferramentas_de_leitura_da_lista_fixa(string tool)
    {
        var session = await _client.OpenAsync(FakeAtlassianMcp.AccessToken, default);
        var before = _server.Requests.Count;

        await Assert.ThrowsAsync<ArgumentException>(() => session.CallToolAsync(tool, new JsonObject(), default));

        Assert.Equal(before, _server.Requests.Count);
        Assert.Equal([McpClient.SearchTool, McpClient.UserInfoTool], McpClient.ReadTools);
    }

    [Theory]
    [InlineData(401, "INTEGRATION_REAUTH_REQUIRED")]
    [InlineData(403, "INTEGRATION_FORBIDDEN")]
    [InlineData(404, "INTEGRATION_UNAVAILABLE")]
    [InlineData(500, "INTEGRATION_UNAVAILABLE")]
    [InlineData(503, "INTEGRATION_UNAVAILABLE")]
    [InlineData(400, "INTEGRATION_INVALID_RESPONSE")]
    public async Task Status_do_servidor_vira_o_erro_do_motor(int status, string code)
    {
        _server.FailWith = status;

        var error = await Assert.ThrowsAsync<EngineException>(() => _client.OpenAsync(FakeAtlassianMcp.AccessToken, default));

        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task Limite_de_chamadas_diz_ate_quando_com_o_retry_after_ou_um_minuto()
    {
        _server.FailWith = 429;
        _server.RetryAfter = "120";
        var withHeader = await Assert.ThrowsAsync<EngineException>(() => _client.OpenAsync(FakeAtlassianMcp.AccessToken, default));

        _server.RetryAfter = null;
        var without = await Assert.ThrowsAsync<EngineException>(() => _client.OpenAsync(FakeAtlassianMcp.AccessToken, default));

        Assert.Equal("INTEGRATION_RATE_LIMITED", withHeader.Code);
        Assert.Contains(_clock.UtcNow.AddMinutes(2).UtcDateTime.ToString("HH:mm"), withHeader.Message);
        Assert.Contains(_clock.UtcNow.AddMinutes(1).UtcDateTime.ToString("HH:mm"), without.Message);
    }

    [Fact]
    public async Task Token_que_o_servidor_nao_aceita_pede_para_entrar_de_novo_sem_repetir_o_token()
    {
        var error = await Assert.ThrowsAsync<EngineException>(() => _client.OpenAsync("token-revogado-SECRETO", default));

        Assert.Equal(IntegrationErrors.ReauthRequiredCode, error.Code);
        Assert.DoesNotContain("SECRETO", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rede_fora_do_ar_vira_indisponivel()
    {
        _server.Unreachable = true;

        var error = await Assert.ThrowsAsync<EngineException>(() => _client.OpenAsync(FakeAtlassianMcp.AccessToken, default));

        Assert.Equal("INTEGRATION_UNAVAILABLE", error.Code);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Ferramenta_que_recusa_ou_erro_de_protocolo_viram_recusa_sem_o_texto_do_servidor(bool toolFails, bool protocolError)
    {
        var session = await _client.OpenAsync(FakeAtlassianMcp.AccessToken, default);
        _server.ToolFails = toolFails;
        _server.ProtocolError = protocolError;

        var error = await Assert.ThrowsAsync<EngineException>(() => session.CallToolAsync(McpClient.SearchTool, Args(), default));

        Assert.Equal(IntegrationErrors.ToolRejectedCode, error.Code);
        Assert.DoesNotContain("TEXTO-DO-SERVIDOR", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Resposta_de_outro_pedido_nao_vale()
    {
        _server.WrongReplyId = 99;

        var error = await Assert.ThrowsAsync<EngineException>(() => _client.OpenAsync(FakeAtlassianMcp.AccessToken, default));

        Assert.Equal("INTEGRATION_INVALID_RESPONSE", error.Code);
    }

    [Theory]
    [InlineData("sessao com espaço")]
    [InlineData("sessão-acentuada")]
    public async Task Id_de_sessao_com_caracteres_estranhos_nao_volta_num_cabecalho(string sessionId)
    {
        _server.SessionHeader = sessionId;

        // O servidor falso exige o id certo: sem o cabeçalho, o aviso de initialized já falha, e o id estranho nunca foi enviado de volta.
        await Assert.ThrowsAsync<EngineException>(() => _client.OpenAsync(FakeAtlassianMcp.AccessToken, default));

        Assert.DoesNotContain(_server.Requests, r => r.Headers!.ContainsKey("Mcp-Session-Id"));
    }

    [Fact]
    public void O_servidor_MCP_precisa_estar_na_lista_de_hosts_do_perfil()
    {
        var outside = AtlassianOAuth.Profile with { Resource = new Uri("https://evil.example/mcp") };

        Assert.Throws<ArgumentException>(() => new McpClient(_server, outside, _clock));
    }
}

public class JiraOAuthConnectorTests
{
    private readonly FakeClock _clock = new();
    private readonly FakeAtlassianMcp _server = new();
    private readonly FakeConnectorTransport _data = new();
    private readonly JiraConnector _connector;

    private static readonly IReadOnlyDictionary<string, string> Settings = new Dictionary<string, string>
    {
        ["site"] = FakeAtlassianMcp.Site, ["accessMode"] = "oauth"
    };

    private static readonly DataScope Scope = new("APP", "Aplicativo", [DataKinds.Issues]);

    public JiraOAuthConnectorTests() =>
        _connector = new JiraConnector(new ConnectorClient(_data, _clock), _clock, new McpClient(_server, AtlassianOAuth.Profile, _clock));

    private static ConnectorAccess Access(string token = FakeAtlassianMcp.AccessToken) => new(Settings, token);

    [Fact]
    public void O_modo_oauth_so_nasce_pelo_caminho_proprio_e_so_leva_o_site()
    {
        var normalized = _connector.NormalizeOAuthSettings(new Dictionary<string, string> { ["site"] = " HTTPS://Acme.atlassian.net/ ", ["email"] = "x@y.com" });

        Assert.Equal(new Dictionary<string, string> { ["site"] = FakeAtlassianMcp.Site, ["accessMode"] = "oauth" }, normalized);

        // Uma credencial colada nunca vira uma conexão por login.
        var pasted = Assert.Throws<EngineException>(() => _connector.NormalizeSettings(
            new Dictionary<string, string> { ["site"] = FakeAtlassianMcp.Site, ["email"] = "ana@example.com", ["accessMode"] = "oauth" }));
        Assert.Equal("INTEGRATION_SETTINGS_INVALID", pasted.Code);

        var refused = Assert.Throws<EngineException>(() => _connector.NormalizeOAuthSettings(new Dictionary<string, string> { ["site"] = "https://evil.example" }));
        Assert.Equal("INTEGRATION_SETTINGS_INVALID", refused.Code);
    }

    [Fact]
    public void O_perfil_de_login_do_Jira_e_o_da_Atlassian_e_o_conector_se_apresenta_como_de_login()
    {
        Assert.IsAssignableFrom<IOAuthConnector>(_connector);
        Assert.Same(AtlassianOAuth.Profile, _connector.OAuthProfile);
    }

    [Fact]
    public async Task A_sondagem_confirma_a_conta_e_mostra_o_site_sem_o_identificador_da_conta()
    {
        var probe = await _connector.ProbeAsync(Access(), default);

        Assert.Equal("Conta Atlassian em acme.atlassian.net", probe.Account);
        Assert.DoesNotContain("712020", probe.Account, StringComparison.Ordinal);
        Assert.Empty(probe.Scopes);
    }

    [Fact]
    public async Task So_fala_com_o_servidor_MCP_sem_consultar_o_site_nem_o_gateway()
    {
        _server.Issues.Add(FakeAtlassianMcp.Issue("APP-1", "Em andamento", "indeterminate", "2026-11-08T15:30:00.000-0300"));

        await _connector.ProbeAsync(Access(), default);
        await _connector.FetchPageAsync(Access(), Scope, new SyncCursor(null, null), default);

        Assert.Empty(_data.Requests);
        Assert.All(_server.Requests, r => Assert.Equal("mcp.atlassian.com", r.Url.Host));
    }

    [Fact]
    public async Task A_busca_pede_a_visao_completa_pelo_endereco_do_site_sem_pedir_o_que_o_servidor_nao_entrega()
    {
        _server.Issues.Add(FakeAtlassianMcp.Issue("APP-1", "Em andamento", "indeterminate", "2026-11-08T15:30:00.000-0300"));

        await _connector.FetchPageAsync(Access(), Scope, new SyncCursor(null, null), default);

        var call = Assert.Single(_server.SearchCalls);
        Assert.Equal("acme.atlassian.net", call["cloudId"]!.GetValue<string>());
        Assert.Equal("full", call["view"]!.GetValue<string>());
        Assert.Equal(JiraConnector.OAuthPageSize, call["maxResults"]!.GetValue<int>());
        Assert.Equal("project = \"APP\" ORDER BY updated ASC", call["jql"]!.GetValue<string>());
        var fields = call["fields"]!.AsArray().Select(f => f!.GetValue<string>()).ToList();
        Assert.Contains("changelog", fields);
        Assert.Contains("statuscategorychangedate", fields);
        Assert.DoesNotContain("resolutiondate", fields);
        Assert.DoesNotContain("duedate", fields);
        Assert.False(call.ContainsKey("nextPageToken"));
    }

    [Fact]
    public async Task A_janela_de_atualizacao_usa_minutos_relativos_como_no_modo_com_token()
    {
        await _connector.FetchPageAsync(Access(), Scope, new SyncCursor(_clock.UtcNow.AddMinutes(-60), null), default);

        Assert.Equal("project = \"APP\" AND updated >= -65m ORDER BY updated ASC", _server.SearchCalls[0]["jql"]!.GetValue<string>());
    }

    [Fact]
    public async Task Converte_o_item_para_o_mesmo_WorkItem_do_modo_com_token_menos_o_prazo()
    {
        var issue = FakeAtlassianMcp.Issue("APP-7", "Concluído", "done", "2026-11-09T10:00:00.000+0000",
            statusCategoryChanged: "2026-11-09T09:30:00.000+0000",
            history: [("2026-11-05T10:00:00.000-0300", "A fazer", "Em andamento"), ("2026-11-09T09:30:00.000+0000", "Em andamento", "Concluído")]);
        issue["fields"]!["parent"] = new JsonObject { ["key"] = "APP-1" };
        issue["fields"]!["fixVersions"] = new JsonArray(new JsonObject { ["name"] = "v1.2", ["releaseDate"] = "2026-12-01" });
        issue["fields"]!["issuelinks"] = new JsonArray(new JsonObject
        {
            ["type"] = new JsonObject { ["name"] = "Blocks", ["inward"] = "is blocked by", ["outward"] = "blocks" },
            ["inwardIssue"] = new JsonObject { ["key"] = "APP-3", ["fields"] = new JsonObject { ["status"] = new JsonObject { ["statusCategory"] = new JsonObject { ["key"] = "indeterminate" } } } }
        });
        _server.Issues.Add(issue);

        var page = await _connector.FetchPageAsync(Access(), Scope, new SyncCursor(null, null), default);

        var item = Assert.Single(page.Items);
        Assert.Equal(("APP-7", "Título de APP-7", "Task", "Concluído"), (item.ExternalId, item.Title, item.Type, item.Status));
        Assert.Equal(StatusCategories.Done, item.StatusCategory);
        Assert.Equal(["Ana Souza"], item.Assignees);
        Assert.Equal(["backend"], item.Labels);
        Assert.Equal("High", item.Priority);
        Assert.Equal("APP-1", item.Parent);
        Assert.Equal(FakeAtlassianMcp.Site + "/browse/APP-7", item.Url);
        Assert.Equal(new DateTimeOffset(2026, 11, 9, 10, 0, 0, TimeSpan.Zero), item.UpdatedAt);
        Assert.Equal(new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero), item.CreatedAt);
        Assert.Equal(["APP-3"], item.BlockedBy);
        Assert.Equal([new WorkItemMilestone("v1.2", new DateOnly(2026, 12, 1))], item.Milestones);
        Assert.Contains("Markdown", item.Description);
        Assert.Equal(
            [("A fazer", "Em andamento"), ("Em andamento", "Concluído")],
            item.Transitions.Select(t => (t.From, t.To)));
        Assert.Null(item.DueDate);
    }

    [Fact]
    public async Task A_data_de_fechamento_sai_de_statuscategorychangedate_so_em_item_concluido()
    {
        _server.Issues.Add(FakeAtlassianMcp.Issue("APP-1", "Concluído", "done", "2026-11-09T10:00:00.000+0000", "2026-11-09T09:30:00.000+0000"));
        _server.Issues.Add(FakeAtlassianMcp.Issue("APP-2", "Em andamento", "indeterminate", "2026-11-09T10:00:00.000+0000", "2026-11-08T09:30:00.000+0000"));
        _server.PageSize = 10;

        var page = await _connector.FetchPageAsync(Access(), Scope, new SyncCursor(null, null), default);

        Assert.Equal(new DateTimeOffset(2026, 11, 9, 9, 30, 0, TimeSpan.Zero), page.Items[0].ClosedAt);
        Assert.Null(page.Items[1].ClosedAt);
    }

    [Fact]
    public async Task Sem_statuscategorychangedate_o_fechamento_e_a_ultima_transicao_e_sem_historico_fica_vazio()
    {
        _server.Issues.Add(FakeAtlassianMcp.Issue("APP-1", "Concluído", "done", "2026-11-09T10:00:00.000+0000", statusCategoryChanged: null,
            history: [("2026-11-05T10:00:00.000+0000", "A fazer", "Em andamento"), ("2026-11-08T08:00:00.000+0000", "Em andamento", "Concluído")]));
        _server.Issues.Add(FakeAtlassianMcp.Issue("APP-2", "Concluído", "done", "2026-11-09T10:00:00.000+0000"));
        _server.PageSize = 10;

        var page = await _connector.FetchPageAsync(Access(), Scope, new SyncCursor(null, null), default);

        Assert.Equal(new DateTimeOffset(2026, 11, 8, 8, 0, 0, TimeSpan.Zero), page.Items[0].ClosedAt);
        Assert.Null(page.Items[1].ClosedAt);
    }

    [Fact]
    public async Task Pagina_pelo_token_do_servidor_ate_a_ultima_pagina()
    {
        for (var i = 1; i <= 5; i++)
            _server.Issues.Add(FakeAtlassianMcp.Issue($"APP-{i}", "A fazer", "new", "2026-11-09T10:00:00.000+0000"));

        var first = await _connector.FetchPageAsync(Access(), Scope, new SyncCursor(null, null), default);
        var second = await _connector.FetchPageAsync(Access(), Scope, new SyncCursor(null, first.Next), default);
        var third = await _connector.FetchPageAsync(Access(), Scope, new SyncCursor(null, second.Next), default);

        Assert.Equal(["APP-1", "APP-2"], first.Items.Select(i => i.ExternalId));
        Assert.Equal(["APP-3", "APP-4"], second.Items.Select(i => i.ExternalId));
        Assert.Equal(["APP-5"], third.Items.Select(i => i.ExternalId));
        Assert.NotNull(first.Next);
        Assert.Null(third.Next);
        Assert.Equal("pagina-2", _server.SearchCalls[1]["nextPageToken"]!.GetValue<string>());
    }

    [Fact]
    public async Task Escopo_sem_issues_nao_chama_o_servidor()
    {
        var page = await _connector.FetchPageAsync(Access(), new DataScope("APP", "Aplicativo", []), new SyncCursor(null, null), default);

        Assert.Empty(page.Items);
        Assert.Empty(_server.Requests);
    }

    [Fact]
    public async Task O_projeto_vem_com_o_nome_do_primeiro_item_ou_com_a_chave_se_estiver_vazio()
    {
        _server.Issues.Add(FakeAtlassianMcp.Issue("APP-1", "A fazer", "new", "2026-11-09T10:00:00.000+0000"));
        var named = await _connector.ProbeResourceAsync(Access(), " app ", default);

        _server.Issues.Clear();
        var empty = await _connector.ProbeResourceAsync(Access(), "APP", default);

        Assert.Equal(new ResourceProbe("APP", "Aplicativo"), named);
        Assert.Equal(new ResourceProbe("APP", "APP"), empty);
        Assert.Equal("project = \"APP\"", _server.SearchCalls[0]["jql"]!.GetValue<string>());
        Assert.Equal(1, _server.SearchCalls[0]["maxResults"]!.GetValue<int>());
    }

    [Fact]
    public async Task Projeto_que_o_servidor_recusa_vira_recurso_inexistente_e_chave_ruim_nem_sai_do_motor()
    {
        _server.ToolFails = true;
        var missing = await Assert.ThrowsAsync<EngineException>(() => _connector.ProbeResourceAsync(Access(), "NOPE", default));
        var bad = await Assert.ThrowsAsync<EngineException>(() => _connector.ProbeResourceAsync(Access(), "x; DROP", default));

        Assert.Equal("INTEGRATION_RESOURCE_NOT_FOUND", missing.Code);
        Assert.Equal("INTEGRATION_RESOURCE_INVALID", bad.Code);
        Assert.DoesNotContain("TEXTO-DO-SERVIDOR", missing.Message, StringComparison.Ordinal);
        Assert.Single(_server.Bodies.Where(b => b["method"]!.GetValue<string>() == "tools/call"));
    }

    [Fact]
    public async Task Sessao_perdida_pede_para_entrar_de_novo_e_sem_acesso_nem_chama_o_servidor()
    {
        var lost = await Assert.ThrowsAsync<EngineException>(() => _connector.FetchPageAsync(Access("revogado"), Scope, new SyncCursor(null, null), default));
        Assert.Equal(IntegrationErrors.ReauthRequiredCode, lost.Code);

        _server.Requests.Clear();
        var empty = await Assert.ThrowsAsync<EngineException>(() => _connector.ProbeAsync(Access(""), default));
        Assert.Equal(IntegrationErrors.ReauthRequiredCode, empty.Code);
        Assert.Empty(_server.Requests);
    }

    [Fact]
    public async Task Resposta_sem_a_lista_de_issues_e_formato_inesperado()
    {
        var odd = new McpOddData();
        var connector = new JiraConnector(new ConnectorClient(_data, _clock), _clock, new McpClient(odd, AtlassianOAuth.Profile, _clock));

        var error = await Assert.ThrowsAsync<EngineException>(() => connector.FetchPageAsync(Access(), Scope, new SyncCursor(null, null), default));

        Assert.Equal("INTEGRATION_INVALID_RESPONSE", error.Code);
    }

    [Fact]
    public async Task Sem_cliente_MCP_o_modo_oauth_diz_que_nao_esta_disponivel_e_o_modo_com_token_segue_como_antes()
    {
        var plain = new JiraConnector(new ConnectorClient(_data, _clock), _clock);

        var error = await Assert.ThrowsAsync<EngineException>(() => plain.ProbeAsync(Access(), default));

        Assert.Equal("INTEGRATION_SETTINGS_INVALID", error.Code);
    }

    // Responde a busca com um corpo sem "issues".
    private sealed class McpOddData : IOAuthTransport
    {
        private readonly FakeAtlassianMcp _inner = new();

        public async Task<ConnectorResponse> SendAsync(OAuthRequest request, CancellationToken ct)
        {
            var response = await _inner.SendAsync(request, ct);
            if (!request.JsonBody!.Contains("searchJiraIssuesUsingJql", StringComparison.Ordinal)) return response;
            var message = JsonNode.Parse(response.Body)!.AsObject();
            message["result"]!["content"]![0]!["text"] = "{\"data\":{\"total\":0}}";
            return response with { Body = message.ToJsonString() };
        }
    }
}
