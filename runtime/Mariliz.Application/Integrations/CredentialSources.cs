namespace Mariliz.Application.Integrations;

// De onde vem a credencial de uma conexão: colada pela pessoa e guardada no cofre, ou o login de uma ferramenta de linha de comando.
public static class CredentialSources
{
    public const string Token = "token";
    public const string Cli = "cli";

    public static bool IsKnown(string source) => source is Token or Cli;
}
