using Mariliz.Application.Quality.Assessment;

namespace Mariliz.Infrastructure;

// O navegador da avaliação é um executável à parte, fora do instalador. Sem ele, a execução recusa com o motivo.
public static class BrowserDriverFactory
{
    public static IBrowserDriver Create()
    {
        var configured = Environment.GetEnvironmentVariable(ProcessBrowserDriver.AdapterVariable);
        var path = !string.IsNullOrWhiteSpace(configured)
            ? configured
            : Path.Combine(AppContext.BaseDirectory, "browser", OperatingSystem.IsWindows() ? "Mariliz.Browser.exe" : "Mariliz.Browser");
        return File.Exists(path) ? new ProcessBrowserDriver(path) : new UnavailableBrowserDriver();
    }
}
