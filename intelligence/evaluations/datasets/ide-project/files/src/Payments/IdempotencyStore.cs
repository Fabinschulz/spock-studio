namespace Shop.Payments;

// Guarda o resultado de cada cobrança pela chave enviada pelo cliente. A chave vale por 24 horas.
public sealed class IdempotencyStore
{
    private readonly Dictionary<string, (PaymentResult Result, DateTime AtUtc)> _seen = [];

    public bool TryGet(string key, out PaymentResult result)
    {
        if (_seen.TryGetValue(key, out var found) && DateTime.UtcNow - found.AtUtc < TimeSpan.FromHours(24))
        {
            result = found.Result;
            return true;
        }
        result = null!;
        return false;
    }

    public void Remember(string key, PaymentResult result) => _seen[key] = (result, DateTime.UtcNow);
}
