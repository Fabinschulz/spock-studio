namespace Mariliz.Application.Integrations;

// Um conector que também atende por login com a conta do provedor. Interface à parte de propósito: o modo de acesso `oauth` só
// nasce de NormalizeOAuthSettings, nunca de NormalizeSettings, então uma credencial colada não vira uma conexão que o motor trata
// como login.
public interface IOAuthConnector : IIntegrationConnector
{
    OAuthProfile OAuthProfile { get; }

    // Recusa com INTEGRATION_SETTINGS_INVALID. Devolve as configurações da conexão por login, que já levam o modo de acesso.
    IReadOnlyDictionary<string, string> NormalizeOAuthSettings(IReadOnlyDictionary<string, string> settings);
}
