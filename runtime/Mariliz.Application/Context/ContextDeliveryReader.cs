using System.Globalization;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;
using static Mariliz.Application.Mcp.McpSchema;

namespace Mariliz.Application.Context;

/// <summary>
/// A leitura do registro de entregas: "com base em quê a IDE respondeu". Serve a tela do projeto e a ferramenta MCP somente leitura, com o
/// mesmo JSON. O registro não guarda texto de contexto, só de onde cada item veio e o hash dele; por isso nada daqui carrega texto do projeto.
/// </summary>
public sealed class ContextDeliveryReader(WorkspaceAuthorizer workspace, IContextDeliveryStore store)
{
    public const int DefaultLimit = 20;
    public const int MaxLimit = 100;

    public IReadOnlyList<ContextDeliveryRecord> List(string projectId, int? limit)
    {
        Authorize(projectId);
        var count = limit ?? DefaultLimit;
        if (count is < 1 or > MaxLimit) throw new ParamException($"'limit' vai de 1 a {MaxLimit}.");
        return store.List(projectId, count);
    }

    public ContextDeliveryRecord Get(string projectId, string deliveryId)
    {
        Authorize(projectId);
        if (!ContextDeliveryIds.IsValid(deliveryId)) throw new ParamException("O id da entrega não tem o formato esperado.");
        return store.Find(projectId, deliveryId) ?? throw new EngineException("CONTEXT_DELIVERY_NOT_FOUND", "Não há entrega com esse id neste projeto.");
    }

    private void Authorize(string projectId)
    {
        if (!workspace.IsAuthorized(projectId)) throw EngineErrors.ProjectNotAuthorized();
    }

    public static JsonObject ToJson(ContextDeliveryRecord record) => new()
    {
        ["id"] = record.Id,
        ["deliveredAt"] = Stamp(record.DeliveredAt),
        ["intent"] = record.Intent,
        ["focus"] = record.Focus is null ? null : new JsonObject { ["kind"] = record.Focus.Kind, ["value"] = record.Focus.Value },
        ["channel"] = record.Destination.Channel,
        ["client"] = record.Destination.Client,
        ["consumer"] = record.Consumer == ContextConsumer.App ? "app" : "ide",
        ["contextVersion"] = record.ContextVersion,
        ["indexGeneration"] = record.IndexGeneration,
        ["budgetTokens"] = record.BudgetTokens,
        ["usedTokens"] = record.UsedTokens,
        ["tokenMethod"] = record.TokenMethod,
        ["composedAt"] = Stamp(record.ComposedAt),
        ["reused"] = record.Reused,
        ["packageHash"] = record.PackageHash,
        ["sources"] = new JsonArray(record.Sources.Select(source => (JsonNode)new JsonObject
        {
            ["section"] = source.Section,
            ["source"] = source.Source,
            ["ref"] = source.Ref,
            ["hash"] = source.Hash,
            ["classification"] = source.Classification,
            ["freshness"] = source.Freshness,
            ["observedAt"] = source.ObservedAt is { } observed ? Stamp(observed) : null
        }).ToArray()),
        ["omitted"] = record.Omitted,
        // Registros anteriores ao papel e ao motivo: valem como implementer e só sabem a contagem.
        ["runId"] = record.RunId,
        ["taskKey"] = record.TaskKey,
        ["role"] = record.Role ?? ContextRoles.ImplementerName,
        ["omittedItems"] = new JsonArray((record.OmittedItems ?? []).Select(item => (JsonNode)new JsonObject
        {
            ["section"] = item.Section,
            ["ref"] = item.Ref,
            ["code"] = item.Code,
            ["reason"] = item.Reason
        }).ToArray()),
        ["selection"] = new JsonArray((record.Selection ?? []).Select(entry => (JsonNode)new JsonObject
        {
            ["piece"] = entry.Piece,
            ["state"] = entry.State,
            ["reason"] = entry.Reason,
            ["itemCount"] = entry.ItemCount,
            ["omittedCount"] = entry.OmittedCount
        }).ToArray())
    };

    private static string Stamp(DateTimeOffset value) => value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    /// <summary>O formato de cada entrega, para o contrato da ferramenta MCP.</summary>
    public static JsonObject ViewSchema() => Object("Uma entrega de contexto, sem o texto entregue.", new JsonObject
    {
        ["id"] = Text("Id da entrega (ctxd-)."),
        ["deliveredAt"] = Text("Quando o pacote foi entregue (UTC)."),
        ["intent"] = Text("A intenção do pacote: bootstrap, architecture, development, management, infrastructure, delivery ou investigation."),
        ["focus"] = Object("O foco pedido; nulo sem foco.", new JsonObject
        {
            ["kind"] = Text("item, file, folder ou path."),
            ["value"] = Text("A chave do item ou o caminho do projeto.")
        }, nullable: true),
        ["channel"] = Text("Para onde foi: ide.mcp, ide.resource, ide.hook, cli, internal ou unspecified."),
        ["client"] = NullableText("Quem pediu dentro do canal: o nome que a IDE disse ter (não conferido) ou o fluxo do motor."),
        ["consumer"] = Enum("Quem recebeu: a IDE (fontes fechadas a ela não entram) ou a pessoa, no aplicativo.", "ide", "app"),
        ["contextVersion"] = Text("A versão das partes persistentes do pacote."),
        ["indexGeneration"] = NullableText("A geração do índice de busca na entrega; nula sem índice."),
        ["budgetTokens"] = Count("O orçamento que valeu."),
        ["usedTokens"] = Count("Os tokens do texto entregue."),
        ["tokenMethod"] = Text("Como os tokens foram contados."),
        ["composedAt"] = Text("Quando o pacote foi composto; antes de deliveredAt quando foi reaproveitado."),
        ["reused"] = Flag("O pacote veio do cache de versão."),
        ["packageHash"] = Text("Os 16 primeiros hex do SHA-256 do texto entregue: o mesmo valor, o mesmo pacote."),
        ["sources"] = Mcp.McpSchema.List(Object("Um item que entrou no pacote.", new JsonObject
        {
            ["section"] = Text("A seção do pacote."),
            ["source"] = Text("De onde veio: spock, harness, o provedor da integração, knowledge, index..."),
            ["ref"] = Text("O que identifica o item na origem."),
            ["hash"] = Text("Os 16 primeiros hex do SHA-256 do texto do item."),
            ["classification"] = Text("discovered, declared, approved, integration, calculated, inferred ou reference."),
            ["freshness"] = Text("fresh, stale ou unknown."),
            ["observedAt"] = NullableText("Quando a origem foi observada.")
        }), "Os itens que entraram, na ordem do pacote."),
        ["omitted"] = Count("Quantos itens ficaram de fora pelo orçamento."),
        ["runId"] = NullableText("A execução do Spock a que a entrega serve; nula quando a IDE pediu por conta própria e nos registros antigos."),
        ["taskKey"] = NullableText("A chave da tarefa (ABC-123) que a entrega atende; nula sem tarefa."),
        ["role"] = Enum("Quem usa o pacote: o implementador (pacote inteiro), o planejador ou o revisor, que não levam algumas seções.", ContextRoles.ImplementerName,
            ContextRoles.PlannerName, ContextRoles.ReviewerName),
        ["omittedItems"] = Mcp.McpSchema.List(Object("Um item que ficou de fora.", new JsonObject
        {
            ["section"] = Text("A seção de onde seria."),
            ["ref"] = Text("O que identifica o item na origem."),
            ["code"] = Enum("Por que não entrou.", OmissionCodes.Budget, OmissionCodes.Limit, OmissionCodes.Duplicate, OmissionCodes.IdeClosed,
                OmissionCodes.OutsideRole, OmissionCodes.Withheld),
            ["reason"] = Text("O motivo em português.")
        }), "Cada item que ficou de fora, com o motivo. Vazio nos registros anteriores, que só sabem a contagem de 'omitted'."),
        ["selection"] = Mcp.McpSchema.List(Object("Uma peça da política de contexto (Fase 2 v1).", new JsonObject
        {
            ["piece"] = Enum("A peça.", ContextPieces.All.ToArray()),
            ["state"] = Enum("used, skipped, empty ou not_applicable.", ContextSelectionStates.Used, ContextSelectionStates.Skipped,
                ContextSelectionStates.Empty, ContextSelectionStates.NotApplicable),
            ["reason"] = NullableText("Por que a peça ficou de fora ou vazia."),
            ["itemCount"] = Count("Quantos itens desta peça entraram."),
            ["omittedCount"] = Count("Quantos itens desta peça ficaram de fora.")
        }), "Peças used/skipped/empty. Vazio nos registros anteriores.")
    });
}
