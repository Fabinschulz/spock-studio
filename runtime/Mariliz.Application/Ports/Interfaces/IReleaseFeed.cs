namespace Mariliz.Application.Ports;

public interface IReleaseFeed
{
    /// <summary>O JSON da última release publicada do Spock, ou nulo quando o canal ainda não tem nenhuma. Qualquer outra falha chega como exceção.</summary>
    Task<string?> LatestAsync(CancellationToken ct);
}
