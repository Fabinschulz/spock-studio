using System.Text.Json.Nodes;
using Mariliz.Application.Engineering;
using Mariliz.Application.Workspace;
using static Mariliz.Application.Mcp.McpSchema;

namespace Mariliz.Application.Mcp;

/// <summary>
/// "Que regras valem aqui?": o Harness do projeto (o que está aplicado, componente a componente) e a política que o hook dos agentes
/// faz cumprir (o que bloqueia, o que pergunta e o que libera), em texto. Só leitura; mudar é pela tela Configurar, que pede aprovação.
/// </summary>
public sealed class HarnessRulesTool(Func<WorkspaceAuthorizer> workspaces, Func<WorkspaceAuthorizer, HarnessStatusService> harness,
    string workingDirectory, IReadOnlySet<string> scope)
{
    public const string Name = "spock_harness_rules";
    private const int MaxArgument = 200;

    private static readonly JsonObject InputSchema = new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject
        {
            ["project"] = new JsonObject
            {
                ["type"] = "string",
                ["description"] = "Nome ou id do projeto, como em spock_list_projects. Sem ele, vale o projeto da pasta atual."
            }
        },
        ["additionalProperties"] = false
    };

    public static readonly McpToolInfo Info = new(
        Name, "Regras do Harness e política dos agentes",
        "Mostra as regras que valem neste projeto: se o Harness está aplicado e o estado de cada componente (agentes, skills, regras, hooks), e a política " +
        "que o hook faz cumprir (o que é bloqueado, o que pede confirmação e o que é liberado). Só leitura: para mudar, a pessoa usa a tela Configurar.",
        InputSchema, OutputSchema: OutputSchema(), ReadOnly: true);

    public IReadOnlyList<McpTool> Tools() => [McpTool.Structured(Info, ReadAsync)];

    public static JsonObject OutputSchema() => Root(new JsonObject
    {
        ["projectId"] = Text("Id da cópia de trabalho (p-)."),
        ["name"] = Text("Nome de exibição do projeto."),
        ["applied"] = Flag("O Harness está aplicado neste projeto."),
        ["specificationVersion"] = NullableText("Versão da especificação do Harness aplicada; nula quando não está aplicado."),
        ["components"] = List(Object("Um componente do Harness.", new JsonObject
        {
            ["id"] = Text("Id do componente."),
            ["label"] = Text("Nome em português."),
            ["kind"] = Text("agent, skill, rule, hook, tool, specification ou config."),
            ["state"] = Text("Como está no projeto agora (intacto, mantido, modificado ou ausente).")
        }), "Componentes do catálogo do Harness e o estado de cada um neste projeto."),
        ["policyRules"] = List(Object("Uma regra do hook.", new JsonObject
        {
            ["decision"] = Enum("O que o hook faz.", "deny", "ask", "allow"),
            ["scope"] = Enum("O que a regra olha.", "command", "write"),
            ["text"] = Text("A regra em português.")
        }), "A política dos agentes, lida do próprio script do hook."),
        ["policyLimits"] = Strings("O que a política não cobre."),
        ["notice"] = Text("Como ler este resultado.")
    });

    private Task<McpReply> ReadAsync(McpCall call)
    {
        var authorizer = workspaces();
        var project = new McpProjectResolver(authorizer, workingDirectory, scope).Resolve(McpArguments.Text(call.Arguments, "project", MaxArgument));
        call.ProjectId = project.ProjectId;
        var status = harness(authorizer).Inspect(project.ProjectId);
        var policy = AgentPolicyService.Read();
        var structured = new JsonObject
        {
            ["projectId"] = project.ProjectId,
            ["name"] = project.DisplayName,
            ["applied"] = status.Applied,
            ["specificationVersion"] = status.SpecificationVersion,
            ["components"] = new JsonArray(status.Components.Select(component => (JsonNode)new JsonObject
            {
                ["id"] = component.Id, ["label"] = component.Label, ["kind"] = component.Kind, ["state"] = component.State
            }).ToArray()),
            ["policyRules"] = new JsonArray(policy.Rules.Select(rule => (JsonNode)new JsonObject
            {
                ["decision"] = rule.Decision, ["scope"] = rule.Scope, ["text"] = rule.Plain
            }).ToArray()),
            ["policyLimits"] = StringArray(policy.Limits),
            ["notice"] = "A política é a do hook que o Spock instala; só vale onde o Harness está aplicado. Mudar regras é pela tela Configurar, com aprovação."
        };
        var message = status.Applied
            ? $"Harness aplicado em {project.DisplayName}: {status.Components.Count} componente(s) e {policy.Rules.Count} regra(s) de política."
            : $"O Harness não está aplicado em {project.DisplayName}; a política abaixo é a que o Spock instala quando a pessoa o aplica.";
        return Task.FromResult(new McpReply(message, structured));
    }
}
