using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Infrastructure.ModelFormats;

namespace Mariliz.Infrastructure;

// A chave vai no cabeçalho e não entra na mensagem de erro. O formato é escolhido pelo provedor do endereço, nunca pelo chamador.
public sealed class HttpsModelTransport : IModelTransport, IModelChatTransport, IDisposable
{
    private readonly HttpClient _http;

    public HttpsModelTransport(HttpMessageHandler? handler = null)
    {
        // A chave vai em cabeçalho próprio (x-api-key, x-goog-api-key), que o .NET não tira num redirect para outro host.
        _http = HttpClients.NoRedirect(handler);
        // O prazo é de quem chama (o ModelGateway põe um em cada operação: prova 10 s, conversa 30 s). Um prazo próprio aqui, menor que
        // o da conversa, a cortaria antes da hora.
        _http.Timeout = Timeout.InfiniteTimeSpan;
    }

    internal TimeSpan RequestTimeout => _http.Timeout;

    public async Task<ModelTransportResult> SendAsync(Uri endpoint, string key, string prompt, int maxTokens, CancellationToken ct)
    {
        var provider = Allowed(endpoint);
        var reply = await ExchangeAsync(provider, key, provider.DefaultModel, new ChatRequest([new ChatMessage("user", prompt)], maxTokens, false), ct);
        return new ModelTransportResult(reply.Text, reply.TotalTokens);
    }

    public async Task<ChatTransportResult> SendChatAsync(Uri endpoint, string key, string model, ChatRequest chat, CancellationToken ct)
    {
        var provider = Allowed(endpoint);
        var reply = await ExchangeAsync(provider, key, model, chat, ct);
        return new ChatTransportResult(reply.Text, reply.Version.Length > 0 ? reply.Version : model, reply.InputTokens, reply.OutputTokens, reply.ToolCalls);
    }

    // Pedido em JSON e provedor sem leitura aos poucos seguem de uma vez: o texto parcial de um JSON não serve para quem olha.
    public async Task<ChatTransportResult> StreamChatAsync(Uri endpoint, string key, string model, ChatRequest chat, Action<string> onText, CancellationToken ct)
    {
        var provider = Allowed(endpoint);
        var format = ModelFormatRegistry.For(provider);
        if (chat.JsonObject || format.Stream(provider) is not { } stream)
            return await SendChatAsync(endpoint, key, model, chat, ct);
        var reply = await StreamAsync(provider, format, stream, key, model, chat, onText, ct);
        return new ChatTransportResult(reply.Text, reply.Version.Length > 0 ? reply.Version : model, reply.InputTokens, reply.OutputTokens, reply.ToolCalls);
    }

    private async Task<ModelReply> StreamAsync(ModelProvider provider, IModelFormat format, IModelStream stream, string key, string model,
        ChatRequest chat, Action<string> onText, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, format.StreamUrl(provider, model));
        format.Authenticate(request, key);
        var body = format.Body(model, chat);
        stream.Prepare(body);
        request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
        {
            throw new EngineException("MODEL_UNAVAILABLE", $"O modelo não pôde ser contactado ({Cause(ex)}).");
        }

        using (response)
        {
            // Recusa e erro vêm como resposta inteira, não como eventos: a mesma leitura da chamada de uma vez.
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType != "text/event-stream")
            {
                var text = await response.Content.ReadAsStringAsync(ct);
                ThrowIfRefused(format, response.StatusCode, text);
                if ((int)response.StatusCode >= 500)
                    throw new EngineException("MODEL_OVERLOADED", $"O provedor está indisponível ou sobrecarregado agora (HTTP {(int)response.StatusCode}).");
                return ReadReply(format, response.IsSuccessStatusCode, text);
            }

            try
            {
                await using var content = await response.Content.ReadAsStreamAsync(ct);
                using var reader = new StreamReader(content, Encoding.UTF8);
                var data = new StringBuilder();
                while (await reader.ReadLineAsync(ct) is { } line)
                {
                    if (line.Length == 0) Dispatch(stream, data, onText);
                    else if (line.StartsWith("data:", StringComparison.Ordinal))
                        data.Append(data.Length > 0 ? "\n" : "").Append(line.AsSpan(5).TrimStart(' '));
                }
                Dispatch(stream, data, onText);
                return format.Read(stream.Document());
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException)
            {
                throw new EngineException("MODEL_UNAVAILABLE", $"A conexão com o modelo caiu no meio da resposta ({Cause(ex)}).");
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
            {
                throw new EngineException("MODEL_INVALID_RESPONSE", $"O modelo respondeu fora do contrato ({ex.GetType().Name}).");
            }
        }
    }

    // Um evento SSE termina na linha em branco; "[DONE]" é só o fim do OpenAI.
    private static void Dispatch(IModelStream stream, StringBuilder data, Action<string> onText)
    {
        if (data.Length == 0) return;
        var raw = data.ToString();
        data.Clear();
        if (raw == "[DONE]") return;
        if (JsonNode.Parse(raw) is not JsonObject chunk) throw new FormatException("Evento fora de um objeto JSON.");
        var piece = stream.Push(chunk);
        if (piece.Length > 0) onText(piece);
    }

    private async Task<ModelReply> ExchangeAsync(ModelProvider provider, string key, string model, ChatRequest chat, CancellationToken ct)
    {
        var jsonObject = chat.JsonObject;
        var format = ModelFormatRegistry.For(provider);
        using var request = new HttpRequestMessage(HttpMethod.Post, format.Url(provider, model));
        format.Authenticate(request, key);
        request.Content = new StringContent(format.Body(model, chat).ToJsonString(), Encoding.UTF8, "application/json");

        try
        {
            using var response = await _http.SendAsync(request, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            ThrowIfRefused(format, response.StatusCode, text);
            // Um 5xx é do lado do provedor (ou do gateway na frente dele), não uma resposta fora do contrato; o corpo não é repetido.
            if ((int)response.StatusCode >= 500)
                throw new EngineException("MODEL_OVERLOADED", $"O provedor está indisponível ou sobrecarregado agora (HTTP {(int)response.StatusCode}).");
            var reply = ReadReply(format, response.IsSuccessStatusCode, text);
            return jsonObject ? reply with { Text = JsonReply.Extract(reply.Text) } : reply;
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or FormatException)
        {
            // Só a falha de conexão chega aqui; dizer a causa (DNS, TLS, proxy) é o que deixa a pessoa agir. Nunca a mensagem da exceção,
            // que pode trazer o endereço ou o cabeçalho.
            throw new EngineException("MODEL_UNAVAILABLE", $"O modelo não pôde ser contactado ({Cause(ex)}).");
        }
    }

    // Uma resposta que chegou mas não é um JSON do formato esperado é do provedor (ou de um gateway na frente dele), não da conexão.
    private static ModelReply ReadReply(IModelFormat format, bool success, string text)
    {
        try
        {
            if (!success || JsonNode.Parse(text) is not JsonObject document)
                throw new EngineException("MODEL_INVALID_RESPONSE", "O modelo respondeu fora do contrato.");
            return format.Read(document);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            throw new EngineException("MODEL_INVALID_RESPONSE", $"O modelo respondeu fora do contrato ({ex.GetType().Name}).");
        }
    }

    private static string Cause(Exception ex) =>
        ex is HttpRequestException { HttpRequestError: not HttpRequestError.Unknown } http ? http.HttpRequestError.ToString() : ex.GetType().Name;

    // O corpo da resposta não é repetido: ele pode citar a chave.
    private static void ThrowIfRefused(IModelFormat format, HttpStatusCode status, string body)
    {
        if (format.RefusesKey(status, body))
            throw new EngineException("MODEL_AUTH_FAILED", "O provedor recusou a chave.");
        if (status == HttpStatusCode.TooManyRequests)
            throw new EngineException("MODEL_RATE_LIMITED", "O provedor limitou o uso desta chave agora. Tente de novo em instantes.");
    }

    // Qualquer endereço fora da lista é recusado antes de a chave sair.
    private static ModelProvider Allowed(Uri endpoint) =>
        ModelProviders.ByEndpoint(endpoint) ?? throw new EngineException("MODEL_ENDPOINT_DENIED", "O destino do modelo não é permitido.");

    public void Dispose() => _http.Dispose();
}
