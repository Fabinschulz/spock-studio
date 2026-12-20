namespace Mariliz.Application.Readiness;

/// <summary>
/// As rodadas de prontidão de uma tarefa, uma imutável por arquivo. Quem muda o estado lê a última e grava a seguinte dentro de <see cref="Locked{T}"/>:
/// responder e reavaliar não podem se cruzar entre o app, o MCP e o launcher.
/// </summary>
public interface IReadinessStore
{
    T Locked<T>(string projectId, Func<T> action);

    /// <summary>Todas as rodadas válidas da tarefa, da primeira à última. Uma rodada ilegível ou adulterada (hash que não confere) vai para quarentena e some da lista.</summary>
    IReadOnlyList<ReadinessRound> Rounds(string projectId, string taskKey);

    void Save(ReadinessRound round);
}
