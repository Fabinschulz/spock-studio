using System.Text.Json.Nodes;
using Mariliz.Application.Context;

namespace Mariliz.Application.Mcp;

// F3: o pacote de abertura de sessão do Context Engine (F2) para a IDE, em texto e em JSON. O JSON segue
// contracts/schemas/mcp/spock_context_bootstrap.output.schema.json; um teste confere que o schema daqui é o mesmo.
public static class ContextBootstrapTool
{
    public const string Name = "spock_context_bootstrap";

    private static JsonObject Text(string description) => new() { ["type"] = "string", ["description"] = description };

    private static JsonObject Enum(params string[] values) => new() { ["type"] = "string", ["enum"] = new JsonArray(values.Select(v => (JsonNode)v).ToArray()) };

    public static JsonObject OutputSchema() => new()
    {
        ["type"] = "object",
        ["required"] = new JsonArray("projectId", "intent", "contextVersion", "budgetTokens", "usedTokens", "composedAt", "items", "omitted", "limitations"),
        ["properties"] = new JsonObject
        {
            ["projectId"] = Text("Id da cópia de trabalho (p-)."),
            ["stableId"] = new JsonObject { ["type"] = new JsonArray("string", "null"), ["description"] = "Id estável do projeto (spk-), do spock.yaml (ou do mariliz.yaml de um projeto anterior à troca de nome)." },
            ["intent"] = Enum([.. ContextIntents.ForMcp]),
            ["contextVersion"] = Text("Muda quando algo declarado ou aprovado muda; não a cada sincronização."),
            ["budgetTokens"] = new JsonObject { ["type"] = "integer" },
            ["usedTokens"] = new JsonObject { ["type"] = "integer" },
            ["composedAt"] = new JsonObject { ["type"] = "string", ["format"] = "date-time" },
            ["items"] = new JsonObject
            {
                ["type"] = "array",
                ["items"] = new JsonObject
                {
                    ["type"] = "object",
                    ["required"] = new JsonArray("section", "text", "source", "ref", "classification", "freshness"),
                    ["properties"] = new JsonObject
                    {
                        ["section"] = Enum([.. ContextEngine.SectionIds(ContextIntents.ForMcp)]),
                        ["text"] = Text("O item como a IDE o lê."),
                        ["source"] = Text("De onde veio: spock, a declaração (spock.yaml ou mariliz.yaml), o lock (spock.lock ou mariliz.lock), o provedor da integração ou cloud:<provedor>."),
                        ["ref"] = Text("O que identifica o item na origem."),
                        ["classification"] = Enum(ContextClassifications.Discovered, ContextClassifications.Declared, ContextClassifications.Approved,
                            ContextClassifications.Integration, ContextClassifications.Calculated, ContextClassifications.Inferred, ContextClassifications.Reference),
                        ["observedAt"] = new JsonObject { ["type"] = new JsonArray("string", "null"), ["format"] = "date-time" },
                        ["freshness"] = Enum(ContextFreshness.Fresh, ContextFreshness.Stale, ContextFreshness.Unknown)
                    },
                    ["additionalProperties"] = false
                }
            },
            ["omitted"] = new JsonObject
            {
                ["type"] = "array",
                ["description"] = "Itens fora pelo orçamento e por política (limite, duplicado, fonte fechada, papel).",
                ["items"] = new JsonObject
                {
                    ["type"] = "object",
                    ["required"] = new JsonArray("section", "ref", "reason"),
                    ["properties"] = new JsonObject
                    {
                        ["section"] = Text("Seção do item."),
                        ["ref"] = Text("Item que ficou de fora."),
                        ["reason"] = Text("Por quê."),
                        ["code"] = Enum(OmissionCodes.Budget, OmissionCodes.Limit, OmissionCodes.Duplicate, OmissionCodes.IdeClosed,
                            OmissionCodes.OutsideRole, OmissionCodes.Withheld)
                    },
                    ["additionalProperties"] = false
                }
            },
            ["limitations"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } },
            ["selection"] = new JsonObject
            {
                ["type"] = "array",
                ["description"] = "Peças da política de contexto: used/skipped/empty (Fase 2 v1).",
                ["items"] = new JsonObject
                {
                    ["type"] = "object",
                    ["required"] = new JsonArray("piece", "state"),
                    ["properties"] = new JsonObject
                    {
                        ["piece"] = Enum([.. ContextPieces.All]),
                        ["state"] = Enum(ContextSelectionStates.Used, ContextSelectionStates.Skipped, ContextSelectionStates.Empty,
                            ContextSelectionStates.NotApplicable),
                        ["reason"] = new JsonObject { ["type"] = new JsonArray("string", "null") },
                        ["itemCount"] = new JsonObject { ["type"] = "integer" },
                        ["omittedCount"] = new JsonObject { ["type"] = "integer" }
                    },
                    ["additionalProperties"] = false
                }
            },
            ["focus"] = new JsonObject
            {
                ["type"] = "object",
                ["description"] = "O foco pedido (development e investigation), já normalizado: o caminho relativo ao projeto ou a chave do item. Ausente sem foco.",
                ["required"] = new JsonArray("kind", "value"),
                ["properties"] = new JsonObject
                {
                    ["kind"] = Enum([.. ContextFocusKinds.All]),
                    ["value"] = Text("O arquivo, a pasta ou o item.")
                },
                ["additionalProperties"] = false
            }
        },
        ["additionalProperties"] = false
    };

    public static readonly McpToolInfo Info = new(
        Name, "Contexto de abertura do projeto",
        "Comece por aqui numa sessão nova: identidade do projeto (id estável e cópia), o que cada integração e conexão cloud libera, " +
        "há quanto tempo cada uma foi lida, divergências do Harness e avisos. Cada item diz de onde veio, como foi obtido e se está atual. " +
        "Compacto (até 1.500 tokens por padrão) e, no padrão, sem conteúdo das fontes externas. " +
        "'intent' dá o mesmo formato para outro trabalho: development (antes de mexer no código), management (indicadores, riscos e marcos já calculados), " +
        "infrastructure (leituras cloud e o que a IaC registrou), delivery (o que a revisão da Qualidade apurou), investigation (investigar uma falha: " +
        "o que mudou, achados, IaC, decisões e riscos) e architecture (antes de decidir uma estrutura ou mexer em fronteira entre módulos: o mapa do índice com os módulos, " +
        "quem usa quem com a classe de cada ligação, os ciclos e o que o mapa não vê; mais os padrões de engenharia que valem para a stack). 'focus' (arquivo ou pasta do projeto, ou a chave de um item como PROJ-123 ou #45) vale em " +
        "development e investigation: traz trechos do índice sobre o foco, o conhecimento aprovado pela equipe, o mapa de quem usa e o que usa (arquivo ou pasta) e, " +
        "no item, o que a fonte diz dele. 'question' diz o que você quer saber e ajusta o que entra primeiro. " +
        "Só entra o que a política do vínculo libera à IDE; o que falta vem em 'limitations'.",
        new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["project"] = new JsonObject
                {
                    ["type"] = "string",
                    ["description"] = "Nome ou id do projeto, como em spock_list_projects. Sem ele, vale o projeto da pasta atual."
                },
                ["intent"] = new JsonObject
                {
                    ["type"] = "string", ["enum"] = new JsonArray([.. ContextIntents.ForMcp.Select(intent => (JsonNode)intent)]),
                    ["description"] = $"Para que o contexto serve (padrão {ContextIntents.Bootstrap})."
                },
                ["focus"] = new JsonObject
                {
                    ["type"] = "string", ["maxLength"] = ContextFocusInput.MaxLength,
                    ["description"] = "Sobre o que se vai trabalhar, só em development e investigation: um arquivo ou pasta do projeto (src/Orders/OrderService.cs) " +
                                      "ou a chave de um item (PROJ-123, #45). Caminho com '..', absoluto fora do projeto ou começando com '-' é recusado."
                },
                ["question"] = new JsonObject
                {
                    ["type"] = "string", ["maxLength"] = ContextQuestions.MaxLength,
                    ["description"] = "O que se quer saber, só em development e investigation, numa frase. O tipo da pergunta (onde fica, por que mudou, quem usa, qual a regra, " +
                                      "andamento) reordena o pacote: o que entra primeiro e o que é cortado primeiro se o orçamento apertar. Sem 'focus', o texto dela é a " +
                                      "consulta da evidência. Conhecimento que saiu de uso só entra quando a pergunta é sobre o histórico ('por que', 'quando mudou')."
                },
                ["budget_tokens"] = new JsonObject
                {
                    ["type"] = "integer", ["minimum"] = ContextEngine.MinBudget, ["maximum"] = ContextEngine.MaxBudget,
                    ["description"] = "Orçamento do pacote em tokens. Padrão por intenção: " +
                                      string.Join(", ", ContextIntents.ForMcp.Select(intent => $"{intent} {ContextIntents.DefaultBudget(intent)}")) + "."
                }
            },
            ["additionalProperties"] = false
        },
        OutputSchema: OutputSchema(), ContractVersion: 2);

    public static McpReply Reply(ContextPackage package)
    {
        // Aviso SOURCE_STALE só para integração: profile/index stale usam outro frescor e não são "fonte sincronizada".
        var staleSource = package.Items.Any(item =>
            item.Classification == ContextClassifications.Integration && item.Freshness == ContextFreshness.Stale);
        var limitations = package.Limitations.ToList();
        string? warning = null;
        if (staleSource)
        {
            warning = McpErrorCodes.SourceStale;
            limitations.Add("Uma ou mais fontes de integração no pacote estão com frescor stale (SOURCE_STALE).");
        }

        var selection = ContextSelection.Of(package);
        if (selection.Any(entry => entry.State == ContextSelectionStates.Skipped))
            limitations.Add("Há peças de contexto puladas: leia 'selection' e 'omitted[].code'; use spock_search_project ou focus se faltar evidência.");

        return new McpReply(package.Text, Structured(package, limitations, selection), warning);
    }

    public static JsonObject Structured(ContextPackage package) =>
        Structured(package, package.Limitations, ContextSelection.Of(package));

    private static JsonObject Structured(ContextPackage package, IReadOnlyList<string> limitations, IReadOnlyList<ContextSelectionEntry> selection)
    {
        var omissions = package.Omitted.Concat(package.Skipped ?? []).ToList();
        return new JsonObject
        {
            ["projectId"] = package.ProjectId,
            ["stableId"] = package.StableId,
            ["intent"] = package.Intent,
            ["contextVersion"] = package.ContextVersion,
            ["budgetTokens"] = package.BudgetTokens,
            ["usedTokens"] = package.UsedTokens,
            ["composedAt"] = package.ComposedAt.ToString("O"),
            ["items"] = new JsonArray(package.Items.Select(item => (JsonNode)new JsonObject
            {
                ["section"] = item.Section,
                ["text"] = item.Text,
                ["source"] = item.Source,
                ["ref"] = item.Ref,
                ["classification"] = item.Classification,
                ["observedAt"] = item.ObservedAt?.ToString("O"),
                ["freshness"] = item.Freshness
            }).ToArray()),
            ["omitted"] = new JsonArray(omissions.Select(omission => (JsonNode)new JsonObject
            {
                ["section"] = omission.Section,
                ["ref"] = omission.Ref,
                ["reason"] = omission.Reason,
                ["code"] = omission.Code
            }).ToArray()),
            ["limitations"] = new JsonArray(limitations.Select(limitation => (JsonNode)limitation).ToArray()),
            ["selection"] = new JsonArray(selection.Select(entry => (JsonNode)new JsonObject
            {
                ["piece"] = entry.Piece,
                ["state"] = entry.State,
                ["reason"] = entry.Reason,
                ["itemCount"] = entry.ItemCount,
                ["omittedCount"] = entry.OmittedCount
            }).ToArray())
        }.WithFocus(package.Focus);
    }

    // Sem foco o JSON é o de sempre: o campo só existe quando houve pedido.
    private static JsonObject WithFocus(this JsonObject json, ContextFocusInfo? focus)
    {
        if (focus is not null) json["focus"] = new JsonObject { ["kind"] = focus.Kind, ["value"] = focus.Value };
        return json;
    }
}
