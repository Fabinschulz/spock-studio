using System.Net;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Assessment;

namespace Mariliz.Application.Tests.Support;

internal sealed class FakeResolver : IHostResolver
{
    public Dictionary<string, IPAddress[]> Hosts { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> Calls { get; } = [];

    public Task<IReadOnlyList<IPAddress>> ResolveAsync(string host, CancellationToken ct)
    {
        Calls.Add(host);
        if (IPAddress.TryParse(host, out var literal)) return Task.FromResult<IReadOnlyList<IPAddress>>([literal]);
        return Task.FromResult<IReadOnlyList<IPAddress>>(Hosts.TryGetValue(host, out var addresses) ? addresses : []);
    }
}

internal sealed class FakeProbe : IEnvironmentProbe
{
    public Func<Uri, IPAddress, ProbeReply> Reply { get; set; } = (_, _) => new ProbeReply(200, null, false);

    public List<(Uri Url, IPAddress Address)> Calls { get; } = [];

    public Task<ProbeReply> GetAsync(Uri url, IPAddress address, CancellationToken ct)
    {
        Calls.Add((url, address));
        try
        {
            return Task.FromResult(Reply(url, address));
        }
        catch (EnvironmentProbeException failure)
        {
            return Task.FromException<ProbeReply>(failure);
        }
    }
}

// Um servidor de API de mentira: o roteiro decide a resposta de cada requisição, e cada chamada fica registrada como o motor a fez.
internal sealed class FakeApiTransport : IApiTransport
{
    public sealed record Call(string Method, Uri Url, IPAddress Address, string? Body, (string Username, string Password)? Basic);

    public Func<ApiTransportRequest, ApiTransportReply> Reply { get; set; } = _ => Json(200, "{}");

    public List<Call> Calls { get; } = [];

    public static ApiTransportReply Json(int status, string body, string? location = null, bool truncated = false) =>
        new(status, location, "application/json", System.Text.Encoding.UTF8.GetBytes(body), truncated);

    public Task<ApiTransportReply> SendAsync(ApiTransportRequest request, CancellationToken ct)
    {
        Calls.Add(new Call(request.Method, request.Url, request.Address, request.JsonBody, request.Basic));
        try
        {
            return Task.FromResult(Reply(request));
        }
        catch (ApiTransportException failure)
        {
            return Task.FromException<ApiTransportReply>(failure);
        }
    }
}

// Um navegador de mentira, só para os testes do executor: cada cenário abre uma página, e o roteiro decide o que cada passo devolve.
// O retrato devolve o que foi digitado, como o de verdade faz: é isso que prova a redação.
internal sealed class FakeBrowserDriver : IBrowserDriver
{
    public BrowserAvailability Status { get; set; } = new(true, null);

    public Exception? OpenFailure { get; set; }

    public BrowserLaunch? Launch { get; private set; }

    public int Opened { get; private set; }

    public bool SessionDisposed { get; private set; }

    // Chamado quando o motor fecha o navegador: dá para olhar o que ainda está na memória nesse instante.
    public Action? OnClose { get; set; }

    public List<FakeBrowserPage> Pages { get; } = [];

    // Chamado quando um cenário nasce: dá para configurar a página nova (o que ela observa, o retrato).
    public Action<FakeBrowserPage>? PageFactory { get; set; }

    public Func<FakeBrowserPage, BrowserStep, CancellationToken, Task<BrowserStepResult>> OnStep { get; set; } = (_, _, _) => Task.FromResult(new BrowserStepResult(StepStates.Done));

    public BrowserAvailability Availability() => Status;

    public Task<IBrowserSession> OpenAsync(BrowserLaunch launch, CancellationToken ct)
    {
        if (OpenFailure is not null) return Task.FromException<IBrowserSession>(OpenFailure);
        Launch = launch;
        Opened++;
        return Task.FromResult<IBrowserSession>(new Session(this));
    }

    private sealed class Session(FakeBrowserDriver driver) : IBrowserSession
    {
        public Task<IBrowserScenario> BeginScenarioAsync(IReadOnlyList<DeclaredWrite> writes, CancellationToken ct)
        {
            var page = new FakeBrowserPage(driver, writes);
            driver.Pages.Add(page);
            driver.PageFactory?.Invoke(page);
            return Task.FromResult<IBrowserScenario>(page);
        }

        public ValueTask DisposeAsync()
        {
            driver.OnClose?.Invoke();
            driver.SessionDisposed = true;
            return ValueTask.CompletedTask;
        }
    }
}

internal sealed class FakeBrowserPage(FakeBrowserDriver driver, IReadOnlyList<DeclaredWrite> writes) : IBrowserScenario
{
    private readonly List<RequestViolation> _violations = [];

    public IReadOnlyList<DeclaredWrite> Writes { get; } = writes;

    public List<BrowserStep> Steps { get; } = [];

    public bool Disposed { get; private set; }

    public int LastMaxChars { get; private set; }

    public Func<string> Snapshot { get; set; } = () => "";

    public int FramesTaken { get; private set; }

    // Nulo simula um quadro que o adaptador não conseguiu tirar; uma exceção, o canal que caiu.
    public Func<byte[]?> Frame { get; set; } = () => [0xFF, 0xD8, 0xFF, 0xD9];

    public string? LastFrameUrl { get; set; } = "http://localhost:3000/entrar";

    public Task<byte[]?> CaptureFrameAsync(CancellationToken ct)
    {
        FramesTaken++;
        return Task.FromResult(Frame());
    }

    public int ShotsTaken { get; private set; }

    // O padrão é "não saiu imagem": os testes que não tratam de imagem de evidência não veem nenhuma.
    public Func<EvidenceShot> Shot { get; set; } = () => new EvidenceShot(null, null);

    public Task<EvidenceShot> CaptureEvidenceAsync(CancellationToken ct)
    {
        ShotsTaken++;
        return Task.FromResult(Shot());
    }

    public void Violate(RequestViolation violation)
    {
        lock (_violations) _violations.Add(violation);
    }

    // A página só dispara a requisição depois de o passo ter terminado: a leitura logo após o passo não a vê.
    public void ViolateOnNextTake(RequestViolation violation)
    {
        _late = violation;
        _takes = 0;
    }

    private RequestViolation? _late;
    private int _takes;

    public async Task<BrowserStepResult> ExecuteAsync(BrowserStep step, CancellationToken ct)
    {
        Steps.Add(step);
        return await driver.OnStep(this, step, ct);
    }

    public Task<string> SnapshotAsync(int maxChars, CancellationToken ct)
    {
        LastMaxChars = maxChars;
        var typed = string.Join("\n", Steps.Where(step => step.Kind == StepKinds.Fill).Select(step => $"- textbox: {step.Text}"));
        return Task.FromResult($"- heading \"Painel\"\n{typed}\n{Snapshot()}");
    }

    public Func<BrowserStep?, PageObservation> Observe { get; set; } = _ => new PageObservation("http://localhost:3000/", "Painel", []);

    public Task<PageObservation> ObserveAsync(int maxLinks, CancellationToken ct) => Task.FromResult(Observe(Steps.LastOrDefault(step => step.Kind == StepKinds.Open)));

    public IReadOnlyList<RequestViolation> TakeViolations()
    {
        lock (_violations)
        {
            if (_late is not null && ++_takes >= 2)
            {
                _violations.Add(_late);
                _late = null;
            }
            var taken = _violations.ToList();
            _violations.Clear();
            return taken;
        }
    }

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        return ValueTask.CompletedTask;
    }
}
