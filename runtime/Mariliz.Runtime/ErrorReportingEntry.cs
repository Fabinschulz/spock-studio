using Mariliz.Application;
using Mariliz.Application.Reporting;
using Mariliz.Infrastructure.Reporting;

namespace Mariliz.Runtime;

// Liga o envio de relatórios de erro só quando o host pediu (ADR-0012). Sem `SPOCK_ERROR_REPORTING=on` e `SPOCK_SENTRY_DSN`, nada
// aqui roda: nenhum SDK é iniciado, nenhum gancho é registrado e nenhuma conexão é aberta.
internal static class ErrorReportingEntry
{
#if DEBUG
    private const string BuildEnvironment = "development";
#else
    private const string BuildEnvironment = "production";
#endif

    public static IErrorReporter Start(Func<string, string?> readVariable)
    {
        var settings = ErrorReportingSettings.FromEnvironment(readVariable, BuildInfo.Version);
        if (settings is null) return NullErrorReporter.Instance;

        try
        {
            var reporter = SentryErrorReporter.Start(settings, BuildEnvironment);
            HookProcessFailures(reporter);
            return reporter;
        }
        catch (Exception)
        {
            // Só a existência da falha: a mensagem poderia trazer o endereço de destino.
            Console.Error.WriteLine("Envio de relatórios de erro indisponível; o motor segue sem ele.");
            return NullErrorReporter.Instance;
        }
    }

    private static void HookProcessFailures(IErrorReporter reporter)
    {
        // O processo está caindo: a fila é esvaziada aqui, porque depois não haverá outra chance.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception exception) reporter.Report(exception);
            reporter.Flush(SentryErrorReporter.FlushTimeout);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            // Tarefa solta que foi cancelada ou perdeu a rede não é defeito do motor.
            foreach (var inner in e.Exception.Flatten().InnerExceptions.Where(UnexpectedFailures.IsUnexpected)) reporter.Report(inner);
        };
    }
}
