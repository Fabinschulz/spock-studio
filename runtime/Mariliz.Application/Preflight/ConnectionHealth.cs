using System.Text.Json.Serialization;
using Mariliz.Application.Cloud;
using Mariliz.Application.Integrations;
using Mariliz.Application.Models;

namespace Mariliz.Application.Preflight;

public static class ConnectionHealthStates
{
    /// <summary>A conexão respondeu na última conferência ou sincronização.</summary>
    public const string Ok = "ok";

    /// <summary>A última chamada falhou: o motivo diz se é credencial, permissão, limite ou o provedor.</summary>
    public const string Attention = "attention";

    /// <summary>Sem credencial: os dados já sincronizados continuam, sem chamadas novas.</summary>
    public const string Disconnected = "disconnected";
}

/// <summary>
/// O estado de uma conexão como a pessoa precisa ouvir: não "erro", mas qual erro e o que fazer. É a regra única de "esta conexão
/// serve?" para serviços, nuvem e modelos: a lista de conexões, os fatos do Boot, a pré-checagem e o passo de ferramentas do
/// começo da Home. Nos serviços, o motivo e o texto são os mesmos da pré-checagem (<see cref="PreflightProbes.ReasonOf"/> e
/// <see cref="PreflightText"/>); nuvem e modelos usam os mesmos motivos. A mensagem que o provedor mandou nunca entra aqui.
/// </summary>
/// <param name="Reason">Um de <see cref="PreflightReasons"/>; nulo quando a conexão está bem ou o erro não é de integração.</param>
/// <param name="Label">Curto, para o selo da conexão.</param>
/// <param name="Message">O que aconteceu; nulo quando está bem.</param>
/// <param name="Fix">O que fazer; nulo quando está bem.</param>
public sealed record ConnectionHealth(string State, string? Reason, string Label, string? Message, string? Fix)
{
    private static readonly ConnectionHealth Healthy = new(ConnectionHealthStates.Ok, null, "Conectada", null, null);

    [JsonIgnore]
    public bool Usable => State == ConnectionHealthStates.Ok;

    public static ConnectionHealth Of(IntegrationConnection connection) => connection.Status switch
    {
        ConnectionStatus.Connected => Healthy,
        ConnectionStatus.Disconnected => Explained(connection, ConnectionHealthStates.Disconnected, PreflightReasons.NotConnected),
        _ => connection.LastError is { } error && PreflightProbes.ReasonOf(error.Code) is { } found
            ? Explained(connection, ConnectionHealthStates.Attention, found.Reason)
            : new ConnectionHealth(ConnectionHealthStates.Attention, null, "Com erro", "A última chamada à conexão falhou.",
                "Teste a conexão em Serviços.")
    };

    private const string CheckNetwork = "Confira a conexão com a internet, ou o proxy da empresa, e tente de novo.";
    private const string RetryLater = "Tente de novo em instantes. Se continuar, o problema está no provedor, não na sua credencial.";
    private const string CloudScreen = "Conexões › Nuvem";
    private const string ModelScreen = "Conexões › Modelos de IA";

    /// <summary>
    /// A nuvem já guarda o motivo no próprio estado. Para "sem credencial" e "vencida", o que fazer é o texto que o conector
    /// montou para aquele provedor (como <c>aws sso login</c> e o perfil configurado): é do Spock, nunca do provedor.
    /// </summary>
    public static ConnectionHealth Of(CloudConnection connection) => connection.Status switch
    {
        CloudConnectionStatus.Connected => Healthy,
        CloudConnectionStatus.NotAuthenticated => new(ConnectionHealthStates.Disconnected, PreflightReasons.NotConnected, "Sem credencial",
            "Este computador não está autenticado na conta de nuvem.",
            connection.LastError?.Message ?? $"Entre na conta de nuvem por este computador e valide a conexão em {CloudScreen}."),
        CloudConnectionStatus.Expired => new(ConnectionHealthStates.Attention, PreflightReasons.CredentialExpired, "Autenticação expirada",
            "As credenciais da nuvem venceram.",
            connection.LastError?.Message ?? $"Entre de novo na conta de nuvem e valide a conexão em {CloudScreen}."),
        CloudConnectionStatus.InvalidIdentity => new(ConnectionHealthStates.Attention, PreflightReasons.SettingsInvalid, "Configuração incompleta",
            "A nuvem não reconheceu a identidade configurada.",
            $"Confira o perfil, a conta ou o tenant da conexão em {CloudScreen}."),
        CloudConnectionStatus.InvalidRegion => new(ConnectionHealthStates.Attention, PreflightReasons.SettingsInvalid, "Configuração incompleta",
            "A região configurada não existe ou não está habilitada.",
            $"Corrija a região da conexão em {CloudScreen}."),
        CloudConnectionStatus.PermissionDenied => new(ConnectionHealthStates.Attention, PreflightReasons.PermissionDenied, "Sem permissão",
            "A identidade entrou, mas não tem permissão para as leituras.",
            $"Peça a quem administra a conta que libere a leitura. A verificação em {CloudScreen} mostra quais faltam."),
        _ => new(ConnectionHealthStates.Attention, PreflightReasons.ProviderUnavailable, "Provedor fora do ar",
            "A nuvem não respondeu.", CheckNetwork)
    };

    /// <summary>
    /// Um provedor de modelo pelo resultado do último teste da chave. Sem chave ele está desconectado; chave guardada que ninguém
    /// testou pede atenção, porque ainda não se sabe se o provedor a aceita.
    /// </summary>
    public static ConnectionHealth Of(ProviderConnection provider)
    {
        if (!provider.Configured)
            return new(ConnectionHealthStates.Disconnected, PreflightReasons.NotConnected, "Sem chave",
                "Este provedor não tem chave de API.", $"Cole a chave do provedor em {ModelScreen}.");
        return provider.Status switch
        {
            "connected" => Healthy,
            "untested" => new(ConnectionHealthStates.Attention, PreflightReasons.Untested, "Não testada",
                "A chave está guardada, mas ainda não foi testada com o provedor.", $"Use «Testar» no provedor, em {ModelScreen}."),
            _ => ModelFailure(provider.LastError?.Code)
        };
    }

    private static ConnectionHealth ModelFailure(string? code) => code switch
    {
        "MODEL_AUTH_FAILED" => new(ConnectionHealthStates.Attention, PreflightReasons.CredentialRejected, "Chave recusada",
            "O provedor recusou a chave de API: ela foi apagada, venceu ou foi copiada pela metade.",
            $"Crie outra chave no site do provedor e salve em {ModelScreen}."),
        "MODEL_RATE_LIMITED" => new(ConnectionHealthStates.Attention, PreflightReasons.RateLimited, "Limite de chamadas",
            "O provedor pediu uma pausa: o limite da chave foi atingido.",
            "Espere alguns minutos, ou confira o limite da chave no site do provedor."),
        "MODEL_UNAVAILABLE" => new(ConnectionHealthStates.Attention, PreflightReasons.ProviderUnavailable, "Provedor fora do ar",
            "O provedor de IA não respondeu.", CheckNetwork),
        "MODEL_OVERLOADED" => new(ConnectionHealthStates.Attention, PreflightReasons.ProviderUnavailable, "Provedor sobrecarregado",
            "O provedor de IA está sobrecarregado.", RetryLater),
        "MODEL_TIMEOUT" => new(ConnectionHealthStates.Attention, PreflightReasons.Timeout, "Sem resposta no prazo",
            "O provedor de IA demorou demais para responder.", RetryLater),
        "MODEL_INVALID_RESPONSE" => new(ConnectionHealthStates.Attention, PreflightReasons.InvalidResponse, "Resposta inesperada",
            "O provedor respondeu de um jeito que o Spock não entendeu.", $"Teste de novo em {ModelScreen}."),
        _ => new(ConnectionHealthStates.Attention, null, "Com erro", "O último teste da chave falhou.", $"Teste a chave de novo em {ModelScreen}.")
    };

    private static ConnectionHealth Explained(IntegrationConnection connection, string state, string reason)
    {
        var capability = connection.Provider == IntegrationProviders.Jira ? PreflightCapabilities.JiraConnected : PreflightCapabilities.GitConnected;
        var text = PreflightText.Explain(capability, reason);
        return new ConnectionHealth(state, reason, LabelOf(reason), text.Message, FixFor(connection, reason) ?? text.Fix);
    }

    // Quem entrou pela conta ou pelo login do gh não tem token para colar: o caminho de volta é entrar de novo.
    private static string? FixFor(IntegrationConnection connection, string reason)
    {
        if (reason is not (PreflightReasons.CredentialRejected or PreflightReasons.NotConnected)) return null;
        return connection.CredentialSource switch
        {
            CredentialSources.OAuth => "Use «Entrar de novo» na conexão, em Serviços, e autorize a conta outra vez.",
            CredentialSources.Cli => "Entre de novo no gh (gh auth login) e teste a conexão em Serviços.",
            _ => null
        };
    }

    private static string LabelOf(string reason) => reason switch
    {
        PreflightReasons.CredentialRejected => "Credencial recusada",
        PreflightReasons.PermissionDenied => "Sem permissão",
        PreflightReasons.NotFound => "Recurso não encontrado",
        PreflightReasons.NotConnected => "Sem credencial",
        PreflightReasons.RateLimited => "Limite de chamadas",
        PreflightReasons.ProviderUnavailable => "Provedor fora do ar",
        _ => "Resposta inesperada"
    };
}
