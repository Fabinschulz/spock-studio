namespace Mariliz.Application.Quality.Assessment;

/// <summary>Quem recebe os quadros que o executor tira da página enquanto o plano roda.</summary>
public interface ILiveFrameSink
{
    void Publish(string scenarioId, int scenarioIndex, int stepIndex, string stepKind, byte[] jpeg, string? url = null);
}
