namespace Shop.Infra;

// Mascara CPF, e-mail e cartão antes de qualquer linha chegar ao log. Todo código que registra dado de cliente passa por aqui.
public sealed partial class LogRedactor
{
    public string Mask(string text) => Card().Replace(Email().Replace(Cpf().Replace(text, "***.***.***-**"), "***@***"), "**** **** **** ****");

    [GeneratedRegex(@"\d{3}\.\d{3}\.\d{3}-\d{2}")]
    private static partial Regex Cpf();

    [GeneratedRegex(@"[\w.+-]+@[\w-]+\.[\w.]+")]
    private static partial Regex Email();

    [GeneratedRegex(@"\b(?:\d[ -]?){13,16}\b")]
    private static partial Regex Card();
}
