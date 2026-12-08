namespace Mariliz.Application.Cloud;

public enum CloudConnectionStatus
{
    Connected,

    // Aguardando autenticação: o SDK não achou credencial onde a procura.
    NotAuthenticated,

    Expired,

    InvalidIdentity,

    PermissionDenied,

    InvalidRegion,

    Unavailable
}
