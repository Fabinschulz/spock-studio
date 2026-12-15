namespace Mariliz.Application.Quality.Assessment;

/// <summary>O que o executor consulta antes de cada passo: se a pessoa pediu uma pausa, ele espera aqui.</summary>
public interface IExecutionPause
{
    bool IsPaused { get; }

    /// <summary>Volta quando a pausa acaba. Só o cancelamento da execução interrompe a espera: parar uma execução pausada tem de funcionar.</summary>
    Task WaitUntilResumedAsync(CancellationToken ct);
}
