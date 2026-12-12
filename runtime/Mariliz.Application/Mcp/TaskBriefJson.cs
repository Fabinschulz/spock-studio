using System.Text.Json.Nodes;
using Mariliz.Application.Boot;

namespace Mariliz.Application.Mcp;

// O brief da tarefa de spock_boot em JSON (structuredContent.brief) e em texto. O schema faz parte de
// contracts/schemas/mcp/spock_boot.output.schema.json, onde "brief" é opcional: quem não conhece o campo continua valendo.
internal static class TaskBriefJson
{
    public static JsonObject Node(TaskBrief brief) => new()
    {
        ["capability"] = TaskBrief.Capability,
        ["outcome"] = "prepared",
        ["kind"] = brief.Kind,
        ["risk"] = brief.Risk,
        ["signals"] = Strings(brief.Signals),
        ["context"] = new JsonObject
        {
            ["tool"] = brief.Context.Tool,
            ["intent"] = brief.Context.Intent,
            ["focus"] = brief.Context.Focus,
            ["evidence"] = new JsonArray(brief.Context.Evidence.Select(item => (JsonNode)new JsonObject
            {
                ["path"] = item.Path, ["startLine"] = item.StartLine, ["heading"] = item.Heading
            }).ToArray())
        },
        ["constraints"] = Strings(brief.Constraints),
        ["plan"] = new JsonObject
        {
            ["steps"] = new JsonArray(brief.Plan.Steps.Select(step => (JsonNode)new JsonObject
            {
                ["id"] = step.Id,
                ["tool"] = step.Tool,
                ["when"] = step.When,
                ["why"] = step.Why,
                ["args"] = step.Args is null ? new JsonObject() : new JsonObject(step.Args.Select(pair => KeyValuePair.Create(pair.Key, (JsonNode?)pair.Value)))
            }).ToArray()),
            ["required"] = Strings(brief.Plan.Required),
            ["optional"] = Strings(brief.Plan.Optional)
        },
        ["approvals"] = Strings(brief.Approvals),
        ["limitations"] = Strings(brief.Limitations)
    };

    // A parte que a auditoria guarda: vocabulário fechado, nunca o texto do pedido nem os caminhos.
    public static JsonObject Audit(TaskBrief brief) => new()
    {
        ["capability"] = TaskBrief.Capability,
        ["outcome"] = "prepared",
        ["kind"] = brief.Kind,
        ["risk"] = brief.Risk,
        ["steps"] = Strings(brief.Plan.Steps.Select(step => step.Id)),
        ["required"] = Strings(brief.Plan.Required)
    };

    public static string Text(TaskBrief brief)
    {
        var lines = new List<string>
        {
            "## Brief da tarefa",
            $"Tipo {brief.Kind}, risco {RiskName(brief.Risk)}. Sinais: {(brief.Signals.Count == 0 ? "nenhum" : string.Join(", ", brief.Signals))}.",
            $"Contexto: chame {brief.Context.Tool} com intent={brief.Context.Intent}" + (brief.Context.Focus is null ? "." : $", focus={brief.Context.Focus}.")
        };
        foreach (var item in brief.Context.Evidence)
            lines.Add($"- {item.Path}:{item.StartLine}" + (item.Heading is { Length: > 0 } heading ? $" ({heading})" : ""));
        if (brief.Constraints.Count > 0)
        {
            lines.Add("Restrições:");
            lines.AddRange(brief.Constraints.Select(item => "- " + item));
        }
        lines.Add("Plano:");
        var number = 0;
        foreach (var step in brief.Plan.Steps)
        {
            var mandatory = brief.Plan.Required.Contains(step.Id) ? "obrigatório" : "opcional";
            var call = step.Tool is null ? "sem ferramenta do Spock" : step.Tool + (step.Args is { Count: > 0 } args ? $" ({string.Join(", ", args.Select(pair => $"{pair.Key}={pair.Value}"))})" : "");
            lines.Add($"{++number}. [{step.When}] {step.Id}, {mandatory}: {call}. {step.Why}");
        }
        lines.Add("Aprovações:");
        lines.AddRange(brief.Approvals.Select(item => "- " + item));
        lines.Add("Limitações:");
        lines.AddRange(brief.Limitations.Select(item => "- " + item));
        return string.Join("\n", lines);
    }

    private static string RiskName(string risk) => risk switch
    {
        TaskRisks.High => "alto",
        TaskRisks.Medium => "médio",
        _ => "baixo"
    };

    private static JsonArray Strings(IEnumerable<string> values) => new(values.Select(value => (JsonNode)JsonValue.Create(value)!).ToArray());

    private static JsonObject Text(string description) => new() { ["type"] = "string", ["description"] = description };

    private static JsonObject Enum(params string[] values) => new() { ["type"] = "string", ["enum"] = new JsonArray(values.Select(value => (JsonNode)value).ToArray()) };

    private static JsonObject List(JsonObject item) => new() { ["type"] = "array", ["items"] = item };

    private static JsonObject StringList() => List(new JsonObject { ["type"] = "string" });

    private static JsonObject Object(string[] required, JsonObject properties, string description) => new()
    {
        ["type"] = "object", ["description"] = description, ["required"] = new JsonArray(required.Select(name => (JsonNode)name).ToArray()),
        ["properties"] = properties, ["additionalProperties"] = false
    };

    public static JsonObject Schema() => Object(
        ["capability", "outcome", "kind", "risk", "signals", "context", "constraints", "plan", "approvals", "limitations"], new JsonObject
        {
            ["capability"] = Enum(TaskBrief.Capability),
            ["outcome"] = Enum("prepared"),
            ["kind"] = Enum([.. TaskKinds.All.Where(kind => kind != TaskKinds.Other)]),
            ["risk"] = Enum([.. TaskRisks.All]),
            ["signals"] = StringList(),
            ["context"] = Object(["tool", "intent", "focus", "evidence"], new JsonObject
            {
                ["tool"] = Text("A ferramenta que traz o pacote completo."),
                ["intent"] = Enum("development", "investigation"),
                ["focus"] = new JsonObject { ["type"] = new JsonArray("string", "null"), ["description"] = "Caminho relativo ao projeto para passar em focus; nulo quando o pedido não aponta um." },
                ["evidence"] = List(Object(["path", "startLine", "heading"], new JsonObject
                {
                    ["path"] = Text("Arquivo do projeto."),
                    ["startLine"] = new JsonObject { ["type"] = "integer" },
                    ["heading"] = new JsonObject { ["type"] = new JsonArray("string", "null") }
                }, "Onde olhar; o texto do trecho é do projeto e não vem aqui."))
            }, "O contexto por onde começar."),
            ["constraints"] = StringList(),
            ["plan"] = Object(["steps", "required", "optional"], new JsonObject
            {
                ["steps"] = List(Object(["id", "tool", "when", "why", "args"], new JsonObject
                {
                    ["id"] = Text("Estável: context, impact, tests, review, delivery, version_check, architecture_reference, architecture_assessment, decisions, knowledge."),
                    ["tool"] = new JsonObject { ["type"] = new JsonArray("string", "null"), ["description"] = "Ferramenta do servidor MCP; nulo quando o passo é do agente ou da pessoa." },
                    ["when"] = Enum([.. TaskBriefWhen.All]),
                    ["why"] = Text("Por que o passo está no plano."),
                    ["args"] = new JsonObject { ["type"] = "object", ["additionalProperties"] = new JsonObject { ["type"] = "string" } }
                }, "Um passo do plano.")),
                ["required"] = StringList(),
                ["optional"] = StringList()
            }, "O plano mínimo adaptativo: sai de uma tabela determinística pelos sinais da tarefa."),
            ["approvals"] = StringList(),
            ["limitations"] = StringList()
        }, "O brief da tarefa (ficha agent.task_brief): só existe quando o pedido é de mudança ou de investigação. Leitura: nada aqui executa.");
}
