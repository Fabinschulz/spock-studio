namespace Mariliz.Application.Reporting;

// O estado de fábrica: sem as variáveis do host o envio não existe, e este é o que o resto do motor enxerga.
public sealed class NullErrorReporter : IErrorReporter
{
    public static NullErrorReporter Instance { get; } = new();

    private NullErrorReporter()
    {
    }

    public void Report(Exception exception)
    {
    }

    public void Flush(TimeSpan timeout)
    {
    }
}
