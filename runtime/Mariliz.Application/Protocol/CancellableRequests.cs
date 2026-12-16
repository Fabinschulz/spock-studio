using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace Mariliz.Application.Protocol;

/// <summary>
/// O botão de parar da tela: um pedido longo que mandou <c>progressId</c> pode ser cancelado por <c>progress.cancel</c> com o
/// mesmo id. Só o canal que fez o pedido o cancela; o pedido decide o que é parar (o Boot fica interrompido e pode ser retomado,
/// o turno de conversa termina sem gravar a resposta).
/// </summary>
internal sealed partial class CancellableRequests
{
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _running = new(StringComparer.Ordinal);

    [GeneratedRegex("^[A-Za-z0-9_-]{1,64}$")]
    private static partial Regex IdPattern();

    public static bool IsValidId(string? id) => id is not null && IdPattern().IsMatch(id);

    private static string Key(ChannelIdentity channel, string progressId) => $"{channel.Channel}\n{progressId}";

    /// <summary>Roda o pedido com um token que <see cref="Cancel"/> dispara. Um id já em uso por outro pedido não é tomado: aquele segue cancelável.</summary>
    public async Task<T> RunAsync<T>(ChannelIdentity channel, string progressId, CancellationToken ct, Func<CancellationToken, Task<T>> run)
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var key = Key(channel, progressId);
        var registered = _running.TryAdd(key, source);
        try
        {
            return await run(source.Token);
        }
        finally
        {
            if (registered) _running.TryRemove(new KeyValuePair<string, CancellationTokenSource>(key, source));
        }
    }

    /// <summary>Falso quando não há pedido com esse id neste canal (já terminou, ou nunca existiu).</summary>
    public bool Cancel(ChannelIdentity channel, string progressId)
    {
        if (!_running.TryGetValue(Key(channel, progressId), out var source)) return false;
        try
        {
            source.Cancel();
            return true;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }
}
