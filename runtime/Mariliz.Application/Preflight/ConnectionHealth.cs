using System.Text.Json.Serialization;
using Mariliz.Application.Integrations;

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
/// serve?" para a lista de conexões, os fatos do Boot, a pré-checagem e o passo de ferramentas do começo da Home. O motivo e o
/// texto são os mesmos da pré-checagem (<see cref="PreflightProbes.ReasonOf"/> e <see cref="PreflightText"/>); a mensagem que o
/// provedor mandou nunca entra aqui.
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
