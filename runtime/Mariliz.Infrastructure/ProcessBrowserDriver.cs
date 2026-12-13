using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Mariliz.Application.Integrations;
using Mariliz.Application.Quality.Assessment;

namespace Mariliz.Infrastructure;

/// <summary>
/// O navegador da avaliação como um processo à parte (<c>Mariliz.Browser</c>), com um pedido e uma resposta por linha JSON no cano.
/// O motor não carrega o Playwright. Cancelar um passo mata o processo, e com ele a sessão: o cancelamento do motor é duro, o
/// prazo do passo é do navegador. O processo herda o ambiente do motor sem as variáveis com cara de segredo.
/// </summary>
public sealed class ProcessBrowserDriver(string adapterPath) : IBrowserDriver
{
    public const string AdapterVariable = "MARILIZ_BROWSER_ADAPTER";
    private static readonly TimeSpan CloseWait = TimeSpan.FromSeconds(5);

    public BrowserAvailability Availability() => File.Exists(adapterPath)
        ? new BrowserAvailability(true, null)
        : new BrowserAvailability(false, "O componente de navegador não está neste computador. Ele não vem no instalador: veja docs/quality/AVALIACAO_DO_SISTEMA.md.");

    public async Task<IBrowserSession> OpenAsync(BrowserLaunch launch, CancellationToken ct)
    {
        if (!File.Exists(adapterPath)) throw new BrowserDriverException(ExecutionCodes.BrowserUnavailable);
        var channel = Channel.Start(adapterPath);
        try
        {
            var wire = new WireLaunch(launch.BaseUrl, launch.Scope.Origins, launch.Scope.ReadOnlyOrigins, launch.HostRules, (int)launch.StepTimeout.TotalMilliseconds, launch.Viewport?.Width, launch.Viewport?.Height);
            var response = await channel.CallAsync(new WireRequest(channel.NextId(), BrowserCommands.Open, Launch: wire), ct);
            if (!response.Ok) throw new BrowserDriverException(ClosedCode(response.Error));
            return new Session(channel);
        }
        catch
        {
            await channel.DisposeAsync();
            throw;
        }
    }

    private static string ClosedCode(string? code) => code is { Length: > 0 and <= 40 } && code.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '_')
        ? code
        : ExecutionCodes.BrowserFailed;

    private sealed class Session(Channel channel) : IBrowserSession
    {
        public async Task<IBrowserScenario> BeginScenarioAsync(IReadOnlyList<DeclaredWrite> writes, CancellationToken ct)
        {
            var response = await channel.CallAsync(new WireRequest(channel.NextId(), BrowserCommands.Begin, Writes: writes), ct);
            return response.Ok ? new Scenario(channel) : throw new BrowserDriverException(ExecutionCodes.BrowserFailed);
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                using var wait = new CancellationTokenSource(CloseWait);
                await channel.CallAsync(new WireRequest(channel.NextId(), BrowserCommands.Close), wait.Token);
            }
            catch (Exception)
            {
            }
            await channel.DisposeAsync();
        }
    }

    private sealed class Scenario(Channel channel) : IBrowserScenario
    {
        public async Task<BrowserStepResult> ExecuteAsync(BrowserStep step, CancellationToken ct)
        {
            var wire = new WireStep(step.Kind, step.Target, step.Text, step.Url, step.Path, step.Method, step.Status, step.Sensitive, (int)step.Timeout.TotalMilliseconds);
            var response = await channel.CallAsync(new WireRequest(channel.NextId(), BrowserCommands.Step, Step: wire), ct);
            return response.Ok && response.State is { } state
                ? new BrowserStepResult(state, response.Code, response.Detail)
                : new BrowserStepResult(StepStates.Blocked, ExecutionCodes.BrowserFailed);
        }

        public async Task<string> SnapshotAsync(int maxChars, CancellationToken ct)
        {
            var response = await channel.CallAsync(new WireRequest(channel.NextId(), BrowserCommands.Snapshot, MaxChars: maxChars), ct);
            return response.Ok ? response.Text ?? "" : throw new BrowserDriverException(ExecutionCodes.BrowserFailed);
        }

        public async Task<PageObservation> ObserveAsync(int maxLinks, CancellationToken ct)
        {
            var response = await channel.CallAsync(new WireRequest(channel.NextId(), BrowserCommands.Observe, MaxLinks: maxLinks), ct);
            return response.Ok && response.Url is { } url
                ? new PageObservation(url, response.Title, response.Links ?? [])
                : throw new BrowserDriverException(ExecutionCodes.StepError);
        }

        public string? LastFrameUrl { get; private set; }

        public async Task<byte[]?> CaptureFrameAsync(CancellationToken ct)
        {
            var response = await channel.CallAsync(new WireRequest(channel.NextId(), BrowserCommands.Frame), ct);
            LastFrameUrl = response.Ok ? response.Url : null;
            return response.Ok && response.Image is { Length: > 0 } image ? Convert.FromBase64String(image) : null;
        }

        public async Task<EvidenceShot> CaptureEvidenceAsync(CancellationToken ct)
        {
            var response = await channel.CallAsync(new WireRequest(channel.NextId(), BrowserCommands.Evidence), ct);
            if (response.Ok && response.Image is { Length: > 0 } image) return new EvidenceShot(Convert.FromBase64String(image), null);
            // Só o código fechado de recusa sobe; qualquer outro texto do adaptador pode ter vindo da página.
            return new EvidenceShot(null, response.Code == EvidenceRefusals.SecretOnPage ? EvidenceRefusals.SecretOnPage : null);
        }

        public IReadOnlyList<RequestViolation> TakeViolations()
        {
            try
            {
                using var wait = new CancellationTokenSource(CloseWait);
                return channel.CallAsync(new WireRequest(channel.NextId(), BrowserCommands.Violations), wait.Token).GetAwaiter().GetResult().Violations ?? [];
            }
            catch (Exception)
            {
                return [];
            }
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                using var wait = new CancellationTokenSource(CloseWait);
                await channel.CallAsync(new WireRequest(channel.NextId(), BrowserCommands.End), wait.Token);
            }
            catch (Exception)
            {
            }
        }
    }

    private sealed class Channel : IAsyncDisposable
    {
        private readonly Process _process;
        private readonly SemaphoreSlim _turn = new(1, 1);
        private int _id;

        private Channel(Process process) => _process = process;

        public static Channel Start(string path)
        {
            var info = new ProcessStartInfo(path)
            {
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
                StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = new UTF8Encoding(false)
            };
            ChildEnvironment.Apply(info.Environment, null, null);
            var process = Process.Start(info) ?? throw new BrowserDriverException(ExecutionCodes.BrowserUnavailable);
            // O erro do filho só leva o nome de um tipo de exceção; ler até o fim evita travar o cano.
            _ = Task.Run(async () =>
            {
                try
                {
                    while (await process.StandardError.ReadLineAsync() is not null)
                    {
                    }
                }
                catch (Exception)
                {
                }
            });
            return new Channel(process);
        }

        public int NextId() => Interlocked.Increment(ref _id);

        public async Task<WireResponse> CallAsync(WireRequest request, CancellationToken ct)
        {
            await _turn.WaitAsync(ct);
            using var kill = ct.Register(Kill);
            try
            {
                await _process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request, IntegrationJson.Options));
                await _process.StandardInput.FlushAsync(ct);
                var line = await _process.StandardOutput.ReadLineAsync(ct);
                return line is null
                    ? throw new BrowserDriverException(ExecutionCodes.BrowserFailed)
                    : JsonSerializer.Deserialize<WireResponse>(line, IntegrationJson.Options) ?? throw new BrowserDriverException(ExecutionCodes.BrowserFailed);
            }
            catch (Exception failure) when (failure is IOException or JsonException or InvalidOperationException)
            {
                throw new BrowserDriverException(ExecutionCodes.BrowserFailed);
            }
            finally
            {
                _turn.Release();
            }
        }

        private void Kill()
        {
            try
            {
                if (!_process.HasExited) _process.Kill(entireProcessTree: true);
            }
            catch (Exception)
            {
            }
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                if (!_process.HasExited && !_process.WaitForExit(CloseWait)) Kill();
            }
            catch (Exception)
            {
            }
            await Task.CompletedTask;
            _process.Dispose();
        }
    }
}
