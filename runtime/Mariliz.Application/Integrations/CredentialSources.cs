namespace Mariliz.Application.Integrations;

// De onde vem a credencial de uma conexão: colada pela pessoa e guardada no cofre, o login de uma ferramenta de linha de comando,
// ou o login com a conta do provedor (uma sessão renovável, também no cofre).
public static class CredentialSources
{
    public const string Token = "token";
    public const string Cli = "cli";
    public const string OAuth = "oauth";

    /// <summary>As fontes que `connection.create` aceita. O login com a conta nasce de `connection.oauth.begin`, nunca de uma credencial enviada.</summary>
    public static bool IsKnown(string source) => source is Token or Cli;

    /// <summary>Se a credencial da conexão fica no cofre do sistema.</summary>
    public static bool UsesVault(string source) => source is Token or OAuth;
}
