using System.Text.RegularExpressions;
using Mariliz.Application.Boot;

namespace Mariliz.Application.Protocol;

/// <summary>
/// Quando a tela manda um <c>progressId</c>, o andamento de um pedido longo sai como eventos desse canal enquanto ele roda
/// (o pedido só responde no fim). Sem ele, ou numa sessão sem canal de eventos, nada é publicado.
/// </summary>
internal static partial class ProgressChannel
{
    [GeneratedRegex("^[A-Za-z0-9_-]{1,64}$")]
    private static partial Regex IdPattern();

    public static BootProgressSink? From(RequestParams p, EventRelay? relay)
    {
        var id = p.OptionalStr("progressId");
        if (id is null) return null;
        if (!IdPattern().IsMatch(id))
            throw new ParamException("'progressId' precisa ter até 64 caracteres entre letras, números, '-' e '_'.");
        if (relay is null) return null;
        var seq = 0;
        return (type, data) => relay.Emit(id, Interlocked.Increment(ref seq), type, data, DateTimeOffset.UtcNow);
    }
}
