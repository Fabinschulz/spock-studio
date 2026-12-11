using System.Text.RegularExpressions;
using Mariliz.Application.Execution;

namespace Mariliz.Application.Repositories;

public static class RepositoryErrorCodes
{
    public const string AccessDenied = "REPO_ACCESS_DENIED";
    public const string Unreachable = "REPO_UNREACHABLE";
    public const string Timeout = "REPO_TIMEOUT";
    public const string GitFailed = "REPO_GIT_FAILED";
    public const string GitUnavailable = "REPO_GIT_UNAVAILABLE";
    public const string NotGit = "REPO_NOT_GIT";
    public const string DirectoryMissing = "REPO_DIRECTORY_MISSING";
    public const string BaseInvalid = "REPO_BASE_INVALID";
    public const string BaseUnknown = "REPO_BASE_UNKNOWN";
    public const string BaseLocalAhead = "REPO_BASE_LOCAL_AHEAD";
    public const string ClonePathTaken = "REPO_CLONE_PATH_TAKEN";
    public const string CloneFailed = "REPO_CLONE_FAILED";
    public const string WorkspaceUnsafe = "WORKSPACE_UNSAFE_TO_DISCARD";
    public const string DiscardFailed = "WORKSPACE_DISCARD_FAILED";
    public const string WorkspaceUnknown = "WORKSPACE_UNKNOWN";
}

/// <summary>
/// Traduz o que o git escreve no erro para um motivo que a pessoa entende e uma ação. O texto cru do git nunca vai adiante: ele pode
/// trazer o endereço com credencial, o caminho do computador ou o nome de uma variável de ambiente.
/// </summary>
public static partial class GitFailure
{
    [GeneratedRegex(@"://[^/\s@]+@")]
    private static partial Regex Credential();

    public static string Scrub(string text) => Credential().Replace(text, "://");

    public static EngineException ToException(string stderr, string fallbackCode, string fallbackMessage)
    {
        var text = stderr;
        if (Has(text, "could not resolve host", "could not resolve hostname", "connection timed out", "failed to connect", "network is unreachable", "connection refused", "connection reset", "unable to access") && !Has(text, "403", "401", "authentication failed", "not found"))
            return new EngineException(RepositoryErrorCodes.Unreachable, "Não consegui falar com o servidor do repositório. Confira a conexão com a internet e tente de novo; nada foi alterado no seu computador.");
        if (Has(text, "authentication failed", "could not read username", "could not read password", "terminal prompts disabled", "permission denied", "repository not found", "returned error: 403", "returned error: 401", "invalid credentials", "access denied", "not found",
            // O git-lfs fala de outro jeito.
            "authorization error", "bad credentials", "[401]", "[403]"))
            return new EngineException(RepositoryErrorCodes.AccessDenied, "O repositório não existe ou você não tem permissão para acessá-lo. Se for privado, conecte o GitHub em Serviços ou entre no GitHub CLI (gh auth login) com uma conta que tenha acesso, e tente de novo.");
        if (Has(text, "dubious ownership"))
            return new EngineException(RepositoryErrorCodes.GitFailed, "O git recusou a pasta por ela ser de outro usuário (safe.directory); o Spock não altera essa configuração.");
        return new EngineException(fallbackCode, fallbackMessage);
    }

    private static bool Has(string text, params string[] needles) =>
        needles.Any(needle => text.Contains(needle, StringComparison.OrdinalIgnoreCase));
}
