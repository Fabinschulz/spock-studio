namespace Mariliz.Application.Reporting;

// O contrato com o host (ADR-0012): três variáveis de ambiente lidas na subida do processo. O destino nunca é compilado nem
// versionado: quem sabe o endereço é o host, que só o entrega quando a pessoa deixou o envio ligado.
public sealed record ErrorReportingSettings(string Dsn, string Release)
{
    public const string SwitchVariable = "SPOCK_ERROR_REPORTING";
    public const string DsnVariable = "SPOCK_SENTRY_DSN";
    public const string ReleaseVariable = "SPOCK_RELEASE";

    private const string On = "on";

    // Só `on`, exatamente, e com destino: qualquer outra coisa (ausente, vazio, `off`, `ON`, `1`) deixa o envio apagado.
    public static ErrorReportingSettings? FromEnvironment(Func<string, string?> read, string fallbackRelease)
    {
        if (read(SwitchVariable) != On) return null;

        var dsn = read(DsnVariable)?.Trim();
        if (string.IsNullOrEmpty(dsn)) return null;

        var release = read(ReleaseVariable)?.Trim();
        return new ErrorReportingSettings(dsn, string.IsNullOrEmpty(release) ? fallbackRelease : release);
    }
}
