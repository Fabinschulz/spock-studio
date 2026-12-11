using System.Text;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Repositories;

/// <summary>
/// A credencial que o git usa no GitHub quando o acesso anônimo ou o da máquina não bastam: o token do login do <c>gh</c>, lido na
/// hora e entregue ao processo do git só por variáveis de ambiente (<c>GIT_CONFIG_*</c>), nunca por argumento, nunca em arquivo,
/// nunca no endereço do <c>origin</c>. Vale só para <c>github.com</c>: a chave de configuração é amarrada a esse host, então o
/// token não segue para outro servidor num redirecionamento.
/// </summary>
public sealed class GitHubGitAuth(ICliCredentialReader? cli)
{
    public const string Host = "github.com";

    public bool Available => cli?.Supports(IntegrationProviders.GitHub) == true;

    public async Task<IReadOnlyDictionary<string, string>?> EnvironmentAsync(string host, CancellationToken ct)
    {
        if (!Available || !host.Equals(Host, StringComparison.OrdinalIgnoreCase)) return null;
        string token;
        try
        {
            token = await cli!.ReadAsync(IntegrationProviders.GitHub, ct);
        }
        catch (EngineException)
        {
            // gh ausente, sem login ou com defeito: o chamador segue sem credencial e explica o acesso negado.
            return null;
        }

        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes("x-access-token:" + token));
        return new Dictionary<string, string>
        {
            ["GIT_CONFIG_COUNT"] = "1",
            ["GIT_CONFIG_KEY_0"] = $"http.https://{Host}/.extraheader",
            ["GIT_CONFIG_VALUE_0"] = "AUTHORIZATION: basic " + basic
        };
    }
}
