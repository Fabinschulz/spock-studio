using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Models.Local;

namespace Mariliz.Infrastructure.Local;

// Fala com o Ollama que já roda no computador, só em loopback. O Ollama confere os arquivos baixados e retoma de onde parou, então
// o Spock não guarda hash nem arquivo parcial.
public sealed class OllamaEngine(HttpMessageHandler? handler = null) : ILocalModelEngine, IDisposable
{
    // Responder "o motor está desligado" tem de ser rápido: a tela pergunta toda vez que abre.
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(2);

    private readonly HttpClient _http = NewClient(handler);

    public LocalEngineSpec Spec => LocalEngines.Ollama;

    public async Task<LocalEngineProbe> ProbeAsync(CancellationToken ct)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(ProbeTimeout);
        try
        {
            using var response = await _http.GetAsync(new Uri(Spec.Endpoint, "/api/tags"), budget.Token);
            if (!response.IsSuccessStatusCode) return new LocalEngineProbe(false, []);
            var document = JsonNode.Parse(await response.Content.ReadAsStringAsync(budget.Token)) as JsonObject;
            var names = document?["models"] is JsonArray models
                ? models.Select(model => model?["name"]?.GetValue<string>()).OfType<string>().ToList()
                : [];
            return new LocalEngineProbe(true, names);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException
                                   || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return new LocalEngineProbe(false, []);
        }
    }

    public async Task PullAsync(string modelRef, IProgress<LocalPullProgress> progress, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(Spec.Endpoint, "/api/pull")) { Content = Body(modelRef, stream: true) };
        try
        {
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode) throw Failed(response.StatusCode);

            // Cada camada do modelo tem o seu total; a soma é o que a pessoa entende como "o download".
            var layers = new Dictionary<string, (long Total, long Completed)>(StringComparer.Ordinal);
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var reader = new StreamReader(stream);
            while (await reader.ReadLineAsync(ct) is { } line)
            {
                if (line.Length == 0) continue;
                var step = JsonNode.Parse(line) as JsonObject;
                if (step?["error"]?.GetValue<string>() is { Length: > 0 })
                    throw new EngineException("LOCAL_MODEL_PULL_FAILED", "O Ollama não conseguiu baixar o modelo. Confira a conexão e o espaço em disco.");

                var status = step?["status"]?.GetValue<string>() ?? "";
                if (step?["digest"]?.GetValue<string>() is { Length: > 0 } digest && step["total"] is JsonValue total)
                    layers[digest] = (total.GetValue<long>(), step["completed"] is JsonValue done ? done.GetValue<long>() : 0);

                progress.Report(new LocalPullProgress(status, layers.Values.Sum(layer => layer.Completed), layers.Values.Sum(layer => layer.Total)));
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException)
        {
            throw new EngineException("LOCAL_ENGINE_UNAVAILABLE", "A conexão com o Ollama caiu durante o download. Tente de novo: ele retoma de onde parou.");
        }
    }

    public async Task RemoveAsync(string modelRef, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, new Uri(Spec.Endpoint, "/api/delete")) { Content = Body(modelRef, stream: false) };
        try
        {
            using var response = await _http.SendAsync(request, ct);
            // Apagar o que já não existe é o resultado que a pessoa queria.
            if (!response.IsSuccessStatusCode && response.StatusCode != System.Net.HttpStatusCode.NotFound) throw Failed(response.StatusCode);
        }
        catch (HttpRequestException)
        {
            throw new EngineException("LOCAL_ENGINE_UNAVAILABLE", "O Ollama não está respondendo. Abra o Ollama e tente de novo.");
        }
    }

    public void Dispose() => _http.Dispose();

    // O nome vai nos dois campos: versões antigas do Ollama leem "name", as novas "model".
    private static StringContent Body(string modelRef, bool stream)
    {
        var body = new JsonObject { ["model"] = modelRef, ["name"] = modelRef };
        if (stream) body["stream"] = true;
        return new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
    }

    private static EngineException Failed(System.Net.HttpStatusCode status) =>
        new("LOCAL_ENGINE_ERROR", $"O Ollama recusou o pedido (HTTP {(int)status}).");

    // O prazo é de quem chama: um download de vários GB não cabe num timeout do cliente.
    private static HttpClient NewClient(HttpMessageHandler? handler)
    {
        var http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        http.Timeout = Timeout.InfiniteTimeSpan;
        return http;
    }
}
