using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Audit;
using Mariliz.Application.Integrations;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;
using static Mariliz.Application.Mcp.McpSchema;

namespace Mariliz.Application.Mcp;

/// <summary>
/// O agente da IDE consulta e alimenta a tarefa do ciclo. <c>spock_task_status</c> só lê; <c>spock_task_register</c> registra o <b>progresso</b> de alguns
/// passos como declarado pelo agente (tipo, hash e referência; nunca o conteúdo) e conclui o passo se a guarda do passo deixar. As duas não alcançam decisão
/// nenhuma: o agente não aprova avaliação, não valida plano, não rejeita, não pula passo, não reabre, não muda tipo nem risco e não promove lição. Os métodos
/// <c>pipeline.decision.*</c>, <c>learning.*</c>, <c>pipeline.task.advance|skip|reopen</c> não são chamados por aqui. O ator é sempre <c>agent</c>.
/// </summary>
public sealed class TaskCycleTools(Func<WorkspaceAuthorizer> workspaces, Func<WorkspaceAuthorizer, PipelineAgentPort> port, string workingDirectory,
    IReadOnlySet<string> scope, IAuditLog? audit = null)
{
    public const string StatusName = "spock_task_status";
    public const string RegisterName = "spock_task_register";
    public const int MaxArgument = 200;

    private static JsonObject TaskArgument() => new()
    {
        ["type"] = "string", ["maxLength"] = 64,
        ["description"] = "O id da tarefa do ciclo (tsk-...), como vem no pedido, ou a chave do item (ABC-123)."
    };

    private static JsonObject ProjectArgument() => new() { ["type"] = "string", ["description"] = "Nome ou id do projeto, como em spock_list_projects. Sem ele, vale o projeto da pasta atual." };

    private static JsonObject GapSchema() => Object("O que falta.", new JsonObject
    {
        ["kind"] = Enum("A categoria do que falta.", "order", "input", "output", "criterion", "owner", "state"),
        ["ref"] = Text("O passo ou o tipo de artefato a que se refere."),
        ["detail"] = Text("O que fazer.")
    });

    public static readonly McpToolInfo Status = new(
        StatusName, "Estado da tarefa do ciclo",
        "O estado da tarefa do ciclo tarefa → pull request: em que passo está, o que falta, o que cada passo exige (entrada, saída e critério), quem alimenta cada " +
        "um (o Spock lê o registro, você declara, a pessoa decide, ou ninguém ainda) e quais passos você pode registrar agora. Só lê. Informe `task` com o id " +
        "do pedido (tsk-...) ou a chave do item. Um passo marcado 'declarado' foi afirmado por um agente; 'observado' o Spock leu num registro dele.",
        new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject { ["task"] = TaskArgument(), ["project"] = ProjectArgument() },
            ["required"] = new JsonArray("task"),
            ["additionalProperties"] = false
        },
        OutputSchema: StatusSchema());

    public static readonly McpToolInfo Register = new(
        RegisterName, "Registrar progresso na tarefa do ciclo",
        "Registra que um passo seu na tarefa do ciclo produziu algo: o tipo vem do passo, e você manda o hash do que produziu (um commit, um diff, o relatório " +
        "dos testes: calcule o hash, não envie o conteúdo) e uma referência curta. Passos que você registra: " + string.Join(", ", AgentTaskPolicy.RegistrableSteps) + ". " +
        "O registro vale como declarado por você, nunca como prova do Spock, e conclui o passo só se a guarda aceitar (ordem, entradas e critério, como result=passed " +
        "nos testes). Você não aprova avaliação, não valida plano, não rejeita, não pula passo, não reabre e não muda tipo nem risco: isso é da pessoa, na tela. " +
        "Nunca informe segredo.",
        RegisterInput(), OutputSchema: RegisterSchema(), ReadOnly: false);

    private static JsonObject RegisterInput() => new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject
        {
            ["task"] = TaskArgument(),
            ["step"] = Enum("O passo cujo artefato você registra.", [.. AgentTaskPolicy.RegistrableSteps]),
            ["hash"] = new JsonObject
            {
                ["type"] = "string", ["minLength"] = 16, ["maxLength"] = 64, ["pattern"] = "^[0-9a-fA-F]{16,64}$",
                ["description"] = "Hash em hexadecimal (16 a 64 caracteres) do que o passo produziu, como o sha do commit ou o sha256 do relatório."
            },
            ["ref"] = new JsonObject
            {
                ["type"] = "string", ["maxLength"] = PipelineLimits.MaxRefChars,
                ["description"] = "Onde achar o original (commit, branch, URL do pull request): curta, sem espaço e sem segredo."
            },
            ["facts"] = new JsonObject
            {
                ["type"] = "object", ["maxProperties"] = PipelineLimits.MaxFacts,
                ["additionalProperties"] = new JsonObject { ["type"] = "string", ["maxLength"] = PipelineLimits.MaxFactValueChars },
                ["description"] = $"Fatos curtos que o critério do passo lê, como result=passed nos testes. Chaves aceitas: {string.Join(", ", AgentTaskPolicy.FactKeys)}."
            },
            ["prNumber"] = new JsonObject { ["type"] = "integer", ["minimum"] = 1, ["description"] = "No passo pr_prepare: o número do pull request que você abriu." },
            ["prUrl"] = new JsonObject { ["type"] = "string", ["maxLength"] = PipelineLimits.MaxRefChars, ["description"] = "No passo pr_prepare: o endereço https do pull request." },
            ["project"] = ProjectArgument()
        },
        ["required"] = new JsonArray("task", "step", "hash", "ref"),
        ["additionalProperties"] = false
    };

    public static JsonObject StatusSchema() => Root(new JsonObject
    {
        ["projectId"] = Text("Id da cópia de trabalho (p-)."),
        ["taskId"] = Text("O id da tarefa do ciclo (tsk-); é também o traceId."),
        ["key"] = Text("A chave do item."),
        ["kind"] = Text("O tipo da tarefa (feature, bugfix, ...)."),
        ["risk"] = Text("O risco da tarefa (low, medium, high)."),
        ["status"] = Enum("open: há passo obrigatório a fazer; blocked: algum passo está bloqueado ou falhou; done: todos os obrigatórios terminaram.", "open", "blocked", "done"),
        ["currentStep"] = NullableText("O primeiro passo obrigatório que ainda não terminou; nulo quando a tarefa terminou."),
        ["branch"] = NullableText("A branch ligada à tarefa, quando há."),
        ["pullRequest"] = NullableCount("O número do pull request ligado à tarefa, quando há."),
        ["steps"] = List(Object("Um dos 16 passos.", new JsonObject
        {
            ["id"] = Text("O id do passo."),
            ["name"] = Text("O nome do passo."),
            ["owner"] = Enum("Quem é o dono do passo.", "engine", "agent", "person"),
            ["applicability"] = Enum("required, optional ou dismissed (dispensado para esta tarefa).", "required", "optional", "dismissed"),
            ["state"] = Enum("O estado do passo.", "pending", "running", "done", "blocked", "failed", "skipped"),
            ["output"] = Text("O tipo de artefato que o passo entrega."),
            ["criterion"] = Text("O critério de aprovação do passo."),
            ["feed"] = Enum("Quem alimenta o passo.", StepFeeds.SpockObserves, StepFeeds.AgentDeclares, StepFeeds.PersonDecides, StepFeeds.NoProducer),
            ["agentMayRegister"] = Flag("Você pode registrar o artefato deste passo com spock_task_register."),
            ["canComplete"] = Flag("A guarda deixaria o passo terminar agora."),
            ["missing"] = List(GapSchema(), "O que impede o passo de terminar."),
            ["artifactBasis"] = NullableText("observed (o Spock leu num registro) ou declared (alguém afirmou), do artefato vigente do passo."),
            ["artifactRegisteredBy"] = NullableText("Quem registrou o artefato vigente: engine, agent ou person.")
        }), "Os passos, na ordem do ciclo."),
        ["next"] = Strings("Os passos que você pode registrar agora."),
        ["limitations"] = Strings("O que o estado não prova.")
    });

    public static JsonObject RegisterSchema() => Root(new JsonObject
    {
        ["projectId"] = Text("Id da cópia de trabalho (p-)."),
        ["taskId"] = Text("O id da tarefa do ciclo (tsk-)."),
        ["step"] = Text("O passo registrado."),
        ["basis"] = Enum("Sempre declared: o registro é uma afirmação sua, não uma leitura do Spock.", "declared"),
        ["changed"] = Flag("Falso quando o mesmo artefato já estava registrado."),
        ["stepState"] = Enum("O estado do passo depois do registro.", "pending", "running", "done", "blocked", "failed", "skipped"),
        ["advanced"] = Flag("O passo foi concluído por este registro."),
        ["missing"] = List(GapSchema(), "O que ainda impede o passo de terminar (vazio quando concluiu)."),
        ["taskStatus"] = Enum("O estado da tarefa depois do registro.", "open", "blocked", "done"),
        ["currentStep"] = NullableText("O primeiro passo obrigatório que ainda não terminou.")
    });

    public IReadOnlyList<McpTool> Tools() =>
    [
        McpTool.Structured(Status, call => Task.FromResult(ReadStatus(call))),
        McpTool.Structured(Register, RegisterProgressAsync)
    ];

    private static readonly string[] Limitations =
    [
        "Um passo 'declarado' vale como a palavra do agente que o registrou: o Spock confere o formato e o critério, não que o trabalho aconteceu.",
        "O Spock lê os registros dele (contexto, conhecimento, impacto, risco, ambiente, mudança no git, revisão, testes e juízes da revisão, evals do Harness, avaliação da entrega, pull request) quando o aplicativo sincroniza a tarefa; um passo dele pode demorar a aparecer.",
        "Viabilidade e plano técnico o Spock deriva por regra escrita quando a entrega de contexto trouxe arquivos do projeto (basis=observed, com a regra nos fatos); sem essa evidência, só você os declara. Os testes só aparecem se a pessoa autorizou as verificações na revisão, e os evals só valem se o Harness foi validado depois da mudança."
    ];

    private McpReply ReadStatus(McpCall call)
    {
        var (project, reference) = Resolve(call);
        try
        {
            var status = port(workspaces()).Status(project.ProjectId, reference.TaskId, reference.Key);
            Audit(call, project.ProjectId, StatusName, status.TaskId, status.Steps.Count);
            call.ProjectId = project.ProjectId;
            var structured = new JsonObject
            {
                ["projectId"] = project.ProjectId, ["taskId"] = status.TaskId, ["key"] = status.Key, ["kind"] = status.Kind, ["risk"] = status.Risk, ["status"] = status.Status,
                ["currentStep"] = status.CurrentStep, ["branch"] = status.Branch, ["pullRequest"] = status.PullRequest,
                ["steps"] = new JsonArray(status.Steps.Select(step => (JsonNode)StepNode(step)).ToArray()),
                ["next"] = StringArray(status.Next), ["limitations"] = StringArray(Limitations)
            };
            return new McpReply(Describe(status), structured);
        }
        catch (EngineException ex) when (IsCycleRefusal(ex))
        {
            throw new McpToolException(ex.Message, ex.Code == PipelineErrors.NotFound ? McpErrorCodes.ItemNotFound : McpErrorCodes.InvalidArgument);
        }
    }

    private async Task<McpReply> RegisterProgressAsync(McpCall call)
    {
        var (project, reference) = Resolve(call);
        var step = McpArguments.Text(call.Arguments, "step", MaxArgument) ?? throw new McpToolException("'step' é obrigatório.");
        var hash = McpArguments.Text(call.Arguments, "hash", 64) ?? throw new McpToolException("'hash' é obrigatório (hexadecimal, 16 a 64 caracteres).");
        var refText = McpArguments.Text(call.Arguments, "ref", PipelineLimits.MaxRefChars) ?? throw new McpToolException("'ref' é obrigatório: onde achar o original, curto e sem segredo.");
        var facts = Facts(call.Arguments);
        var number = call.Arguments["prNumber"] is null ? (int?)null : McpArguments.Number(call.Arguments, "prNumber", 1, 1, int.MaxValue);
        var url = McpArguments.Text(call.Arguments, "prUrl", PipelineLimits.MaxRefChars);

        try
        {
            var outcome = await port(workspaces()).RegisterAsync(project.ProjectId, reference.TaskId, reference.Key, step, hash, refText, facts, number, url, null, call.Ct);
            var taskId = outcome.TaskId;
            call.ProjectId = project.ProjectId;
            Audit(call, project.ProjectId, RegisterName, taskId, 1);
            var structured = new JsonObject
            {
                ["projectId"] = project.ProjectId, ["taskId"] = taskId, ["step"] = outcome.StepId, ["basis"] = "declared", ["changed"] = outcome.Changed,
                ["stepState"] = outcome.StepState, ["advanced"] = outcome.Advanced,
                ["missing"] = new JsonArray(outcome.Missing.Select(gap => (JsonNode)GapNode(gap)).ToArray()),
                ["taskStatus"] = outcome.TaskStatus, ["currentStep"] = outcome.CurrentStep
            };
            var text = new StringBuilder($"Passo '{outcome.StepId}' da tarefa {taskId}: artefato {(outcome.Changed ? "registrado" : "já estava registrado")} como declarado por você. ");
            text.Append(outcome.Advanced ? "O passo foi concluído." : $"O passo continua {outcome.StepState}.");
            foreach (var gap in outcome.Missing) text.Append($"\n- Falta [{gap.Kind}:{gap.Ref}] {gap.Detail}");
            if (outcome.CurrentStep is not null) text.Append($"\nPasso atual da tarefa: {outcome.CurrentStep}.");
            return new McpReply(text.ToString(), structured);
        }
        catch (EngineException ex) when (IsCycleRefusal(ex))
        {
            // As mensagens do ciclo nunca repetem o valor de segredo recusado; o agente lê o motivo e corrige o pedido.
            throw new McpToolException(ex.Message, ex.Code == PipelineErrors.NotFound ? McpErrorCodes.ItemNotFound : McpErrorCodes.InvalidArgument);
        }
        catch (ParamException ex)
        {
            throw new McpToolException(ex.Message);
        }
    }

    private static bool IsCycleRefusal(EngineException ex) =>
        ex.Code.StartsWith("TASK_", StringComparison.Ordinal) || ex.Code == ProtocolErrorCodes.InvalidParams;

    private (AuthorizedProject Project, (string? TaskId, string? Key) Reference) Resolve(McpCall call)
    {
        var project = new McpProjectResolver(workspaces(), workingDirectory, scope).Resolve(McpArguments.Text(call.Arguments, "project", MaxArgument));
        var task = McpArguments.Text(call.Arguments, "task", 64) ?? throw new McpToolException("'task' é obrigatório: o id da tarefa (tsk-...) ou a chave do item.");
        return (project, PipelineIds.IsValid(task) ? (task, null) : (null, task));
    }

    private static IReadOnlyDictionary<string, string> Facts(JsonObject arguments)
    {
        if (arguments["facts"] is null) return new Dictionary<string, string>();
        if (arguments["facts"] is not JsonObject facts) throw new McpToolException("'facts' precisa ser um objeto de textos curtos.");
        if (facts.Count > PipelineLimits.MaxFacts) throw new McpToolException($"'facts' aceita até {PipelineLimits.MaxFacts} fatos.");
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, node) in facts)
        {
            if (node is null || node.GetValueKind() != JsonValueKind.String) throw new McpToolException($"O fato '{name}' precisa ser um texto curto.");
            result[name] = node.GetValue<string>();
        }
        return result;
    }

    private static JsonObject GapNode(Gap gap) => new() { ["kind"] = gap.Kind, ["ref"] = gap.Ref, ["detail"] = gap.Detail };

    private static JsonObject StepNode(AgentStepView step) => new()
    {
        ["id"] = step.Id, ["name"] = step.Name, ["owner"] = step.Owner, ["applicability"] = step.Applicability, ["state"] = step.State, ["output"] = step.Output,
        ["criterion"] = step.Criterion, ["feed"] = step.Feed, ["agentMayRegister"] = step.AgentMayRegister, ["canComplete"] = step.CanComplete,
        ["missing"] = new JsonArray(step.Missing.Select(gap => (JsonNode)GapNode(gap)).ToArray()),
        ["artifactBasis"] = step.ArtifactBasis, ["artifactRegisteredBy"] = step.ArtifactRegisteredBy
    };

    private static string Describe(AgentTaskStatus status)
    {
        var text = new StringBuilder();
        text.AppendLine($"Tarefa {status.TaskId} ({status.Kind}, risco {status.Risk}): {status.Status}" + (status.CurrentStep is null ? "." : $", passo atual {status.CurrentStep}."));
        foreach (var step in status.Steps)
        {
            var origin = step.ArtifactBasis is null ? "" : $" [{(step.ArtifactBasis == "observed" ? "observado pelo Spock" : "declarado")}]";
            var flag = step.Applicability == "dismissed" ? "dispensado" : step.Applicability == "optional" ? $"{step.State}, opcional" : step.State;
            text.AppendLine($"- {step.Id}: {flag}{origin}; entrega {step.Output}; alimenta: {FeedText(step.Feed)}{(step.AgentMayRegister ? " (você registra)" : "")}");
        }
        text.AppendLine(status.Next.Count > 0 ? $"Você pode registrar agora: {string.Join(", ", status.Next)}." : "Nenhum passo seu a registrar agora.");
        text.Append("Declarado vale como a palavra do agente; só o que o Spock leu num registro dele é 'observado'.");
        return text.ToString();
    }

    private static string FeedText(string feed) => feed switch
    {
        StepFeeds.SpockObserves => "o Spock lê o registro",
        StepFeeds.AgentDeclares => "você declara",
        StepFeeds.PersonDecides => "a pessoa decide",
        _ => "ninguém ainda"
    };

    private void Audit(McpCall call, string projectId, string tool, string taskId, int items)
    {
        if (audit is null) return;
        var detail = new JsonObject
        {
            ["projectId"] = projectId, ["tool"] = tool, ["items"] = items, ["paths"] = new JsonArray(), ["files"] = 0, [PipelineTrail.TraceIdKey] = taskId
        };
        if (call.Client is not null) detail["client"] = call.Client;
        audit.Record(AuditActions.IdeContextRead, detail);
    }
}
