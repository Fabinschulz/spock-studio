using System.Net;
using System.Text;
using System.Text.Json;
using Mariliz.Application.Network;
using Mariliz.Application.Ports;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Quality.Assessment;

/// <summary>
/// Uma requisição já resolvida. Classe, e não record: o corpo e a credencial podem trazer a senha de teste, e um record imprime
/// todos os campos.
/// </summary>
public sealed class ApiCall(NetworkScope scope, Uri baseUrl, PlanStep step, IReadOnlyList<DeclaredWrite> writes, TimeSpan timeout)
{
    public NetworkScope Scope { get; } = scope;

    public Uri BaseUrl { get; } = baseUrl;

    public PlanStep Step { get; } = step;

    public IReadOnlyList<DeclaredWrite> Writes { get; } = writes;

    public TimeSpan Timeout { get; } = timeout;

    // O corpo com os marcadores da credencial já trocados (e escapados para JSON).
    public string? Body { get; init; }

    public AssessmentCredentials? Credentials { get; init; }

    public override string ToString() => "[requisição de API]";
}

/// <param name="Evidence">O que se grava como evidência: método, caminho, status, tipo e a conferência da forma. Nunca o corpo da resposta.</param>
public sealed record ApiOutcome(BrowserStepResult Result, string Evidence);

/// <summary>
/// O passo <c>request</c>: uma chamada à API da aplicação, feita pelo motor sob a mesma guarda de rede do navegador. O nome é
/// conferido a cada salto e a conexão vai ao IP conferido; uma escrita só sai se o cenário a declarou; o redirecionamento de uma
/// leitura é seguido só dentro da própria origem, e um que vai para fora dela é conferido pela guarda e não seguido.
/// O corpo da resposta é lido só para conferir a forma, até o limite, e nunca é gravado nem devolvido.
/// </summary>
public sealed class ApiStepRunner(NetworkScopeGuard guard, IApiTransport transport)
{
    public const int MaxRedirects = 3;
    public const int MaxBodyBytes = 1024 * 1024;

    private static readonly string[] ReadMethods = ["GET", "HEAD"];

    public async Task<ApiOutcome> RunAsync(ApiCall call, CancellationToken ct)
    {
        var step = call.Step;
        var method = step.Method ?? "GET";
        var write = !ReadMethods.Contains(method);
        var line = $"requisição: {method} {step.Path}";

        // O plano já foi conferido, mas o que sai do motor é conferido de novo: o caminho nunca muda a origem.
        if (!Uri.TryCreate(call.BaseUrl, step.Path, out var url) || NetworkOrigins.Of(url) != NetworkOrigins.Of(call.BaseUrl))
            return Fail(StepStates.Blocked, NetworkDenials.Origin, "O caminho sai da origem da aplicação.", line);

        if (write && !call.Writes.Any(declared => declared.Method == method && declared.Path == url.AbsolutePath))
            return Fail(StepStates.Unmet, ExecutionCodes.UndeclaredWrite, $"{method} {url.AbsolutePath} não foi declarado pelo cenário.", line);

        ApiTransportReply reply;
        var origin = NetworkOrigins.Of(url);
        string? redirectNote = null;
        var hops = 0;
        while (true)
        {
            var decision = await guard.CheckAsync(call.Scope, url, write, ct);
            if (!decision.Allowed) return Fail(StepStates.Blocked, decision.Code!, decision.Message, line);

            var request = new ApiTransportRequest(method, url, Pick(decision.Addresses), call.Timeout, MaxBodyBytes)
            {
                JsonBody = call.Body,
                Basic = step.Auth == ApiPlan.BasicAuth && call.Credentials is { } credentials ? (credentials.Username, credentials.Password) : null
            };
            try
            {
                reply = await transport.SendAsync(request, ct);
            }
            catch (ApiTransportException failure)
            {
                return failure.Code switch
                {
                    ApiTransportFailures.Timeout => Fail(StepStates.Unmet, ExecutionCodes.ApiTimeout, "A API não respondeu no prazo do passo.", line),
                    ApiTransportFailures.Tls => Fail(StepStates.Blocked, ExecutionCodes.ApiTls, "A conexão segura falhou: o certificado da API não foi aceito. O Spock não desliga essa conferência.", line),
                    _ => Fail(StepStates.Blocked, ExecutionCodes.ApiUnreachable, "Não foi possível conectar à API.", line)
                };
            }

            if (reply.Status is < 300 or >= 400 || reply.Location is not { Length: > 0 } location || write) break;
            if (!Uri.TryCreate(url, location, out var next)) break;
            if (NetworkOrigins.Of(next) != origin)
            {
                // Para fora da origem não se segue (a credencial ficaria na mão de outro servidor), mas a guarda diz se o destino era proibido.
                var outside = await guard.CheckAsync(call.Scope, next, write: false, ct);
                if (!outside.Allowed) return Fail(StepStates.Blocked, outside.Code!, outside.Message, line);
                redirectNote = $"redirecionou para {NetworkOrigins.Display(next)}, que é outra origem: não seguido";
                break;
            }
            if (++hops > MaxRedirects)
                return Fail(StepStates.Unmet, ExecutionCodes.ExpectationNotMet, $"A API redirecionou mais de {MaxRedirects} vezes seguidas.", line);
            url = next;
        }

        return Judge(step, method, line, reply, hops, redirectNote);
    }

    private static ApiOutcome Judge(PlanStep step, string method, string line, ApiTransportReply reply, int hops, string? redirectNote)
    {
        var evidence = new StringBuilder(line).Append('\n');
        evidence.Append($"resposta: {reply.Status} (esperado {step.Status})\n");
        evidence.Append($"tipo: {reply.ContentType ?? "não informado"}\n");
        evidence.Append($"corpo: {reply.Body.Length}{(reply.Truncated ? "+" : "")} bytes\n");
        if (hops > 0) evidence.Append($"redirecionamentos seguidos: {hops}\n");
        if (redirectNote is not null) evidence.Append($"{redirectNote}\n");

        if (reply.Status != step.Status)
        {
            var detail = redirectNote is null ? $"A API respondeu {reply.Status}, e o esperado era {step.Status}." : $"A API respondeu {reply.Status} ({redirectNote}), e o esperado era {step.Status}.";
            return new ApiOutcome(new BrowserStepResult(StepStates.Unmet, ExecutionCodes.ExpectationNotMet, detail), evidence.ToString());
        }
        if (step.Shape is not { Count: > 0 } shape || method == "HEAD")
            return new ApiOutcome(new BrowserStepResult(StepStates.Done), evidence.ToString());

        if (reply.Truncated)
        {
            evidence.Append("forma: não conferida, o corpo passa do limite\n");
            return new ApiOutcome(new BrowserStepResult(StepStates.Unmet, ExecutionCodes.ExpectationNotMet, "O corpo da resposta passa do limite de leitura: a forma não foi conferida."), evidence.ToString());
        }

        var results = ApiShape.Check(reply.Body, shape);
        evidence.Append("forma:\n");
        foreach (var result in results) evidence.Append($"  {result.Describe()}\n");
        var missed = results.FirstOrDefault(result => !result.Ok);
        return missed is null
            ? new ApiOutcome(new BrowserStepResult(StepStates.Done), evidence.ToString())
            : new ApiOutcome(new BrowserStepResult(StepStates.Unmet, ExecutionCodes.ExpectationNotMet, $"A forma do corpo não confere em {missed.Path}: esperado {missed.Expected}, veio {missed.Observed}."), evidence.ToString());
    }

    private static ApiOutcome Fail(string state, string code, string? detail, string line) =>
        new(new BrowserStepResult(state, code, detail), $"{line}\nresposta: nenhuma ({code})\n");

    // "localhost" costuma resolver primeiro para o IPv6 enquanto o servidor escuta só no IPv4: prefere o IPv4 conferido.
    private static IPAddress Pick(IReadOnlyList<IPAddress> addresses) =>
        addresses.FirstOrDefault(address => !AddressGuard.Canonical(address).Contains(':')) ?? addresses[0];
}

/// <param name="Observed">O tipo que o corpo tem no caminho, ou "ausente". Nunca o valor.</param>
public sealed record ShapeResult(string Path, string Expected, string Observed)
{
    public bool Ok => Expected == Observed;

    public string Describe() => Ok ? $"{Path} {Expected}: ok" : $"{Path} {Expected}: veio {Observed}";
}

/// <summary>A forma de um corpo JSON: o tipo em cada caminho, sem levar valor nenhum para fora.</summary>
public static class ApiShape
{
    public const string Missing = "ausente";
    public const string NotJson = "corpo que não é JSON";

    public static IReadOnlyList<ShapeResult> Check(byte[] body, IReadOnlyList<ShapeCheck> checks)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 64 });
        }
        catch (JsonException)
        {
            return [.. checks.Select(check => new ShapeResult(check.Path, check.Type, NotJson))];
        }
        using (document)
            return [.. checks.Select(check => new ShapeResult(check.Path, check.Type, TypeAt(document.RootElement, check.Path)))];
    }

    private static string TypeAt(JsonElement root, string path)
    {
        var node = root;
        if (path != "$")
        {
            foreach (var segment in path.Split('.'))
            {
                if (node.ValueKind == JsonValueKind.Object && node.TryGetProperty(segment, out var property)) node = property;
                else if (node.ValueKind == JsonValueKind.Array && int.TryParse(segment, out var index) && index >= 0 && index < node.GetArrayLength()) node = node[index];
                else return Missing;
            }
        }
        return node.ValueKind switch
        {
            JsonValueKind.String => "string",
            JsonValueKind.Number => "number",
            JsonValueKind.True or JsonValueKind.False => "boolean",
            JsonValueKind.Object => "object",
            JsonValueKind.Array => "array",
            _ => "null"
        };
    }
}
