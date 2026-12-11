using System.Text;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Repositories;

/// <param name="Source"><c>connection</c> (conexão do GitHub feita em Serviços) ou <c>cli</c> (login do gh).</param>
public sealed record GitCredential(string Source, IReadOnlyDictionary<string, string> Environment);

/// <param name="Source">De onde veio a credencial que fez o comando funcionar; nulo se nenhuma foi usada ou nenhuma funcionou.</param>
/// <param name="Environment">O ambiente dessa credencial, para repetir em chamadas seguintes do mesmo trabalho.</param>
public sealed record CredentialedResult(ProcessResult Result, string? Source, IReadOnlyDictionary<string, string>? Environment);

/// <summary>
/// A credencial que o git usa no GitHub quando o acesso anônimo ou o da máquina não bastam. Vem das mesmas fontes que o catálogo de
/// repositórios, nesta ordem: a conexão do GitHub feita em Serviços e depois o login do <c>gh</c>. Se o servidor negar com a primeira
/// (token revogado, ou com permissão só para ler metadados), tenta a próxima. O token é lido na hora e entregue ao processo do git só
/// por variáveis de ambiente (<c>GIT_CONFIG_*</c>), nunca por argumento, nunca em arquivo, nunca no endereço do <c>origin</c>. Vale só
/// para <c>github.com</c>: a chave de configuração é amarrada a esse host, então o token não segue para outro servidor num redirecionamento.
/// </summary>
public sealed class GitHubGitAuth(IGitHubAccessSource? access)
{
    public const string Host = "github.com";

    public async Task<IReadOnlyList<GitCredential>> CandidatesAsync(string host, CancellationToken ct)
    {
        if (access is null || !host.Equals(Host, StringComparison.OrdinalIgnoreCase)) return [];
        var granted = await access.AcquireAllAsync(ct);
        return [.. granted.Select(item => new GitCredential(item.Source, EnvironmentOf(item.Access.Secret)))];
    }

    /// <summary>
    /// Repete, com cada credencial disponível, o comando que o servidor negou, até um funcionar ou um falhar por outro motivo (rede,
    /// tempo esgotado: trocar de credencial não ajudaria). Sem negação de acesso, ou sem credencial, devolve o resultado como veio.
    /// </summary>
    public async Task<CredentialedResult> RetryDeniedAsync(
        string host, ProcessResult denied, Func<IReadOnlyDictionary<string, string>, Task<ProcessResult>> attempt, CancellationToken ct)
    {
        if (denied.ExitCode == 0 || !IsAccessDenied(denied.StandardError)) return new CredentialedResult(denied, null, null);

        var last = denied;
        foreach (var credential in await CandidatesAsync(host, ct))
        {
            ct.ThrowIfCancellationRequested();
            last = await attempt(credential.Environment);
            if (last.ExitCode == 0) return new CredentialedResult(last, credential.Source, credential.Environment);
            if (!IsAccessDenied(last.StandardError)) break;
        }

        return new CredentialedResult(last, null, null);
    }

    public static bool IsAccessDenied(string stderr) =>
        GitFailure.ToException(stderr, RepositoryErrorCodes.CloneFailed, "").Code == RepositoryErrorCodes.AccessDenied;

    private static Dictionary<string, string> EnvironmentOf(string token)
    {
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes("x-access-token:" + token));
        return new Dictionary<string, string>
        {
            ["GIT_CONFIG_COUNT"] = "1",
            ["GIT_CONFIG_KEY_0"] = $"http.https://{Host}/.extraheader",
            ["GIT_CONFIG_VALUE_0"] = "AUTHORIZATION: basic " + basic
        };
    }
}
