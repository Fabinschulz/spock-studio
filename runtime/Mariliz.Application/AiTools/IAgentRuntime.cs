using Mariliz.Application.Execution;

namespace Mariliz.Application.AiTools;

/// <summary>
/// Runtime oficial de agente: hoje só a CLI em modo leitura. Escrita no repositório e App Server/SDK não existem neste contrato.
/// </summary>
public interface IAgentRuntime
{
    AgentRuntimeHonesty Honesty { get; }

    RunHandle Start(string projectId, string toolId, string prompt);
}

/// <param name="ReadOnlyCli">A CLI instalada corre em modo só de leitura.</param>
/// <param name="Write">Falso: o Spock não grava o repositório por este runtime.</param>
/// <param name="AppServer">Falso: não há cliente de App Server nem SDK de IDE.</param>
/// <param name="Surface">Sempre <c>cli</c> nesta versão.</param>
public sealed record AgentRuntimeHonesty(bool ReadOnlyCli, bool Write, bool AppServer, string Surface);
