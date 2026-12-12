using Mariliz.Application.Network;
using Mariliz.Application.Quality.Assessment;
using Microsoft.Playwright;

namespace Mariliz.Browser;

// O navegador da avaliação. Cada requisição que a página faz passa pelo mesmo filtro, sem exceção de tipo: esquema, origem,
// método e escrita declarada. Os nomes só resolvem para os endereços que o motor conferiu (regras do próprio Chromium), e o
// IP literal, que essa regra não alcança, cai na checagem de origem. Nenhuma mensagem do Playwright sai daqui: o registro de
// chamada de um fill traz o valor digitado.
public sealed class PlaywrightAdapter : IAsyncDisposable
{
    private static readonly string[] ReadMethods = ["GET", "HEAD", "OPTIONS"];

    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private WireLaunch? _launch;
    private HashSet<string> _origins = [];
    private HashSet<string> _readOnly = [];
    private IBrowserContext? _context;
    private IPage? _page;
    private IReadOnlyList<DeclaredWrite> _writes = [];
    private readonly List<RequestViolation> _violations = [];
    private readonly List<(string Method, string Path, int Status)> _responses = [];
    private int _consoleErrors;

    public bool Closed { get; private set; }

    public async Task<WireResponse> HandleAsync(WireRequest request)
    {
        switch (request.Cmd)
        {
            case BrowserCommands.Open: return await OpenAsync(request);
            case BrowserCommands.Begin: return await BeginAsync(request);
            case BrowserCommands.Step:
                var result = await StepAsync(request.Step!);
                return new WireResponse(request.Id, true, result.State, result.Code, result.Detail);
            case BrowserCommands.Snapshot:
                return new WireResponse(request.Id, true, Text: await SnapshotAsync(request.MaxChars ?? 200_000));
            case BrowserCommands.Observe:
                return await ObserveAsync(request);
            case BrowserCommands.Violations:
                lock (_violations)
                {
                    var taken = _violations.ToList();
                    _violations.Clear();
                    return new WireResponse(request.Id, true, Violations: taken);
                }
            case BrowserCommands.Frame:
                return await FrameAsync(request);
            case BrowserCommands.End:
                await EndScenarioAsync();
                return new WireResponse(request.Id, true);
            case BrowserCommands.Close:
                await DisposeAsync();
                Closed = true;
                return new WireResponse(request.Id, true);
            default:
                return new WireResponse(request.Id, false, Error: ExecutionCodes.StepError);
        }
    }

    private async Task<WireResponse> OpenAsync(WireRequest request)
    {
        _launch = request.Launch!;
        _origins = [.. _launch.Origins];
        _readOnly = [.. _launch.ReadOnlyOrigins];
        var rules = string.Join(", ", _launch.HostRules.Select(rule => $"MAP {rule.Host} {rule.Address}").Append("MAP * ~NOTFOUND"));
        string[] args =
        [
            $"--host-resolver-rules={rules}", "--no-proxy-server", "--disable-features=DnsOverHttps,PasswordManagerOnboarding,AutofillServerCommunication",
            "--password-store=basic", "--disable-save-password-bubble", "--disable-background-networking", "--disable-sync"
        ];
        _playwright = await Playwright.CreateAsync();
        foreach (var channel in new[] { "msedge", "chrome" })
        {
            try
            {
                _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Channel = channel, Headless = true, Args = args });
                break;
            }
            catch (PlaywrightException)
            {
            }
        }
        return _browser is null
            ? new WireResponse(request.Id, false, Error: "BROWSER_LAUNCH_FAILED")
            : new WireResponse(request.Id, true);
    }

    // Todo campo de texto sai coberto da imagem, tenha ou não passado pela credencial: a imagem não passa pelo redator do motor.
    private const string TextFields = "input:not([type=checkbox]):not([type=radio]):not([type=button]):not([type=submit]):not([type=reset]):not([type=hidden]):not([type=image]), textarea";

    // O endereço que vai ao quadro leva só esquema, nome, porta e caminho: a consulta e o fragmento carregam token com frequência.
    private static string? PublicUrl(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https")) return null;
        var text = $"{url.Scheme}://{url.Authority}{url.AbsolutePath}";
        return text.Length <= 300 ? text : text[..300];
    }

    private async Task<WireResponse> FrameAsync(WireRequest request)
    {
        if (_page is null) return new WireResponse(request.Id, false, Error: ExecutionCodes.StepError);
        try
        {
            var image = await _page.ScreenshotAsync(new PageScreenshotOptions
            {
                // Qualidade alta: o quadro é o que a pessoa lê para entender a página, e um JPEG muito comprimido borra o texto pequeno.
                // A única cobertura é a tarja lisa sobre os campos de texto, que é proteção de segredo e não enfeite.
                Type = ScreenshotType.Jpeg, Quality = 82, Timeout = 3000, Caret = ScreenshotCaret.Hide,
                Mask = [_page.Locator(TextFields)], MaskColor = "#334155"
            });
            return new WireResponse(request.Id, true, Url: PublicUrl(_page.Url), Image: Convert.ToBase64String(image));
        }
        catch (PlaywrightException)
        {
            return new WireResponse(request.Id, false, Error: ExecutionCodes.StepError);
        }
    }

    private async Task<WireResponse> BeginAsync(WireRequest request)
    {
        await EndScenarioAsync();
        _writes = request.Writes ?? [];
        lock (_violations) _violations.Clear();
        _responses.Clear();
        _consoleErrors = 0;
        var viewport = _launch is { ViewportWidth: > 0, ViewportHeight: > 0 } sized ? new ViewportSize { Width = sized.ViewportWidth!.Value, Height = sized.ViewportHeight!.Value } : null;
        _context = await _browser!.NewContextAsync(new BrowserNewContextOptions
        {
            ServiceWorkers = ServiceWorkerPolicy.Block, AcceptDownloads = false,
            ViewportSize = viewport ?? new ViewportSize { Width = BrowserViewports.Default.Width, Height = BrowserViewports.Default.Height }
        });
        await _context.RouteAsync("**/*", FilterAsync);
        await _context.RouteWebSocketAsync("**/*", FilterSocket);
        _page = await _context.NewPageAsync();
        _page.Console += (_, message) =>
        {
            // O ícone da aba que o servidor não tem e o que o próprio filtro barrou (ERR_BLOCKED_BY_CLIENT) viram "erro" no console do
            // Chromium; o primeiro não é defeito da página e o segundo já foi registrado como requisição barrada.
            if (message.Type == "error" && !message.Location.Contains("favicon.ico", StringComparison.OrdinalIgnoreCase)
                && !message.Text.Contains("ERR_BLOCKED_BY_CLIENT", StringComparison.Ordinal))
                Interlocked.Increment(ref _consoleErrors);
        };
        _page.PageError += (_, _) => Interlocked.Increment(ref _consoleErrors);
        _page.Response += (_, response) =>
        {
            if (Uri.TryCreate(response.Url, UriKind.Absolute, out var url))
                lock (_responses) _responses.Add((response.Request.Method.ToUpperInvariant(), url.AbsolutePath, response.Status));
        };
        return new WireResponse(request.Id, true);
    }

    private async Task EndScenarioAsync()
    {
        if (_context is null) return;
        var context = _context;
        _context = null;
        _page = null;
        try
        {
            await context.CloseAsync();
        }
        catch (PlaywrightException)
        {
        }
    }

    private async Task FilterAsync(IRoute route)
    {
        var request = route.Request;
        var violation = Check(request.Url, request.Method.ToUpperInvariant(), request.ResourceType);
        if (violation is null)
        {
            await route.ContinueAsync();
            return;
        }
        lock (_violations) _violations.Add(violation);
        await route.AbortAsync("blockedbyclient");
    }

    private void FilterSocket(IWebSocketRoute route)
    {
        // Socket: só o de uma origem permitida, com a mesma conferência de origem e esquema de qualquer requisição.
        if (!Uri.TryCreate(route.Url, UriKind.Absolute, out var url) || url.Scheme is not ("ws" or "wss"))
        {
            Record(NetworkDenials.Scheme, "GET", "ws:", "websocket");
            _ = route.CloseAsync(new WebSocketRouteCloseOptions { Code = 1008, Reason = "blocked" });
            return;
        }
        var http = new UriBuilder(url) { Scheme = url.Scheme == "wss" ? "https" : "http", Port = url.Port }.Uri;
        var origin = NetworkOrigins.Of(http);
        if (!_origins.Contains(origin) && !_readOnly.Contains(origin))
        {
            Record(NetworkDenials.Origin, "GET", origin, "websocket");
            _ = route.CloseAsync(new WebSocketRouteCloseOptions { Code = 1008, Reason = "blocked" });
            return;
        }
        route.ConnectToServer();
    }

    private RequestViolation? Check(string rawUrl, string method, string resourceType)
    {
        if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https"))
            return new RequestViolation(NetworkDenials.Scheme, method, Uri.TryCreate(rawUrl, UriKind.Absolute, out var other) ? other.Scheme + ":" : "?", resourceType);
        var origin = NetworkOrigins.Of(url);
        if (!_origins.Contains(origin) && !_readOnly.Contains(origin))
            return new RequestViolation(NetworkDenials.Origin, method, origin, resourceType);
        if (ReadMethods.Contains(method)) return null;
        if (_readOnly.Contains(origin) && !_origins.Contains(origin))
            return new RequestViolation(NetworkDenials.OriginReadOnly, method, origin, resourceType);
        return _writes.Any(write => write.Method == method && write.Path == url.AbsolutePath)
            ? null
            : new RequestViolation(ExecutionCodes.UndeclaredWrite, method, origin, resourceType);
    }

    private void Record(string code, string method, string origin, string type)
    {
        lock (_violations) _violations.Add(new RequestViolation(code, method, origin, type));
    }

    // Roteiro fixo, sem nada vindo do plano nem da página: o endereço final, o título e os href dos links.
    private async Task<WireResponse> ObserveAsync(WireRequest request)
    {
        var limit = Math.Clamp(request.MaxLinks ?? 100, 0, 500);
        try
        {
            var title = await _page!.TitleAsync();
            var links = await _page.EvaluateAsync<string[]>("max => Array.from(document.querySelectorAll('a[href]'), a => a.href).slice(0, max)", limit);
            return new WireResponse(request.Id, true, Url: _page.Url, Title: title.Length > 200 ? title[..200] : title, Links: links ?? []);
        }
        catch (PlaywrightException)
        {
            return new WireResponse(request.Id, false, Error: ExecutionCodes.StepError);
        }
    }

    private async Task<string> SnapshotAsync(int maxChars)
    {
        var text = await _page!.Locator("body").AriaSnapshotAsync(new LocatorAriaSnapshotOptions { Timeout = 5000 });
        return text.Length > maxChars ? text[..maxChars] : text;
    }

    private ILocator Locate(StepLocator target) => target.By switch
    {
        LocatorKinds.Role => _page!.GetByRole(Enum.Parse<AriaRole>(target.Role!, true), new PageGetByRoleOptions { Name = target.Value, Exact = true }),
        LocatorKinds.Label => _page!.GetByLabel(target.Value, new PageGetByLabelOptions { Exact = true }),
        _ => _page!.GetByTestId(target.Value)
    };

    // Um elemento só: dois são ambiguidade, e o motor não escolhe um deles.
    private async Task<(ILocator? Locator, BrowserStepResult? Failure)> ResolveAsync(StepLocator target, TimeSpan timeout)
    {
        var locator = Locate(target);
        var end = DateTime.UtcNow + timeout;
        while (true)
        {
            var count = await locator.CountAsync();
            if (count == 1) return (locator, null);
            if (count > 1) return (null, new BrowserStepResult(StepStates.Blocked, ExecutionCodes.LocatorAmbiguous, $"{count} elementos"));
            if (DateTime.UtcNow >= end) return (null, new BrowserStepResult(StepStates.Unmet, ExecutionCodes.LocatorNotFound));
            await Task.Delay(100);
        }
    }

    private async Task<BrowserStepResult> StepAsync(WireStep step)
    {
        var page = _page ?? throw new InvalidOperationException();
        var timeout = TimeSpan.FromMilliseconds(step.TimeoutMs);
        var ms = (float)step.TimeoutMs;
        try
        {
            switch (step.Kind)
            {
                case StepKinds.Open:
                {
                    var response = await page.GotoAsync(step.Url!, new PageGotoOptions { Timeout = ms, WaitUntil = WaitUntilState.Load });
                    return response is { Status: < 400 }
                        ? new BrowserStepResult(StepStates.Done)
                        : new BrowserStepResult(StepStates.Unmet, ExecutionCodes.ExpectationNotMet, response is null ? "sem resposta" : $"a página respondeu {response.Status}");
                }
                case StepKinds.Click or StepKinds.Fill or StepKinds.Select or StepKinds.Check:
                {
                    var (locator, failure) = await ResolveAsync(step.Target!, timeout);
                    if (failure is not null) return failure;
                    switch (step.Kind)
                    {
                        case StepKinds.Click: await locator!.ClickAsync(new LocatorClickOptions { Timeout = ms }); break;
                        case StepKinds.Fill: await locator!.FillAsync(step.Text!, new LocatorFillOptions { Timeout = ms }); break;
                        case StepKinds.Select: await locator!.SelectOptionAsync(new SelectOptionValue { Label = step.Text }, new LocatorSelectOptionOptions { Timeout = ms }); break;
                        default: await locator!.CheckAsync(new LocatorCheckOptions { Timeout = ms }); break;
                    }
                    return new BrowserStepResult(StepStates.Done);
                }
                case StepKinds.Press:
                    await page.Keyboard.PressAsync(step.Text!);
                    return new BrowserStepResult(StepStates.Done);
                case StepKinds.WaitVisible:
                {
                    var (locator, failure) = await ResolveAsync(step.Target!, timeout);
                    if (failure is not null) return failure;
                    await locator!.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = ms });
                    return new BrowserStepResult(StepStates.Done);
                }
                case StepKinds.WaitText:
                    await page.WaitForFunctionAsync("t => document.body && document.body.innerText.includes(t)", step.Text, new PageWaitForFunctionOptions { Timeout = ms });
                    return new BrowserStepResult(StepStates.Done);
                case StepKinds.WaitUrl:
                    await page.WaitForURLAsync(url => Uri.TryCreate(url, UriKind.Absolute, out var parsed) && parsed.AbsolutePath == step.Path, new PageWaitForURLOptions { Timeout = ms });
                    return new BrowserStepResult(StepStates.Done);
                case StepKinds.WaitResponse:
                {
                    var end = DateTime.UtcNow + timeout;
                    while (DateTime.UtcNow < end)
                    {
                        lock (_responses)
                            if (_responses.Any(item => item.Method == step.Method && item.Path == step.Path && item.Status == step.Status))
                                return new BrowserStepResult(StepStates.Done);
                        await Task.Delay(100);
                    }
                    return new BrowserStepResult(StepStates.Unmet, ExecutionCodes.ExpectationNotMet, "a resposta esperada não apareceu");
                }
                case StepKinds.ConsoleClean:
                    await Task.Delay(300);
                    return Volatile.Read(ref _consoleErrors) == 0
                        ? new BrowserStepResult(StepStates.Done)
                        : new BrowserStepResult(StepStates.Unmet, ExecutionCodes.ExpectationNotMet, "a página registrou erro no console");
                default:
                    return new BrowserStepResult(StepStates.Blocked, ExecutionCodes.StepError, "passo desconhecido");
            }
        }
        catch (TimeoutException)
        {
            // Esperar e não ver é falha da expectativa; uma ação que não deu certo no prazo não deixa o cenário concluir.
            return StepKinds.IsExpectation(step.Kind)
                ? new BrowserStepResult(StepStates.Unmet, ExecutionCodes.ExpectationNotMet, "não aconteceu no prazo")
                : new BrowserStepResult(StepStates.Blocked, ExecutionCodes.StepError, "a ação não pôde ser feita no prazo");
        }
        catch (PlaywrightException)
        {
            return new BrowserStepResult(StepStates.Blocked, ExecutionCodes.StepError, step.Kind == StepKinds.Open ? "a página não abriu" : "o passo não pôde ser executado");
        }
    }

    public async ValueTask DisposeAsync()
    {
        await EndScenarioAsync();
        try
        {
            if (_browser is not null) await _browser.CloseAsync();
        }
        catch (PlaywrightException)
        {
        }
        _browser = null;
        _playwright?.Dispose();
        _playwright = null;
    }
}

