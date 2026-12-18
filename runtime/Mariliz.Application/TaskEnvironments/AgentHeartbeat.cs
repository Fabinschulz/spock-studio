using Mariliz.Application.Mcp;

namespace Mariliz.Application.TaskEnvironments;

/// <summary>
/// O sinal de vida automático: toda ferramenta do Spock que o agente chama a partir da pasta de um ambiente de tarefa mostra que ele está lá, sem ele precisar
/// dizer nada. Grava no máximo uma vez a cada <see cref="Every"/> por servidor MCP, para um agente que chama dezenas de ferramentas por minuto não encher o disco.
/// Fora da pasta de um ambiente do Spock não faz nada.
/// </summary>
public sealed class AgentHeartbeat(AgentActivityService activity, string workingDirectory, TimeProvider time)
{
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(10);

    private readonly object _gate = new();
    private long _last;
    private (string ProjectId, string Branch)? _environment;

    public void Beat(string tool, string? client)
    {
        // O aviso explícito grava a si mesmo, com a fase e a nota; um sinal de vida em cima dele só repetiria o relógio.
        if (tool == TaskProgressTool.Name) return;

        (string ProjectId, string Branch) environment;
        lock (_gate)
        {
            var now = time.GetTimestamp();
            if (_last != 0 && time.GetElapsedTime(_last, now) < Every) return;
            _last = now;
            _environment ??= activity.EnvironmentOf(workingDirectory);
            if (_environment is not { } found) return;
            environment = found;
        }
        activity.Record(environment.ProjectId, environment.Branch, AgentPhases.Progress, AgentSignalSources.Mcp, null, client);
    }
}
