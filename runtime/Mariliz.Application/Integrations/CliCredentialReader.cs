using Mariliz.Application.Ports;

namespace Mariliz.Application.Integrations;

// O GitHub é o único provedor que lê o login de uma ferramenta: `gh auth token` devolve o token que o gh guarda no chaveiro do
// sistema. Sem shell, com argumentos fixos; o que o gh escreve no erro nunca chega à pessoa, porque pode citar o ambiente dela.
public sealed class CliCredentialReader(IProcessRunner runner) : ICliCredentialReader
{
    public const string GitHubHost = "github.com";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public bool Supports(string provider) => provider == IntegrationProviders.GitHub;

    public async Task<string> ReadAsync(string provider, CancellationToken ct)
    {
        if (!Supports(provider)) throw IntegrationErrors.CliUnsupported();

        var result = await runner.RunAsync(
            new ProcessSpec("gh", ["auth", "token", "--hostname", GitHubHost], AppContext.BaseDirectory, Timeout), ct);

        if (result.NotFound) throw IntegrationErrors.CliNotInstalled();
        if (result.TimedOut) throw IntegrationErrors.CliFailed();

        var token = result.StandardOutput.Trim();
        if (result.ExitCode != 0 || token.Length == 0) throw IntegrationErrors.CliNotSignedIn();
        // Um token vem numa linha só e sem espaços: qualquer outra coisa não é uma credencial.
        if (token.Length is < 8 or > 512 || token.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            throw IntegrationErrors.CliFailed();
        return token;
    }
}
