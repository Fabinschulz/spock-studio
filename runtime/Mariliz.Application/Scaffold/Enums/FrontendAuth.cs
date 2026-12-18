namespace Mariliz.Application.Scaffold;

/// <summary>
/// Como o frontend se autentica na API que chama. O esqueleto só gera a camada que o contrato pede: sem declaração, não há
/// renovação de sessão nem interceptor de 401, porque uma camada de sessão num contrato de chave em cabeçalho engana quem lê.
/// </summary>
internal enum FrontendAuthKind
{
    /// <summary>Há um sistema existente, mas ninguém declarou como ele autentica.</summary>
    Undeclared,
    /// <summary>Sem API a chamar ou contrato sem autenticação.</summary>
    Anonymous,
    /// <summary>Sessão por cookie httpOnly com renovação única do token no 401.</summary>
    Session,
    /// <summary>Chave de API em um cabeçalho (securitySchemes do tipo apiKey), sem renovação.</summary>
    ApiKeyHeader
}

internal readonly record struct FrontendAuth(FrontendAuthKind Kind, string? Header = null)
{
    public bool HasInterceptor => Kind is FrontendAuthKind.Session or FrontendAuthKind.ApiKeyHeader;
}
