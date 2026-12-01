using Mariliz.Application.Reporting;
using Sentry;

namespace Mariliz.Infrastructure.Reporting;

// Só é criado com o envio ligado e o destino entregue pelo host; qualquer falha de envio morre aqui, sem chegar ao motor.
public sealed class SentryErrorReporter : IErrorReporter, IDisposable
{
    public const string Component = "motor";

    // Prazo de sair do processo: a fila é esvaziada em pouco tempo ou perdida.
    public static readonly TimeSpan FlushTimeout = TimeSpan.FromSeconds(2);

    private readonly IDisposable _sdk;

    private SentryErrorReporter(IDisposable sdk) => _sdk = sdk;

    public static SentryErrorReporter Start(ErrorReportingSettings settings, string environment) =>
        new(SentrySdk.Init(Options(settings, environment)));

    // Configuração mínima de propósito (ADR-0012): só erros, sem desempenho, migalhas, sessões, relatórios de cliente nem anexos.
    internal static SentryOptions Options(ErrorReportingSettings settings, string environment)
    {
        var options = new SentryOptions
        {
            Dsn = settings.Dsn,
            Release = settings.Release,
            Environment = environment,
            IsGlobalModeEnabled = true,
            SendDefaultPii = false,
            IsEnvironmentUser = false,
            ServerName = string.Empty,
            TracesSampleRate = 0,
            MaxBreadcrumbs = 0,
            AutoSessionTracking = false,
            SendClientReports = false,
            CaptureFailedRequests = false,
            DisableSentryHttpMessageHandler = true,
            AttachStacktrace = false,
            EnableLogs = false,
            EnableSpotlight = false,
            ReportAssembliesMode = ReportAssembliesMode.None,
            // Nada em disco: o que não foi enviado antes de sair se perde, em vez de ficar numa pasta do usuário.
            DisableFileWrite = true,
            ShutdownTimeout = FlushTimeout,
            FlushTimeout = FlushTimeout
        };
        // As falhas do processo entram pelo gancho do motor (ErrorReportingEntry), com a mesma porta e a mesma limpeza.
        options.DisableAppDomainUnhandledExceptionCapture();
        options.DisableUnobservedTaskExceptionCapture();
        options.DisableAppDomainProcessExitFlush();
        // O SDK sempre aceita métricas; só erros saem daqui.
        options.SetBeforeSendMetric(_ => null);
        options.SetBeforeSend((report, _) => BeforeSend(report, settings, environment));
        return options;
    }

    // Se a limpeza falhar, o evento é descartado: enviar sem limpar é pior do que não enviar.
    internal static SentryEvent? BeforeSend(SentryEvent report, ErrorReportingSettings settings, string environment)
    {
        try
        {
            var clean = SentryEventScrubber.Clean(report);
            clean.Release = settings.Release;
            clean.Environment = environment;
            clean.SetTag("component", Component);
            return clean;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public void Report(Exception exception)
    {
        try
        {
            SentrySdk.CaptureException(exception);
        }
        catch (Exception)
        {
            // Relatar é um favor: a falha do envio não pode virar outra falha do motor.
        }
    }

    public void Flush(TimeSpan timeout)
    {
        try
        {
            SentrySdk.FlushAsync(timeout).GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            // Sair com a fila cheia é melhor do que não sair.
        }
    }

    public void Dispose() => _sdk.Dispose();
}
