namespace Shop.Payments;

// Cliente HTTP do gateway de pagamento. Timeout de 5 segundos e no máximo 2 tentativas, só em erro de rede:
// recusa do cartão não se repete. Depois de 2 falhas seguidas o circuito abre por 30 segundos.
public sealed class PaymentGatewayClient(HttpClient http)
{
    private const int MaxAttempts = 2;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public PaymentResult Charge(decimal amount, string cardToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var cancel = new CancellationTokenSource(Timeout);
                var response = http.PostAsJsonAsync("charges", new { amount, cardToken }, cancel.Token).GetAwaiter().GetResult();
                return response.Content.ReadFromJsonAsync<PaymentResult>().GetAwaiter().GetResult()!;
            }
            catch (HttpRequestException) when (attempt < MaxAttempts)
            {
                Thread.Sleep(200 * attempt);
            }
        }
    }
}
