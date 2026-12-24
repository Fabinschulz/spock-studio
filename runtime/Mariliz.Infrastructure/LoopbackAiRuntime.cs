using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text;
using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;

namespace Mariliz.Infrastructure;

// A entrada padrão do filho fica fechada, para não herdar o canal do protocolo.
public sealed class LoopbackAiRuntime : IAiRuntime, IInvestigationRuntime, IChangeImpactRuntime, IContextPreviewRuntime, IKnowledgeSearchRuntime, IKnowledgeIndexRuntime, ISurfaceRuntime, IParitySpaceRuntime, IParityMatchRuntime, IParityStateRuntime
{
    private const int MaxLine = 1_000_000;

    // O Python só escreve no stderr o tipo da falha e as linhas do próprio código, nunca conteúdo do projeto; o host ainda redige caminhos e segredos.
    public const string DiagnosticPrefix = "[ia] ";
    public const int MaxDiagnosticLines = 400;
    public const int MaxDiagnosticLength = 500;
    private static readonly TimeSpan StartupBudget = ReadStartupBudget();
    private static readonly TimeSpan PingTimeout = TimeSpan.FromSeconds(5);

    // 20 s bastam para um Python que sobe sozinho (a importação do LangGraph leva alguns segundos). MARILIZ_AI_STARTUP_SECONDS existe para a
    // suíte de testes, que sobe dezenas de processos ao mesmo tempo e, com a máquina carregada, passava dos 20 s sem nada estar travado.
    private static TimeSpan ReadStartupBudget() =>
        int.TryParse(Environment.GetEnvironmentVariable("MARILIZ_AI_STARTUP_SECONDS"), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var seconds)
        && seconds is >= 1 and <= 600
            ? TimeSpan.FromSeconds(seconds)
            : TimeSpan.FromSeconds(20);

    private readonly string? _scriptPath;
    private readonly string? _pythonOverride;
    private readonly TextWriter _diagnostics;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _startup = new(1, 1);
    private Process? _process;
    private HttpClient? _http;

    // O stderr do motor vai para o log de diagnóstico do host; sem isto, uma falha do Python só aparecia como "índice indisponível".
    public LoopbackAiRuntime(string? scriptPath = null, string? pythonPath = null, TextWriter? diagnostics = null)
    {
        _scriptPath = scriptPath ?? AiRuntimeLocator.Script();
        _pythonOverride = pythonPath;
        _diagnostics = diagnostics ?? Console.Error;
    }

    public bool IsRunning
    {
        get { lock (_gate) return _process is { HasExited: false }; }
    }

    // Serve a diagnóstico e a testes que simulam uma queda.
    public int? ProcessId
    {
        get { lock (_gate) return _process is { HasExited: false } p ? p.Id : null; }
    }

    public string Probe()
    {
        if (IsRunning) return "ready";
        var script = _scriptPath;
        if (string.IsNullOrWhiteSpace(script) || !File.Exists(script)) return "unavailable";
        return AiRuntimeLocator.PythonCandidates(_pythonOverride).Any() ? "stopped" : "unavailable";
    }

    // A subida é serializada: duas execuções que encontrassem o runtime parado ao mesmo tempo derrubariam o processo uma da outra.
    public async Task EnsureReadyAsync(CancellationToken ct)
    {
        if (await PingAsync(ct)) return;

        await _startup.WaitAsync(ct);
        try
        {
            if (await PingAsync(ct)) return;
            await LaunchAsync(ct);
        }
        finally
        {
            _startup.Release();
        }
    }

    private async Task LaunchAsync(CancellationToken ct)
    {
        var script = _scriptPath;
        if (string.IsNullOrWhiteSpace(script) || !File.Exists(script))
            throw EngineErrors.AiRuntimeUnavailable("O runtime de IA não está disponível nesta instalação.");

        var resolved = AiRuntimeLocator.ResolvePython(_pythonOverride);
        if (resolved.Paths.Count == 0)
            throw EngineErrors.AiRuntimeUnavailable("O runtime de IA não está disponível nesta máquina.");

        var candidates = resolved.Paths;
        if (resolved.Searched)
        {
            var choice = await PythonVersionGate.ChooseAsync(resolved.Paths, ct);
            if (choice.Usable.Count == 0) throw EngineErrors.AiRuntimeUnavailable(choice.Explain());
            candidates = choice.Usable;
        }

        foreach (var python in candidates)
        {
            ct.ThrowIfCancellationRequested();
            await ShutdownAsync();
            if (await TryStartAsync(python, script, ct)) return;
        }

        throw EngineErrors.AiRuntimeUnavailable("O runtime de IA não respondeu.");
    }

    public async Task<IReadOnlyDictionary<string, string>> IndexedHashesAsync(string projectId, string indexRoot, CancellationToken ct)
    {
        await EnsureReadyAsync(ct);
        var ack = await PostAsync("v1/knowledge/manifest", new JsonObject { ["projectId"] = projectId, ["indexRoot"] = indexRoot }, ct);
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        if (ack["files"] is not JsonArray files) return hashes;
        foreach (var node in files)
        {
            if (node is not JsonObject item) continue;
            var path = item.Text("path");
            var hash = item.Text("hash");
            if (path.Length > 0 && hash.Length > 0) hashes[path] = hash;
        }
        return hashes;
    }

    // O v3 (grafo de impacto de um salto) segue aceito: um runtime de IA de antes da 4.7 continua entendido; o v4 traz o grafo com distância e força.
    internal static readonly string[] WorkflowAckSchemas = ["ai.ack.v3", "ai.ack.v4"];

    public async Task<WorkflowAck> StartAsync(JsonObject request, Action<JsonObject> onEvent, CancellationToken ct) =>
        AiWire.ReadAck(await StreamAsync("v1/workflows", request, onEvent, WorkflowAckSchemas, ct));

    public async Task<WorkflowAck> ResumeAsync(JsonObject request, Action<JsonObject> onEvent, CancellationToken ct) =>
        AiWire.ReadAck(await StreamAsync($"v1/workflows/{Uri.EscapeDataString(request.Text("runId"))}/resume", request, onEvent, WorkflowAckSchemas, ct));

    public async Task<JsonObject> PreviewContextAsync(JsonObject request, CancellationToken ct)
    {
        await EnsureReadyAsync(ct);
        return await PostAsync("v1/context/preview", request, ct);
    }

    public async Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct)
    {
        await EnsureReadyAsync(ct);
        return await PostAsync("v1/knowledge/search", request, ct);
    }

    public async Task<JsonObject> SyncKnowledgeAsync(JsonObject request, CancellationToken ct)
    {
        await EnsureReadyAsync(ct);
        return await PostAsync("v1/knowledge/sync", request, ct);
    }

    public async Task<JsonObject> ScanSurfaceAsync(JsonObject request, CancellationToken ct)
    {
        await EnsureReadyAsync(ct);
        return await PostAsync("v1/knowledge/surface", request, ct);
    }

    public Task<JsonObject> InvestigateAsync(JsonObject request, Action<JsonObject> onEvent, CancellationToken ct) =>
        StreamAsync("v1/investigations", request, onEvent, ["ai.investigation.ack.v1"], ct);

    public Task<JsonObject> AnalyzeImpactAsync(JsonObject request, Action<JsonObject> onEvent, CancellationToken ct) =>
        StreamAsync("v1/impact-analyses", request, onEvent, ["ai.impact.ack.v1"], ct);

    public Task<JsonObject> ParitySpaceAsync(JsonObject request, CancellationToken ct) =>
        StreamAsync("v1/parity-spaces", request, static _ => { }, ["ai.parity.ack.v1"], ct);

    public Task<JsonObject> ParityMatchAsync(JsonObject request, CancellationToken ct) =>
        StreamAsync("v1/parity-matches", request, static _ => { }, ["ai.parity.match.ack.v1"], ct);

    public Task<JsonObject> ParityStateAsync(JsonObject request, CancellationToken ct) =>
        StreamAsync("v1/parity-states", request, static _ => { }, ["ai.parity.state.ack.v1"], ct);

    public async Task CancelAsync(string runId, string? projectId = null, string? executionRoot = null)
    {
        try
        {
            if (!await PingAsync(CancellationToken.None)) return;
            var body = new JsonObject { ["runId"] = runId };
            if (!string.IsNullOrEmpty(projectId)) body["projectId"] = projectId;
            if (!string.IsNullOrEmpty(executionRoot)) body["executionRoot"] = executionRoot;
            await PostAsync($"v1/workflows/{Uri.EscapeDataString(runId)}/cancel", body, CancellationToken.None);
        }
        catch (Exception ex) when (ex is EngineException or HttpRequestException or IOException or OperationCanceledException)
        {
        }
    }

    // A última linha precisa ser o ack do schema esperado; se o fluxo terminar sem ele, a resposta está fora do contrato.
    private async Task<JsonObject> StreamAsync(string path, JsonObject body, Action<JsonObject> onEvent, IReadOnlyCollection<string> ackSchemas, CancellationToken ct)
    {
        await EnsureReadyAsync(ct);
        HttpClient? http;
        lock (_gate) http = _http;
        if (http is null) throw EngineErrors.AiRuntimeUnavailable("O runtime de IA não está disponível nesta máquina.");

        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
            };
            using var response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType != "application/x-ndjson")
                throw EngineErrors.AiRuntimeInvalidResponse();

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            while (await reader.ReadLineAsync(ct) is { } line)
            {
                if (line.Length == 0) continue;
                if (line.Length > MaxLine || JsonNode.Parse(line) is not JsonObject item)
                    throw EngineErrors.AiRuntimeInvalidResponse();
                var schema = item.Text("schema");
                if (ackSchemas.Contains(schema)) return item;
                if (schema is not "ai.event.v1") throw EngineErrors.AiRuntimeInvalidResponse();
                onEvent(item);
            }

            throw EngineErrors.AiRuntimeInvalidResponse();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw EngineErrors.AiRuntimeUnavailable("O runtime de IA não respondeu a tempo.");
        }
        catch (Exception ex) when (IsTransportFault(ex))
        {
            throw TransportFault(ex);
        }
    }

    // O chamador vê um código do contrato, não a exceção do .NET.
    private static bool IsTransportFault(Exception ex) => ex is HttpRequestException or IOException or System.Text.Json.JsonException;

    private static EngineException TransportFault(Exception ex) =>
        ex is System.Text.Json.JsonException
            ? EngineErrors.AiRuntimeInvalidResponse()
            : EngineErrors.AiRuntimeUnavailable("O runtime de IA não respondeu.");

    public async Task ShutdownAsync()
    {
        Process? process;
        HttpClient? http;
        lock (_gate)
        {
            process = _process;
            http = _http;
            _process = null;
            _http = null;
        }

        http?.Dispose();
        if (process is null) return;
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException) { }

        try { await process.WaitForExitAsync(CancellationToken.None); }
        catch (InvalidOperationException) { }
        process.Dispose();
    }

    internal static Dictionary<string, string> PythonEnvironment(string token) => new(StringComparer.Ordinal)
    {
        ["MARILIZ_AI_TOKEN"] = token,
        ["PYTHONUNBUFFERED"] = "1",
        ["PYTHONIOENCODING"] = "utf-8",
        // O cliente de modelo do Python espera um pouco mais que o motor, que é quem corta a chamada ao provedor.
        ["MARILIZ_MODEL_CLIENT_TIMEOUT_SECONDS"] = ((int)ModelTimeouts.Client.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture),
        // A inteligência não fala com serviços de telemetria; o servidor também desliga, isto vale antes do primeiro import.
        ["LANGSMITH_TRACING"] = "false",
        ["LANGCHAIN_TRACING_V2"] = "false",
        ["LANGSMITH_OTEL_ENABLED"] = "false"
    };

    private async Task<bool> TryStartAsync(string python, string script, CancellationToken ct)
    {
        var port = LoopbackPort.Free();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var psi = new ProcessStartInfo(python)
        {
            WorkingDirectory = Path.GetDirectoryName(script)!,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        psi.ArgumentList.Add(script);
        psi.ArgumentList.Add("--host");
        psi.ArgumentList.Add("127.0.0.1");
        psi.ArgumentList.Add("--port");
        psi.ArgumentList.Add(port.ToString());
        // O Python termina sozinho se este processo morrer; sem isso, um motor finalizado à força o deixaria vivo.
        psi.ArgumentList.Add("--parent-pid");
        psi.ArgumentList.Add(Environment.ProcessId.ToString());
        // As chaves de modelo ficam no motor, que faz as chamadas; o Python não precisa de nenhum segredo herdado.
        ChildEnvironment.Apply(psi.Environment, inheritedSecrets: null, PythonEnvironment(token));

        Process process;
        try { process = Process.Start(psi) ?? throw new InvalidOperationException(); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            return false;
        }

        var forwarded = 0;
        process.ErrorDataReceived += (_, line) =>
        {
            if (string.IsNullOrWhiteSpace(line.Data) || Interlocked.Increment(ref forwarded) > MaxDiagnosticLines) return;
            var text = line.Data.Length > MaxDiagnosticLength ? line.Data[..MaxDiagnosticLength] + "…" : line.Data;
            lock (_diagnostics) _diagnostics.WriteLine(DiagnosticPrefix + text);
        };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try { process.StandardInput.Close(); }
        catch (IOException) { }

        var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/"), Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        lock (_gate)
        {
            _process = process;
            _http = http;
        }

        if (await WaitUntilHealthyAsync(ct)) return true;
        await ShutdownAsync();
        return false;
    }

    // Um Python travado não segura quem chama.
    private async Task<bool> PingAsync(CancellationToken ct)
    {
        HttpClient? http;
        Process? process;
        lock (_gate)
        {
            http = _http;
            process = _process;
        }
        if (http is null || process is null || process.HasExited) return false;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(PingTimeout);
        try
        {
            using var response = await http.GetAsync("health", timeout.Token);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return false;
        }
    }

    // A primeira importação do LangGraph sem bytecode pronto leva alguns segundos (medido: 2,5 s).
    private async Task<bool> WaitUntilHealthyAsync(CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + StartupBudget;
        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            if (await PingAsync(ct)) return true;
            lock (_gate)
            {
                if (_process is null or { HasExited: true }) return false;
            }
            await Task.Delay(100, ct);
        }

        return false;
    }

    private async Task<JsonObject> PostAsync(string path, JsonObject body, CancellationToken ct)
    {
        HttpClient? http;
        lock (_gate) http = _http;
        if (http is null) throw EngineErrors.AiRuntimeUnavailable("O runtime de IA não está disponível nesta máquina.");

        try
        {
            using var content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            using var response = await http.PostAsync(path, content, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode || JsonNode.Parse(text) is not JsonObject ack)
                throw EngineErrors.AiRuntimeInvalidResponse();
            return ack;
        }
        // O tempo do HttpClient estourando chega como cancelamento; o chamador vê um código do contrato, não a exceção.
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw EngineErrors.AiRuntimeUnavailable("O runtime de IA não respondeu a tempo.");
        }
        catch (Exception ex) when (IsTransportFault(ex))
        {
            throw TransportFault(ex);
        }
    }
}
