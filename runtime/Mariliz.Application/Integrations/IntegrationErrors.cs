using Mariliz.Application.Execution;

namespace Mariliz.Application.Integrations;

// Sem texto vindo do provedor.
public static class IntegrationErrors
{
    public const string Prefix = "INTEGRATION_";
    public const string AuthFailedCode = "INTEGRATION_AUTH_FAILED";

    public static EngineException VaultUnavailable() =>
        new("CREDENTIAL_VAULT_UNAVAILABLE", "Este sistema não oferece armazenamento protegido de credenciais. A conexão não foi criada.");

    public const string CliNotSignedInCode = "INTEGRATION_CLI_NOT_SIGNED_IN";

    public static EngineException CliUnsupported() =>
        new("INTEGRATION_CLI_UNSUPPORTED", "Este provedor não se conecta pelo login de uma ferramenta de linha de comando.");

    public static EngineException CliNotInstalled() =>
        new("INTEGRATION_CLI_NOT_INSTALLED", "O GitHub CLI (gh) não foi encontrado neste computador. Instale-o em https://cli.github.com e tente de novo.");

    public static EngineException CliNotSignedIn() =>
        new(CliNotSignedInCode, "O gh não está logado no github.com. Rode «gh auth login» num terminal e tente de novo.");

    public static EngineException CliFailed() =>
        new("INTEGRATION_CLI_FAILED", "O gh não devolveu uma credencial utilizável. Confira o login com «gh auth status».");

    public static EngineException ProviderUnknown() =>
        new("INTEGRATION_PROVIDER_UNKNOWN", "Não há conector para este provedor.");

    public static EngineException SettingsInvalid(string message) => new("INTEGRATION_SETTINGS_INVALID", message);

    public static EngineException SecretRejected() =>
        new("INTEGRATION_SECRET_REJECTED", "A credencial não tem o formato esperado.");

    public static EngineException ResourceInvalid(string message) => new("INTEGRATION_RESOURCE_INVALID", message);

    public static EngineException AuthFailed() =>
        new(AuthFailedCode, "O provedor recusou a credencial. Confira se ela está correta e ainda é válida.");

    public static EngineException AuthFailed(string message) => new(AuthFailedCode, message);

    // O login por conta (OAuth) venceu ou foi revogado: só entrar de novo resolve, e nenhuma sincronização tenta sozinha outra vez.
    public const string ReauthRequiredCode = "INTEGRATION_REAUTH_REQUIRED";

    public static EngineException ReauthRequired() =>
        new(ReauthRequiredCode, "A autorização expirou ou foi revogada. Entre de novo com a conta do provedor.");

    public static EngineException OAuthDenied() =>
        new("INTEGRATION_OAUTH_DENIED", "A autorização foi recusada ou cancelada no navegador.");

    public static EngineException OAuthTimeout() =>
        new("INTEGRATION_OAUTH_TIMEOUT", "O navegador não voltou com a autorização a tempo. Tente entrar de novo.");

    public static EngineException OAuthNoSecret() =>
        new("INTEGRATION_OAUTH_NO_SECRET", "Esta conexão entra pela conta do provedor: não há credencial para trocar. Use «Entrar de novo».");

    public static EngineException OAuthUnsupported() =>
        new("INTEGRATION_OAUTH_UNSUPPORTED", "Este provedor não oferece o login com a conta.");

    public static EngineException OAuthLoginUnknown() =>
        new("INTEGRATION_OAUTH_LOGIN_UNKNOWN", "Este login já terminou ou não existe.");

    public static EngineException OAuthRejected() =>
        new("INTEGRATION_OAUTH_REJECTED", "O provedor não aceitou registrar o aplicativo para o login.");

    // O servidor aceitou a chamada e a ferramenta recusou os argumentos ou a consulta (por exemplo, um projeto que não existe).
    public const string ToolRejectedCode = "INTEGRATION_TOOL_REJECTED";

    public static EngineException ToolRejected() =>
        new(ToolRejectedCode, "O provedor recusou a consulta.");

    public static EngineException Forbidden() =>
        new("INTEGRATION_FORBIDDEN", "A credencial não tem permissão para este recurso.");

    public static EngineException Forbidden(string message) => new("INTEGRATION_FORBIDDEN", message);

    public static EngineException ResourceNotFound() =>
        new("INTEGRATION_RESOURCE_NOT_FOUND", "O recurso não existe ou a credencial não o alcança.");

    public static EngineException InvalidResponse() =>
        new("INTEGRATION_INVALID_RESPONSE", "O provedor respondeu fora do formato esperado.");

    public static EngineException Unavailable() =>
        new("INTEGRATION_UNAVAILABLE", "O provedor não respondeu. Tente de novo em alguns minutos.");

    public static EngineException RateLimited(DateTimeOffset until) =>
        new("INTEGRATION_RATE_LIMITED", $"O provedor limitou as chamadas desta credencial. Tente de novo depois de {until.UtcDateTime:HH:mm} UTC.");

    public static EngineException PublishUnavailable(string message) => new("INTEGRATION_PUBLISH_UNAVAILABLE", message);

    // O provedor recusou a escrita. Só nomes de campo voltam, nunca o texto do provedor.
    public static EngineException WriteRejected(string message) => new("INTEGRATION_WRITE_REJECTED", message);

    // A rede cortou ou o provedor falhou depois de receber o pedido: pode ter sido gravado. Quem chama não repete sozinho.
    public static EngineException WriteUncertain() =>
        new("INTEGRATION_WRITE_UNCERTAIN", "O Jira não confirmou a gravação. Confira no Jira se o item foi criado antes de publicar de novo.");

    public static EngineException ConnectionNotFound() =>
        new("CONNECTION_NOT_FOUND", "Conexão não encontrada.");

    public static EngineException ConnectionDisconnected() =>
        new("CONNECTION_DISCONNECTED", "A conexão está sem credencial. Atualize a credencial para voltar a usá-la.");

    public static EngineException ConnectionInUse() =>
        new("CONNECTION_IN_USE", "Há projetos usando esta conexão. Desvincule-os antes de removê-la.");

    public static EngineException LimitReached(string message) => new("INTEGRATION_LIMIT_REACHED", message);

    public static EngineException IntegrationNotFound() =>
        new("INTEGRATION_NOT_FOUND", "Integração não encontrada neste projeto.");

    public static EngineException AlreadyLinked() =>
        new("INTEGRATION_ALREADY_LINKED", "Este recurso já está vinculado ao projeto por esta conexão.");

    public static EngineException ScopeInvalid() =>
        new("INTEGRATION_SCOPE_INVALID", "Escolha ao menos um tipo de dado que o conector ofereça.");

    public static EngineException SyncRunning() =>
        new("INTEGRATION_SYNC_RUNNING", "Há uma sincronização em andamento nesta integração. Espere ela terminar.");
}
