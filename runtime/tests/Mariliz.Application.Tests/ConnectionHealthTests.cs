using System.Text.Json.Nodes;
using Mariliz.Application.Boot;
using Mariliz.Application.Conversation;
using Mariliz.Application.Integrations;
using Mariliz.Application.Preflight;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// L9 e L10: "com erro" vira o motivo (credencial, permissão, limite) com o que fazer, e é a mesma regra para a lista de conexões,
// os fatos do Boot, a pré-checagem e o passo de ferramentas do começo da Home.
public class ConnectionHealthTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private static IntegrationConnection Connection(ConnectionStatus status, string? errorCode = null, string provider = IntegrationProviders.GitHub,
        string source = CredentialSources.Token) =>
        new("conn-1", provider, "Fonte", "octo", status, [], new Dictionary<string, string>(), Now, Now, null,
            errorCode is null ? null : new IntegrationError(errorCode, "Bad credentials (texto do provedor)", Now), "1", source);

    [Fact]
    public void Conectada_serve_e_nao_explica_nada()
    {
        var health = ConnectionHealth.Of(Connection(ConnectionStatus.Connected));

        Assert.True(health.Usable);
        Assert.Equal(ConnectionHealthStates.Ok, health.State);
        Assert.Null(health.Message);
    }

    [Theory]
    [InlineData(IntegrationErrors.AuthFailedCode, PreflightReasons.CredentialRejected, "Credencial recusada")]
    [InlineData(IntegrationErrors.ReauthRequiredCode, PreflightReasons.CredentialRejected, "Credencial recusada")]
    [InlineData("INTEGRATION_FORBIDDEN", PreflightReasons.PermissionDenied, "Sem permissão")]
    [InlineData("INTEGRATION_RATE_LIMITED", PreflightReasons.RateLimited, "Limite de chamadas")]
    [InlineData("INTEGRATION_UNAVAILABLE", PreflightReasons.ProviderUnavailable, "Provedor fora do ar")]
    public void Com_erro_diz_o_motivo_da_pre_checagem_e_o_que_fazer(string code, string reason, string label)
    {
        var health = ConnectionHealth.Of(Connection(ConnectionStatus.Error, code));

        Assert.False(health.Usable);
        Assert.Equal(ConnectionHealthStates.Attention, health.State);
        Assert.Equal(reason, health.Reason);
        Assert.Equal(label, health.Label);
        Assert.NotNull(health.Fix);
        // O texto é do Spock: a mensagem que o provedor mandou não passa.
        Assert.DoesNotContain("Bad credentials", health.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Erro_que_nao_e_de_integracao_pede_atencao_sem_inventar_motivo()
    {
        var health = ConnectionHealth.Of(Connection(ConnectionStatus.Error, "INTERNAL_ERROR"));

        Assert.Equal(ConnectionHealthStates.Attention, health.State);
        Assert.Null(health.Reason);
        Assert.Equal("Com erro", health.Label);
    }

    [Fact]
    public void Sem_credencial_diz_que_os_dados_ficam_e_como_voltar()
    {
        var health = ConnectionHealth.Of(Connection(ConnectionStatus.Disconnected));

        Assert.Equal(ConnectionHealthStates.Disconnected, health.State);
        Assert.Equal(PreflightReasons.NotConnected, health.Reason);
        Assert.Equal("Sem credencial", health.Label);
    }

    [Fact]
    public void Quem_entrou_pela_conta_ou_pelo_gh_ouve_entrar_de_novo_e_nao_colar_token()
    {
        var oauth = ConnectionHealth.Of(Connection(ConnectionStatus.Error, IntegrationErrors.ReauthRequiredCode, IntegrationProviders.Jira, CredentialSources.OAuth));
        var cli = ConnectionHealth.Of(Connection(ConnectionStatus.Error, IntegrationErrors.AuthFailedCode, source: CredentialSources.Cli));
        var token = ConnectionHealth.Of(Connection(ConnectionStatus.Error, IntegrationErrors.AuthFailedCode));

        Assert.Contains("Entrar de novo", oauth.Fix, StringComparison.Ordinal);
        Assert.Contains("gh auth login", cli.Fix, StringComparison.Ordinal);
        Assert.Contains("Atualize a credencial", token.Fix, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pre_checagem_e_a_conexao_chamam_a_falha_pelo_mesmo_nome()
    {
        foreach (var code in new[] { IntegrationErrors.AuthFailedCode, "INTEGRATION_FORBIDDEN", "INTEGRATION_RATE_LIMITED", "CONNECTION_DISCONNECTED" })
        {
            var finding = PreflightProbes.FindingOf(PreflightCapabilities.GitConnected, new Mariliz.Application.Execution.EngineException(code, "x"));
            Assert.Equal(PreflightProbes.ReasonOf(code)!.Value.Reason, finding!.Reason);
        }
    }

    // Pelo caminho de verdade: a credencial deixa de valer, "Testar conexão" marca o erro, e a lista, o Boot e a conversa contam igual.
    [Fact]
    public async Task Credencial_recusada_aparece_na_lista_nos_fatos_do_Boot_e_no_que_o_modelo_le()
    {
        using var h = new IntegrationHarness();
        var integration = await h.LinkGitHubAsync();
        h.Transport.Handler = _ => new ConnectorResponse(401, FakeConnectorTransport.Headers(), "{\"message\":\"Bad credentials\"}");
        await h.Hub.Connections.TestAsync(integration.ConnectionId, CancellationToken.None);

        var listed = h.Request("connection.list", [])["result"]!["connections"]!.AsArray().Single()!["health"]!;
        var registry = new CapabilityRegistry();
        var facts = new BootFactsProbe(h.Workspace, integrations: h.Hub).Read(h.ProjectId, new HashSet<string>(registry.All.SelectMany(capability => capability.Methods)));

        Assert.Equal("attention", listed["state"]!.GetValue<string>());
        Assert.Equal(PreflightReasons.CredentialRejected, listed["reason"]!.GetValue<string>());
        Assert.DoesNotContain("Bad credentials", listed.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(0, facts.ConnectedIntegrations);
        Assert.Equal(1, facts.IntegrationLinks);
        var issue = Assert.Single(facts.SourceIssues);
        Assert.Equal(PreflightReasons.CredentialRejected, issue.Health.Reason);

        var content = ConversationTurnService.ToolContent(registry.Find("management.open_items")!, new CapabilitySummary("2 tarefas abertas.", []),
            new JsonObject(), facts);
        Assert.Contains("Aviso: GitHub deste projeto: O provedor recusou a credencial", content, StringComparison.Ordinal);
        Assert.Contains("última sincronização", content, StringComparison.Ordinal);
    }

    [Fact]
    public void O_Boot_responde_com_o_que_ja_foi_sincronizado_e_diz_por_que_pode_estar_velho()
    {
        var registry = new CapabilityRegistry();
        var issue = new LinkedSourceIssue(IntegrationProviders.Jira,
            ConnectionHealth.Of(Connection(ConnectionStatus.Error, "INTEGRATION_FORBIDDEN", IntegrationProviders.Jira)));
        var facts = new BootFacts("p-1", true, "loja", new HashSet<string>(registry.All.SelectMany(capability => capability.Methods)), true, 1, 1, 0, true,
            Now, [], LinkedSourceIssues: [issue]);
        var intent = new IntentResult(IntentResolution.Resolved, "management.open_items", "text", "management", [], null, "minhas tarefas");
        var record = new BootRecord { Mode = BootMode.Request, Autonomy = AutonomyLevel.Preparation, Intent = intent };
        var other = new BootRecord { Mode = BootMode.Request, Autonomy = AutonomyLevel.Preparation,
            Intent = intent with { CapabilityId = "platform.runs" } };

        var tasks = BootResults.Build(record, facts, registry, null, null, null);
        var runs = BootResults.Build(other, facts, registry, null, null, null);

        var problem = Assert.Single(tasks.Problems);
        Assert.StartsWith("Jira deste projeto: A credencial não tem permissão para esta leitura no Jira.", problem, StringComparison.Ordinal);
        Assert.EndsWith("Mostro o que já foi sincronizado.", problem, StringComparison.Ordinal);
        // O que não lê as fontes do projeto não ganha o aviso.
        Assert.Empty(runs.Problems);
    }
}
