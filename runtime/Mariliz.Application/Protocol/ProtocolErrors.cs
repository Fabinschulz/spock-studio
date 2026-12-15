using Mariliz.Application.Execution;

namespace Mariliz.Application.Protocol;

public static class ProtocolErrors
{
    /// <summary>Parâmetro que a pessoa ou o agente mandou e o motor não aceita; a mensagem diz o que corrigir.</summary>
    public static EngineException Invalid(string message) => new(ProtocolErrorCodes.InvalidParams, message);
}
