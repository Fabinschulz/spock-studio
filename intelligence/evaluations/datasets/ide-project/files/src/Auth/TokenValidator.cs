namespace Shop.Auth;

// Valida o token JWT de cada requisição: assinatura, expiração (tolerância de 30 segundos) e a audiência "shop-api".
public sealed class TokenValidator(TokenValidationParameters parameters)
{
    public ClaimsPrincipal? Validate(string bearer)
    {
        var token = bearer.StartsWith("Bearer ", StringComparison.Ordinal) ? bearer[7..] : bearer;
        try
        {
            return new JwtSecurityTokenHandler().ValidateToken(token, parameters, out _);
        }
        catch (SecurityTokenException)
        {
            return null;
        }
    }
}
