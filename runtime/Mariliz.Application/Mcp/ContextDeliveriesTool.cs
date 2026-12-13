using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;
using static Mariliz.Application.Mcp.McpSchema;

namespace Mariliz.Application.Mcp;

/// <summary>
/// "Com base em quê você respondeu?": lista as últimas entregas de contexto do projeto (ou uma, pelo id), de onde veio cada item e o hash dele.
/// Só leitura e sem texto: o registro nunca guardou o texto entregue, então a ferramenta não tem como devolvê-lo.
/// </summary>
public sealed class ContextDeliveriesTool(Func<WorkspaceAuthorizer> workspaces, Func<WorkspaceAuthorizer, ContextDeliveryReader> reader,
    string workingDirectory, IReadOnlySet<string> scope)
{
    public const string Name = "spock_context_deliveries";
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
            },
            ["delivery"] = new JsonObject
            {
                ["type"] = "string",
                ["description"] = "O id de uma entrega (ctxd-…), como em uma lista anterior. Sem ele, vêm as mais recentes."
            },
            ["limit"] = new JsonObject
            {
                ["type"] = "integer",
                ["minimum"] = 1,
                ["maximum"] = ContextDeliveryReader.MaxLimit,
                ["description"] = $"Quantas entregas listar, da mais nova para a mais antiga (padrão {ContextDeliveryReader.DefaultLimit})."
            }
        },
        ["additionalProperties"] = false
    };

    public static readonly McpToolInfo Info = new(
        Name, "Entregas de contexto do projeto",
        "Mostra com base em quê o Spock respondeu: as últimas entregas de contexto deste projeto (intenção, foco, canal, orçamento, versão e os itens que " +
        "entraram, com origem, classificação e hash). Não traz o texto entregue. Só leitura.",
        InputSchema, OutputSchema: OutputSchema(), ReadOnly: true);

    public IReadOnlyList<McpTool> Tools() => [McpTool.Structured(Info, ReadAsync)];

    public static JsonObject OutputSchema() => Root(new JsonObject
    {
        ["projectId"] = Text("Id da cópia de trabalho (p-)."),
        ["name"] = Text("Nome de exibição do projeto."),
        ["deliveries"] = List(ContextDeliveryReader.ViewSchema(), "Da mais nova para a mais antiga; uma só quando 'delivery' foi pedido.")
    });

    private Task<McpReply> ReadAsync(McpCall call)
    {
        var authorizer = workspaces();
        var project = new McpProjectResolver(authorizer, workingDirectory, scope).Resolve(McpArguments.Text(call.Arguments, "project", MaxArgument));
        var id = McpArguments.Text(call.Arguments, "delivery", MaxArgument);
        var limit = McpArguments.Number(call.Arguments, "limit", ContextDeliveryReader.DefaultLimit, 1, ContextDeliveryReader.MaxLimit);
        call.ProjectId = project.ProjectId;
        try
        {
            var service = reader(authorizer);
            var records = id is null ? service.List(project.ProjectId, limit) : [service.Get(project.ProjectId, id)];
            var message = records.Count == 0
                ? $"{project.DisplayName} ainda não recebeu nenhum pacote de contexto."
                : $"{records.Count} entrega(s) de contexto de {project.DisplayName}, da mais nova para a mais antiga.";
            return Task.FromResult(new McpReply(message, new JsonObject
            {
                ["projectId"] = project.ProjectId,
                ["name"] = project.DisplayName,
                ["deliveries"] = new JsonArray(records.Select(record => (JsonNode)ContextDeliveryReader.ToJson(record)).ToArray())
            }));
        }
        catch (Exception ex) when (ex is ParamException or EngineException { Code: "CONTEXT_DELIVERY_NOT_FOUND" })
        {
            throw new McpToolException(ex.Message);
        }
    }
}
