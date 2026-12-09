using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web;
using Mariliz.Application.Integrations;

namespace Mariliz.Infrastructure.Integrations;

// A porta de retorno do login: só em 127.0.0.1, numa porta livre, e só enquanto a pessoa está entrando.
public sealed class LoopbackOAuthCallbackHost : IOAuthCallbackHost
{
    public const string CallbackPath = "/callback";
    private const int Attempts = 5;

    public IOAuthCallbackListener Open()
    {
        // Há uma janela entre achar a porta livre e abri-la; outro programa pode ocupá-la, então tenta de novo.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return new LoopbackOAuthCallback(LoopbackPort.Free());
            }
            catch (HttpListenerException) when (attempt < Attempts)
            {
            }
            catch (HttpListenerException)
            {
                throw IntegrationErrors.Unavailable();
            }
        }
    }
}

internal sealed class LoopbackOAuthCallback : IOAuthCallbackListener
{
    private const int MaxValueLength = 4096;

    private readonly HttpListener _listener = new();
    private readonly int _port;

    public LoopbackOAuthCallback(int port)
    {
        _port = port;
        RedirectUri = new Uri($"http://127.0.0.1:{port}{LoopbackOAuthCallbackHost.CallbackPath}");
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        _listener.Start();
    }

    public Uri RedirectUri { get; }

    public async Task<IReadOnlyDictionary<string, string>> WaitAsync(string expectedState, TimeSpan timeout, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        // GetContextAsync não aceita token: cancelar fecha o ouvinte, e a espera termina com exceção.
        using var registration = limit.Token.Register(() => { try { _listener.Close(); } catch (ObjectDisposedException) { } });

        while (true)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                ct.ThrowIfCancellationRequested();
                throw IntegrationErrors.OAuthTimeout();
            }

            if (Accept(context, expectedState) is { } query) return query;
        }
    }

    // Só um GET em /callback com o state certo é o retorno do navegador. O resto recebe recusa e a espera continua.
    private IReadOnlyDictionary<string, string>? Accept(HttpListenerContext context, string expectedState)
    {
        var request = context.Request;
        try
        {
            if (request.HttpMethod != "GET" || request.Url?.AbsolutePath != LoopbackOAuthCallbackHost.CallbackPath
                || request.Url.Host != "127.0.0.1" || request.Url.Port != _port)
            {
                Reply(context, 404, "Não encontrado.");
                return null;
            }

            var query = new Dictionary<string, string>(StringComparer.Ordinal);
            var parsed = HttpUtility.ParseQueryString(request.Url.Query);
            foreach (var key in parsed.AllKeys.OfType<string>())
            {
                var value = parsed[key] ?? "";
                if (value.Length <= MaxValueLength) query[key] = value;
            }

            if (!query.TryGetValue("state", out var state)
                || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(state), Encoding.UTF8.GetBytes(expectedState)))
            {
                Reply(context, 400, "Pedido inválido.");
                return null;
            }

            Reply(context, 200, query.ContainsKey("error")
                ? "A autorização não foi concluída. Você pode fechar esta aba e voltar ao Spock Studio."
                : "Pronto. Você pode fechar esta aba e voltar ao Spock Studio.");
            return query;
        }
        catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
        {
            return null;
        }
    }

    private static void Reply(HttpListenerContext context, int status, string message)
    {
        var bytes = Encoding.UTF8.GetBytes(
            $"<!doctype html><html lang=\"pt-BR\"><meta charset=\"utf-8\"><title>Spock Studio</title><body><p>{HttpUtility.HtmlEncode(message)}</p></body></html>");
        var response = context.Response;
        response.StatusCode = status;
        response.ContentType = "text/html; charset=utf-8";
        // O endereço de retorno traz o código de autorização: nada de cache, e nenhum outro site o recebe como origem.
        response.Headers["Cache-Control"] = "no-store";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.ContentLength64 = bytes.Length;
        response.OutputStream.Write(bytes);
        response.Close();
    }

    public void Dispose()
    {
        try
        {
            _listener.Close();
        }
        catch (ObjectDisposedException)
        {
        }
    }
}
