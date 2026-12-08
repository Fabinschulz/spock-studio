using Mariliz.Application.Quality.Assessment;

namespace Mariliz.Infrastructure;

// O componente de navegador ainda não existe neste motor. Enquanto não houver, a execução recusa com o motivo, em vez de fingir
// que rodou.
public sealed class UnavailableBrowserDriver : IBrowserDriver
{
    public BrowserAvailability Availability() => new(false, "O componente de navegador não está neste computador. Ele não vem no instalador: veja docs/quality/AVALIACAO_DO_SISTEMA.md.");

    public Task<IBrowserSession> OpenAsync(BrowserLaunch launch, CancellationToken ct) => throw new BrowserDriverException(ExecutionCodes.BrowserUnavailable);
}
