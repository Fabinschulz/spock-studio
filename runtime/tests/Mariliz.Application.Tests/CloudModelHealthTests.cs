using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Cloud;
using Mariliz.Application.Integrations;
using Mariliz.Application.Models;
using Mariliz.Application.Preflight;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// O estado fino da fatia 5 vale também para nuvem e modelos: o motor diz o motivo, o selo e o que fazer, e a tela só mostra.
public class CloudModelHealthTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private static CloudConnection Cloud(CloudConnectionStatus status, CloudError? error = null) =>
        new("cloud-1", "aws", "AWS dev", new CloudSettings("profile", new Dictionary<string, string> { ["profile"] = "dev" }), status, null, [], Now, Now,
            error, "1");

    private static ProviderConnection Provider(bool configured, string status, string? errorCode = null) =>
        new("openai", "OpenAI", configured, true, status, configured ? "vault" : null, Now,
            errorCode is null ? null : new ModelCheckError(errorCode, "Incorrect API key provided: sk-... (texto do provedor)", Now), "gpt", []);

    [Theory]
    [InlineData(CloudConnectionStatus.Connected, ConnectionHealthStates.Ok, null, "Conectada")]
    [InlineData(CloudConnectionStatus.NotAuthenticated, ConnectionHealthStates.Disconnected, PreflightReasons.NotConnected, "Sem credencial")]
    [InlineData(CloudConnectionStatus.Expired, ConnectionHealthStates.Attention, PreflightReasons.CredentialExpired, "Autenticação expirada")]
    [InlineData(CloudConnectionStatus.InvalidIdentity, ConnectionHealthStates.Attention, PreflightReasons.SettingsInvalid, "Configuração incompleta")]
    [InlineData(CloudConnectionStatus.InvalidRegion, ConnectionHealthStates.Attention, PreflightReasons.SettingsInvalid, "Configuração incompleta")]
    [InlineData(CloudConnectionStatus.PermissionDenied, ConnectionHealthStates.Attention, PreflightReasons.PermissionDenied, "Sem permissão")]
    [InlineData(CloudConnectionStatus.Unavailable, ConnectionHealthStates.Attention, PreflightReasons.ProviderUnavailable, "Provedor fora do ar")]
    public void Cada_estado_da_nuvem_vira_motivo_selo_e_o_que_fazer(CloudConnectionStatus status, string state, string? reason, string label)
    {
        var health = ConnectionHealth.Of(Cloud(status));

        Assert.Equal((state, reason, label), (health.State, health.Reason, health.Label));
        Assert.Equal(status == CloudConnectionStatus.Connected, health.Usable);
        if (!health.Usable) Assert.False(string.IsNullOrEmpty(health.Fix));
    }

    [Fact]
    public void Sem_credencial_na_nuvem_o_que_fazer_e_o_comando_que_o_conector_montou_para_aquele_provedor()
    {
        var hint = "Não há credencial onde o SDK do provedor procura. Rode aws sso login --profile dev e valide de novo.";
        var health = ConnectionHealth.Of(Cloud(CloudConnectionStatus.NotAuthenticated, new CloudError(CloudErrors.NotAuthenticatedCode, hint, Now)));

        Assert.Equal("Este computador não está autenticado na conta de nuvem.", health.Message);
        Assert.Equal(hint, health.Fix);
    }

    [Fact]
    public void Modelo_sem_chave_esta_desconectado_e_chave_nunca_testada_pede_atencao()
    {
        var none = ConnectionHealth.Of(Provider(false, "none"));
        var untested = ConnectionHealth.Of(Provider(true, "untested"));
        var connected = ConnectionHealth.Of(Provider(true, "connected"));

        Assert.Equal((ConnectionHealthStates.Disconnected, "Sem chave"), (none.State, none.Label));
        Assert.Equal((ConnectionHealthStates.Attention, PreflightReasons.Untested, "Não testada"), (untested.State, untested.Reason, untested.Label));
        Assert.True(connected.Usable);
    }

    [Theory]
    [InlineData("MODEL_AUTH_FAILED", PreflightReasons.CredentialRejected, "Chave recusada")]
    [InlineData("MODEL_RATE_LIMITED", PreflightReasons.RateLimited, "Limite de chamadas")]
    [InlineData("MODEL_UNAVAILABLE", PreflightReasons.ProviderUnavailable, "Provedor fora do ar")]
    [InlineData("MODEL_OVERLOADED", PreflightReasons.ProviderUnavailable, "Provedor sobrecarregado")]
    [InlineData("MODEL_TIMEOUT", PreflightReasons.Timeout, "Sem resposta no prazo")]
    [InlineData("MODEL_INVALID_RESPONSE", PreflightReasons.InvalidResponse, "Resposta inesperada")]
    [InlineData("MODEL_SOMETHING_NEW", null, "Com erro")]
    public void Cada_falha_do_teste_da_chave_vira_motivo_e_nunca_repete_o_texto_do_provedor(string code, string? reason, string label)
    {
        var health = ConnectionHealth.Of(Provider(true, "error", code));

        Assert.Equal((ConnectionHealthStates.Attention, reason, label), (health.State, health.Reason, health.Label));
        Assert.DoesNotContain("texto do provedor", health.Message + health.Fix, StringComparison.Ordinal);
    }

    [Fact]
    public void A_resposta_do_modelo_leva_o_estado_em_cada_provedor()
    {
        var json = IntegrationJson.Node(new ModelConnection(true, "openai", [Provider(true, "error", "MODEL_AUTH_FAILED")], [], []))!;

        var health = json["providers"]![0]!["health"]!;
        Assert.Equal("attention", health["state"]!.GetValue<string>());
        Assert.Equal(PreflightReasons.CredentialRejected, health["reason"]!.GetValue<string>());
    }

    // A fixture de nuvem foi escrita à mão: o estado nela tem de ser o que o motor calcula, ou a tela testa contra outra regra.
    [Fact]
    public void A_fixture_de_conexoes_de_nuvem_traz_o_estado_que_o_motor_calcula()
    {
        var path = ContractFiles.Path_("fixtures", "cloud", "connections.json");
        var fixture = JsonNode.Parse(File.ReadAllText(path))!;
        foreach (var node in fixture["connections"]!.AsArray())
        {
            var connection = node.Deserialize<CloudConnection>(IntegrationJson.Options)!;
            node!.AsObject()["health"] = IntegrationJson.Node(ConnectionHealth.Of(connection));
        }

        var pretty = fixture.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping })
            .ReplaceLineEndings("\n");
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1")
        {
            File.WriteAllText(path, pretty + "\n");
            return;
        }

        Assert.True(pretty == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            "O estado em contracts/fixtures/cloud/connections.json não é o do motor. Regenere com MARILIZ_UPDATE_GOLDEN=1.");
    }
}
