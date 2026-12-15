using System.Text.Json.Nodes;
using Mariliz.Application.Boot;
using Mariliz.Application.Context;

namespace Mariliz.Application.Mcp;

// O schema de saída de spock_boot: o mesmo registro que boot.start devolve ao protocolo, dentro de "boot". Segue
// contracts/schemas/mcp/spock_boot.output.schema.json; um teste confere que este é o do contrato e que as fixtures do Boot o respeitam.
public static class BootOutputSchema
{
    private static JsonObject Text(string? description = null) => With(new JsonObject { ["type"] = "string" }, description);

    private static JsonObject NullableText(string? description = null) => With(new JsonObject { ["type"] = new JsonArray("string", "null") }, description);

    private static JsonObject Time() => new() { ["type"] = "string", ["format"] = "date-time" };

    private static JsonObject NullableTime() => new() { ["type"] = new JsonArray("string", "null"), ["format"] = "date-time" };

    private static JsonObject Whole(string? description = null) => With(new JsonObject { ["type"] = "integer" }, description);

    private static JsonObject Strings() => new() { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } };

    private static JsonObject Enum(params string[] values) => new() { ["type"] = "string", ["enum"] = new JsonArray(values.Select(value => (JsonNode)value).ToArray()) };

    private static JsonObject With(JsonObject schema, string? description)
    {
        if (description is not null) schema["description"] = description;
        return schema;
    }

    // `optional` são propriedades que podem faltar: entram no schema mas não em required (o registro as omite quando não há o que dizer).
    private static JsonObject Object(string[] required, JsonObject properties, string? description = null, JsonObject? optional = null)
    {
        if (optional is not null)
            foreach (var (name, schema) in optional.ToList())
            {
                optional.Remove(name);
                properties[name] = schema;
            }
        return With(new JsonObject
        {
            ["type"] = "object", ["required"] = new JsonArray(required.Select(name => (JsonNode)name).ToArray()), ["properties"] = properties, ["additionalProperties"] = false
        }, description);
    }

    private static JsonObject Nullable(JsonObject schema)
    {
        schema["type"] = new JsonArray("object", "null");
        return schema;
    }

    private static JsonObject List(JsonObject item) => new() { ["type"] = "array", ["items"] = item };

    private static readonly string[] Operations =
        ["read", "query", "analysis", "preparation", "configuration", "internalChange", "externalChange", "sensitive", "destructive"];

    private static readonly string[] Levels = ["observation", "preparation", "assisted", "governed", "extended"];

    public static JsonObject Build()
    {
        var intent = Nullable(Object(["resolution", "capabilityId", "source", "domain", "candidates", "question", "objective", "modelStage"], new JsonObject
        {
            ["resolution"] = Enum("resolved", "needsClarification", "noMatch", "outOfScope"),
            ["capabilityId"] = NullableText("A capacidade do catálogo que o pedido escolheu."),
            ["source"] = Text("Como foi escolhida: pelo texto ou direto pelo capabilityId."),
            ["domain"] = NullableText(),
            ["candidates"] = List(Object(["capabilityId", "score", "confidence", "matched"], new JsonObject
            {
                ["capabilityId"] = Text(),
                ["score"] = Whole(),
                ["confidence"] = new JsonObject { ["type"] = "number" },
                ["matched"] = Strings()
            })),
            ["question"] = NullableText("A pergunta de esclarecimento, quando o pedido cabe em mais de uma capacidade."),
            ["objective"] = Text(),
            ["modelStage"] = Enum(ModelStages.Skipped, ModelStages.Unavailable, ModelStages.Failed, ModelStages.Used)
        }));

        var plan = Nullable(Object(
            ["objective", "domain", "capabilities", "operation", "requiredLevel", "approvals", "risks", "successCriteria", "expectedResult"], new JsonObject
            {
                ["objective"] = Text(),
                ["domain"] = NullableText(),
                ["capabilities"] = Strings(),
                ["operation"] = Enum(Operations),
                ["requiredLevel"] = Enum(Levels),
                ["approvals"] = Strings(),
                ["risks"] = Strings(),
                ["successCriteria"] = Strings(),
                ["expectedResult"] = Text()
            }));

        var judgeVerdict = Object(["id", "name", "verdict"], new JsonObject
        {
            ["id"] = Text("Id do juiz."),
            ["name"] = Text("Nome do juiz, dado pelo motor."),
            ["verdict"] = Enum("approved", "approved_with_warnings", "rejected", "inconclusive", "not_run")
        }, "O parecer de um juiz da revisão; sem o motivo.");

        var step = Object(
            ["id", "kind", "title", "capabilityId", "method", "dependsOn", "operation", "status", "startedAt", "finishedAt", "summary", "arguments", "argumentNotes", "evidence", "errorCode"],
            new JsonObject
            {
                ["id"] = Text(),
                ["kind"] = Enum(StepKinds.Check, StepKinds.Context, StepKinds.Index, StepKinds.Capability, StepKinds.Handoff),
                ["title"] = Text(),
                ["capabilityId"] = NullableText(),
                ["method"] = NullableText(),
                ["dependsOn"] = Strings(),
                ["operation"] = Enum(Operations),
                ["status"] = Enum(StepStatuses.Pending, StepStatuses.Running, StepStatuses.Completed, StepStatuses.Skipped, StepStatuses.Failed, StepStatuses.Blocked),
                ["startedAt"] = NullableTime(),
                ["finishedAt"] = NullableTime(),
                ["summary"] = Text("O que o passo leu do motor; nunca texto escrito por modelo."),
                ["arguments"] = new JsonObject { ["type"] = "object", ["additionalProperties"] = new JsonObject { ["type"] = "integer" } },
                ["argumentNotes"] = Strings(),
                ["evidence"] = Strings(),
                ["errorCode"] = NullableText()
            }, optional: new JsonObject
            {
                ["judges"] = With(List(judgeVerdict), "O parecer de cada juiz, só em passo de revisão. Ausente nos demais e nos Boots anteriores.")
            });

        var checkpoint = Object(["at", "state", "stepId", "note"], new JsonObject
        {
            ["at"] = Time(), ["state"] = Text(), ["stepId"] = NullableText(), ["note"] = Text()
        });

        var selectionEntry = Object(["piece", "state", "reason", "itemCount", "omittedCount"], new JsonObject
        {
            ["piece"] = Enum([.. ContextPieces.All]),
            ["state"] = Enum(ContextSelectionStates.Used, ContextSelectionStates.Skipped, ContextSelectionStates.Empty,
                ContextSelectionStates.NotApplicable),
            ["reason"] = NullableText("Por que a peça ficou de fora ou vazia."),
            ["itemCount"] = Whole("Quantos itens desta peça entraram."),
            ["omittedCount"] = Whole("Quantos itens desta peça ficaram de fora.")
        }, "Uma peça da política de contexto (Fase 2 v1).");

        var modelObservability = Object(["stage", "provider", "modelId"], new JsonObject
        {
            ["stage"] = new JsonObject
            {
                ["type"] = new JsonArray("string", "null"),
                ["enum"] = new JsonArray(ModelStages.Skipped, ModelStages.Unavailable, ModelStages.Failed, ModelStages.Used, null)
            },
            ["provider"] = NullableText("Provedor padrão configurado no momento do Boot; nulo se desconhecido nesta sessão."),
            ["modelId"] = NullableText("Id do modelo que atendeu o reconhecimento; nulo = sem dado (nunca fabricado).")
        }, "Sinal honesto do modelo no Boot (Fase 3).");

        var judgesObservability = Object(["capabilityId", "summary", "notes"], new JsonObject
        {
            ["capabilityId"] = NullableText("Capacidade quality.review_* concluída neste Boot; nulo = sem dado."),
            ["summary"] = NullableText("Resumo do motor da revisão; nulo = sem dado (nunca inventa veredito)."),
            ["notes"] = With(Strings(), "Evidências do passo sobre juízes (ex. Não rodaram). Vazio sem revisão.")
        }, "Sinal honesto dos juízes no Boot (Fase 3).", optional: new JsonObject
        {
            ["verdicts"] = With(List((JsonObject)judgeVerdict.DeepClone()), "O veredito de cada juiz que a revisão consultou. Ausente sem revisão e nos Boots anteriores.")
        });

        JsonObject AttachmentRefItem(string? description = null) => Object(["id", "name", "mediaType", "byteLength"], new JsonObject
        {
            ["id"] = Text("Id do anexo no pedido."),
            ["name"] = Text("Nome do arquivo indicado; sem conteúdo."),
            ["mediaType"] = NullableText(),
            ["byteLength"] = new JsonObject { ["type"] = new JsonArray("integer", "null") }
        }, description ?? "Metadados de anexo no pedido do Boot (sem bytes).");

        var harnessObservability = Object(["state", "modified", "missing", "summary"], new JsonObject
        {
            ["state"] = Enum(BootHarnessStates.Unknown, BootHarnessStates.Absent, BootHarnessStates.Applied, BootHarnessStates.Drift),
            ["modified"] = Whole("Arquivos gerenciados alterados no disco."),
            ["missing"] = Whole("Arquivos gerenciados ausentes no disco."),
            ["summary"] = NullableText("Resumo para a UI; nulo quando sem dado.")
        }, "Estado honesto do Harness no projeto.");

        var result = Nullable(Object(
            ["outcome", "headline", "done", "consulted", "changes", "validations", "problems", "pending", "nextStep", "route", "routeLabel", "alternatives"],
            new JsonObject
            {
                ["outcome"] = Enum(BootOutcomes.Answered, BootOutcomes.Prepared, BootOutcomes.Handoff, BootOutcomes.NeedsClarification, BootOutcomes.NeedsInput,
                    BootOutcomes.Unsupported, BootOutcomes.Failed),
                ["headline"] = Text(),
                ["done"] = Strings(),
                ["consulted"] = Strings(),
                ["changes"] = Strings(),
                ["validations"] = Strings(),
                ["problems"] = Strings(),
                ["pending"] = Strings(),
                ["nextStep"] = NullableText(),
                ["route"] = NullableText("A tela do Spock Studio onde a pessoa continua e aprova; o Boot não a abre."),
                ["routeLabel"] = NullableText(),
                ["alternatives"] = List(Object(["capabilityId", "name", "reason"], new JsonObject
                {
                    ["capabilityId"] = Text("Passe em capabilityId para escolher esta."), ["name"] = Text(), ["reason"] = Text()
                })),
                // Opcional: Boots anteriores à telemetria não têm o campo; o contrato continua válido.
                ["selection"] = With(List(selectionEntry), "Peças used/skipped/empty do passo de contexto. Ausente nos Boots antigos."),
                ["toolsConsulted"] = With(Strings(), "Métodos/passos que o Boot consultou. Ausente nos Boots anteriores à observabilidade."),
                ["model"] = With(modelObservability, "Modelo no reconhecimento do Boot. Ausente nos Boots anteriores à observabilidade."),
                ["judges"] = With(judgesObservability, "Juízes só se quality.review_* concluiu neste Boot. Ausente nos Boots anteriores."),
                ["attachmentRefs"] = With(List(AttachmentRefItem()), "Anexos indicados no pedido. Ausente nos Boots anteriores."),
                ["harness"] = With(harnessObservability, "Harness no momento do Boot. Ausente nos Boots anteriores.")
            }));

        var boot = Object(
            ["id", "version", "mode", "origin", "source", "projectId", "stableProjectId", "state", "autonomy", "request", "requestRedacted", "hint", "intent", "modelUsage", "plan", "steps",
                "checkpoints", "result", "contextVersion", "recoversBootId", "recoveredByBootId", "createdAt", "updatedAt", "finishedAt", "errorCode"],
            new JsonObject
            {
                ["id"] = new JsonObject { ["type"] = "string", ["pattern"] = "^boot-[0-9a-f]{12}$" },
                ["version"] = Whole("Sobe a cada gravação do registro."),
                ["mode"] = Enum("request", "project", "work", "recovery", "autonomous"),
                ["origin"] = Text("Quem iniciou; pelo MCP é sempre mcp."),
                ["source"] = NullableText("O nome que a IDE deu de si, sem conferência."),
                ["projectId"] = NullableText("Id da cópia de trabalho (p-)."),
                ["stableProjectId"] = NullableText(),
                ["state"] = Enum(BootStates.Created, BootStates.Interpreting, BootStates.AwaitingClarification, BootStates.Preparing, BootStates.Planned, BootStates.Executing,
                    BootStates.Completed, BootStates.Failed, BootStates.Cancelled, BootStates.Interrupted),
                ["autonomy"] = Enum(Levels),
                ["request"] = NullableText("O texto do pedido, devolvido como foi enviado; só serve para escolher uma capacidade."),
                ["requestAttachments"] = With(List(AttachmentRefItem()), "Metadados de anexos enviados com o pedido. Ausente nos Boots antigos."),
                ["requestRedacted"] = new JsonObject { ["type"] = "boolean", ["description"] = "Uma linha do pedido parecia um segredo e foi omitida antes de usar e de guardar o texto." },
                ["hint"] = NullableText(),
                ["intent"] = intent,
                ["modelUsage"] = Nullable(Object(["calls", "inputTokens", "outputTokens", "model"], new JsonObject
                {
                    ["calls"] = Whole(),
                    ["inputTokens"] = Whole(),
                    ["outputTokens"] = Whole(),
                    // Nulo nos registros anteriores à observabilidade ou quando a chamada falhou antes do id.
                    ["model"] = NullableText("Id do modelo que atendeu a chamada; nulo quando desconhecido.")
                })),
                ["plan"] = plan,
                ["steps"] = List(step),
                ["checkpoints"] = List(checkpoint),
                ["result"] = result,
                ["contextVersion"] = NullableText(),
                ["recoversBootId"] = NullableText(),
                ["recoveredByBootId"] = NullableText(),
                ["createdAt"] = Time(),
                ["updatedAt"] = Time(),
                ["finishedAt"] = NullableTime(),
                ["errorCode"] = NullableText()
            });

        // O brief é opcional: o contrato de antes continua valendo, e quem não conhece o campo ignora.
        return Object(["boot"], new JsonObject { ["boot"] = boot, ["brief"] = TaskBriefJson.Schema() });
    }
}
