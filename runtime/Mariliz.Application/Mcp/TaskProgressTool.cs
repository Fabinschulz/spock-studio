using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Protocol;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Workspace;
using static Mariliz.Application.Mcp.McpSchema;

namespace Mariliz.Application.Mcp;

/// <summary>
/// O aviso barato do agente: "comecei", "avancei", "terminei", "falhei" ou "travei", com uma frase. O Spock não vê o agente quando ele roda fora do aplicativo
/// (Claude Code, IDE, Cursor, Codex, um script); sem este aviso a tela de Execução só enxerga o que o git mostra. Grava em <c>agent-run.json</c>, ao lado do
/// <c>environment.json</c> do ambiente da tarefa, e nada mais: não toca o ciclo da tarefa, não aprova, não pula passo, não abre PR. Quem não está na pasta de um
/// ambiente do Spock informa <c>branch</c>.
/// </summary>
public sealed class TaskProgressTool(Func<WorkspaceAuthorizer> workspaces, AgentActivityService activity, string workingDirectory, IReadOnlySet<string> scope,
    IAuditLog? audit = null)
{
    public const string Name = "spock_task_progress";

    public static readonly McpToolInfo Info = new(
        Name, "Avisar o andamento da tarefa",
        "Avisa o Spock em que ponto você está na tarefa, para a tela mostrar a verdade sem a pessoa precisar perguntar: phase=started ao começar a implementar, " +
        "phase=progress nos marcos (plano pronto, testes passando, validação), phase=done ao terminar (com prNumber e prUrl se abriu o pull request), " +
        "phase=failed se não conseguiu e phase=blocked se parou esperando a pessoa. 'note' é uma frase curta e sem segredo. Só registra o seu andamento ao lado do " +
        "ambiente da tarefa: não aprova, não pula passo e não abre pull request (para registrar o resultado de um passo do ciclo, use spock_task_register). " +
        "Barata: chame sem medo, mas nunca mande segredo, token nem trecho de código.",
        new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["phase"] = Enum("Em que ponto você está.", [.. AgentPhases.All]),
                ["note"] = new JsonObject
                {
                    ["type"] = "string", ["maxLength"] = AgentActivityRules.MaxNote,
                    ["description"] = "Uma frase sobre o que acabou de acontecer ou o que trava (sem segredo, sem código)."
                },
                ["prNumber"] = new JsonObject { ["type"] = "integer", ["minimum"] = 1, ["description"] = "Com phase=done: o número do pull request que você abriu." },
                ["prUrl"] = new JsonObject { ["type"] = "string", ["maxLength"] = 300, ["description"] = "Com phase=done: o endereço https do pull request." },
                ["agent"] = new JsonObject { ["type"] = "string", ["maxLength"] = AgentActivityRules.MaxAgent, ["description"] = "Seu nome (Claude Code, Cursor, Codex). Sem ele, vale o nome que a IDE deu." },
                ["branch"] = new JsonObject
                {
                    ["type"] = "string", ["maxLength"] = 100,
                    ["description"] = "A branch da tarefa (spock/tipo/CHAVE-N-slug). Só quando você não está na pasta do ambiente da tarefa."
                },
                ["project"] = new JsonObject { ["type"] = "string", ["description"] = "Nome ou id do projeto, como em spock_list_projects. Só junto com 'branch'." }
            },
            ["required"] = new JsonArray("phase"),
            ["additionalProperties"] = false
        },
        OutputSchema: OutputSchema(), ReadOnly: false);

    public static JsonObject OutputSchema() => Root(new JsonObject
    {
        ["projectId"] = Text("Id da cópia de trabalho (p-)."),
        ["branch"] = Text("A branch da tarefa."),
        ["phase"] = Enum("O que ficou registrado.", [.. AgentPhases.All]),
        ["recordedAt"] = Text("Quando o Spock registrou o aviso (ISO 8601)."),
        ["startedAt"] = Text("Quando o trabalho começou (ISO 8601)."),
        ["milestones"] = Count("Quantos marcos o registro guarda (os mais recentes).")
    });

    public IReadOnlyList<McpTool> Tools() => [McpTool.Structured(Info, call => Task.FromResult(Record(call)))];

    private McpReply Record(McpCall call)
    {
        var phase = McpArguments.Text(call.Arguments, "phase", 20) ?? throw new McpToolException("'phase' é obrigatório.");
        var note = McpArguments.Text(call.Arguments, "note", AgentActivityRules.MaxNote);
        var agent = McpArguments.Text(call.Arguments, "agent", AgentActivityRules.MaxAgent) ?? call.Client;
        var number = call.Arguments["prNumber"] is null ? (int?)null : McpArguments.Number(call.Arguments, "prNumber", 1, 1, int.MaxValue);
        var url = McpArguments.Text(call.Arguments, "prUrl", 300);

        var (projectId, branch) = Resolve(call);
        try
        {
            var record = activity.Record(projectId, branch, phase, AgentSignalSources.Agent, note, agent, number, url);
            call.ProjectId = projectId;
            Audit(projectId, call.Client);
            var structured = new JsonObject
            {
                ["projectId"] = projectId, ["branch"] = branch, ["phase"] = phase, ["recordedAt"] = record.LastSignalAt.ToString("O"),
                ["startedAt"] = record.StartedAt.ToString("O"), ["milestones"] = record.Milestones.Count
            };
            var text = $"Andamento registrado na tarefa {branch}: {Label(phase)}." + (phase == AgentPhases.Done && number is null
                ? " Se abriu o pull request, avise de novo com prNumber e prUrl, ou deixe o Spock achá-lo pela branch."
                : "");
            return new McpReply(text, structured);
        }
        catch (EngineException ex) when (ex.Code is AgentErrors.NoEnvironment or AgentErrors.NotTaskBranch or AgentErrors.SecretRefused or ProtocolErrorCodes.InvalidParams)
        {
            throw new McpToolException(ex.Message, ex.Code == AgentErrors.NoEnvironment ? McpErrorCodes.ItemNotFound : McpErrorCodes.InvalidArgument);
        }
    }

    // Na pasta do ambiente a tarefa se identifica sozinha (o environment.json guarda projeto e branch); fora dela o agente diz qual é.
    private (string ProjectId, string Branch) Resolve(McpCall call)
    {
        var branch = McpArguments.Text(call.Arguments, "branch", 100);
        if (branch is null)
        {
            return activity.EnvironmentOf(workingDirectory)
                ?? throw new McpToolException("Esta pasta não é o ambiente de uma tarefa do Spock. Informe 'branch' (spock/tipo/CHAVE-N-slug) e, se preciso, 'project'.", McpErrorCodes.InvalidArgument);
        }
        var project = new McpProjectResolver(workspaces(), workingDirectory, scope).Resolve(McpArguments.Text(call.Arguments, "project", 200));
        return (project.ProjectId, branch);
    }

    private static string Label(string phase) => phase switch
    {
        AgentPhases.Started => "começou",
        AgentPhases.Progress => "em andamento",
        AgentPhases.Done => "terminou",
        AgentPhases.Failed => "falhou",
        _ => "bloqueado, esperando a pessoa"
    };

    private void Audit(string projectId, string? client)
    {
        if (audit is null) return;
        var detail = new JsonObject { ["projectId"] = projectId, ["tool"] = Name, ["items"] = 1, ["paths"] = new JsonArray(), ["files"] = 0 };
        if (client is not null) detail["client"] = client;
        audit.Record(AuditActions.IdeContextRead, detail);
    }
}
