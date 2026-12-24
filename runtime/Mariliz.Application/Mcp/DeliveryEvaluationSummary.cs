using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Quality.Delivery;

namespace Mariliz.Application.Mcp;

/// <summary>
/// O resumo da avaliação final que <c>spock_delivery_check</c> devolve: números, estados e o porquê de cada gate, sem o texto dos critérios
/// nem trechos de código (o texto dos critérios só sai com a política do vínculo, e a avaliação completa está em quality.delivery.evaluate).
/// Campo opcional: quem lê o contrato antigo continua válido.
/// </summary>
internal static class DeliveryEvaluationSummary
{
    private static JsonObject Text(string description) => new() { ["type"] = "string", ["description"] = description };

    private static JsonObject Enum(string description, params string[] values) =>
        new() { ["type"] = "string", ["enum"] = new JsonArray(values.Select(value => (JsonNode)value).ToArray()), ["description"] = description };

    private static JsonObject Number(string description) => new() { ["type"] = "integer", ["minimum"] = 0, ["description"] = description };

    private static JsonObject Strings(string description) => new() { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = description };

    private static JsonObject ObjectOf(string description, JsonObject properties, params string[] required) => new()
    {
        ["type"] = "object", ["description"] = description, ["required"] = new JsonArray(required.Select(name => (JsonNode)name).ToArray()),
        ["properties"] = properties, ["additionalProperties"] = false
    };

    private static JsonObject ListOf(string description, JsonObject item) => new() { ["type"] = "array", ["description"] = description, ["items"] = item };

    public static JsonObject Schema() => ObjectOf(
        "A avaliação final da entrega, só com números, estados e o porquê de cada gate: indicadores separados, sem nota única, estimados por regras escritas (cada uma com versão). A avaliação completa, com métodos, fontes e evidências, está em quality.delivery.evaluate na interface.",
        new JsonObject
        {
            ["contract"] = Text("Versão do contrato da avaliação."),
            ["methodVersion"] = Text("Versão dos métodos: resultados só se comparam com a mesma versão."),
            ["inputsHash"] = Text("Identifica os insumos: os mesmos insumos e a mesma versão dão o mesmo resultado."),
            ["gates"] = ObjectOf("Os gates da política (padrão do motor, ajustado pelo projeto em deliveryGates). blocked impede a conclusão automática da tarefa; não bloqueia PR nem merge no provedor.",
                new JsonObject
                {
                    ["outcome"] = Enum("blocked se algum gate bloqueou; needs_input se algum pede uma pessoa ou falta insumo; passed se todos passaram.",
                        DeliveryGateStatuses.Passed, DeliveryGateStatuses.NeedsInput, DeliveryGateStatuses.Blocked),
                    ["blocksAutomaticCompletion"] = new JsonObject { ["type"] = "boolean", ["description"] = "A conclusão automática da tarefa pelo Spock está impedida." },
                    ["results"] = ListOf("Um por gate.", ObjectOf("Um gate.", new JsonObject
                    {
                        ["id"] = Text("DG-..."),
                        ["status"] = Enum("Resultado.", DeliveryGateStatuses.Passed, DeliveryGateStatuses.NeedsInput, DeliveryGateStatuses.Blocked),
                        ["mode"] = Enum("O que a falha faz.", "informative", "warning", "blocking"),
                        ["mandatory"] = new JsonObject { ["type"] = "boolean", ["description"] = "Gate do piso: o projeto não o afrouxa." },
                        ["why"] = Text("O porquê: o indicador, o que foi observado, o limite e o efeito.")
                    }, "id", "status", "mode", "mandatory", "why")),
                    ["policyIssues"] = ListOf("O que da política do projeto não pôde valer.", ObjectOf("Um aviso.", new JsonObject
                    {
                        ["gateId"] = Text("O gate, ou vazio."), ["code"] = Text("Código do aviso."), ["message"] = Text("O que foi ignorado e por quê.")
                    }, "gateId", "code", "message"))
                }, "outcome", "blocksAutomaticCompletion", "results", "policyIssues"),
            ["indicators"] = ListOf("Os indicadores, separados.", ObjectOf("Um indicador.", new JsonObject
            {
                ["id"] = Text("requirements-coverage, plan-adherence, test-quality, code-quality, residual-risk, evaluation-confidence ou semantic-similarity."),
                ["state"] = Enum("Mensurado, não mensurável (faltou insumo; não é zero) ou não implementado.", IndicatorStates.Measured, IndicatorStates.NotMeasurable, IndicatorStates.NotImplemented),
                ["summary"] = Text("O valor em uma linha, ou o motivo de não haver."),
                ["method"] = Text("Versão do método (a fórmula completa está na avaliação completa).")
            }, "id", "state", "summary", "method")),
            ["confidence"] = ObjectOf("Quanto esta avaliação merece ser levada a sério (não é a chance de a entrega estar certa).", new JsonObject
            {
                ["level"] = Enum("Nível.", ConfidenceLevels.Low, ConfidenceLevels.Medium, ConfidenceLevels.High),
                ["measurable"] = Number("Indicadores mensuráveis."), ["ofIndicators"] = Number("De quantos.")
            }, "level", "measurable", "ofIndicators"),
            ["residualRisk"] = ObjectOf("Quantas pendências a lista de risco residual tem, por tipo.", new JsonObject
            {
                ["total"] = Number("Entradas."),
                ["byKind"] = ListOf("Por tipo.", ObjectOf("Um tipo.", new JsonObject { ["kind"] = Text("Tipo."), ["count"] = Number("Entradas.") }, "kind", "count"))
            }, "total", "byKind"),
            ["limitations"] = Strings("O que esta avaliação não cobre.")
        },
        "contract", "methodVersion", "inputsHash", "gates", "indicators", "confidence", "residualRisk", "limitations");

    public static JsonObject Of(DeliveryEvaluation evaluation)
    {
        var indicators = evaluation.Indicators;
        return new JsonObject
        {
            ["contract"] = evaluation.Contract,
            ["methodVersion"] = evaluation.MethodVersion,
            ["inputsHash"] = evaluation.InputsHash,
            ["gates"] = new JsonObject
            {
                ["outcome"] = evaluation.Gates.Outcome,
                ["blocksAutomaticCompletion"] = evaluation.Gates.BlocksAutomaticCompletion,
                ["results"] = new JsonArray(evaluation.Gates.Results.Select(result => (JsonNode)new JsonObject
                {
                    ["id"] = result.Id, ["status"] = result.Status, ["mode"] = result.Mode, ["mandatory"] = result.Mandatory, ["why"] = result.Why
                }).ToArray()),
                ["policyIssues"] = new JsonArray(evaluation.Gates.PolicyIssues.Select(issue => (JsonNode)new JsonObject
                {
                    ["gateId"] = issue.GateId, ["code"] = issue.Code, ["message"] = issue.Message
                }).ToArray())
            },
            ["indicators"] = new JsonArray(Lines(indicators).Select(line => (JsonNode)new JsonObject
            {
                ["id"] = line.Id, ["state"] = line.State, ["summary"] = line.Summary, ["method"] = line.Method
            }).ToArray()),
            ["confidence"] = new JsonObject { ["level"] = indicators.Confidence.Level, ["measurable"] = indicators.Confidence.Measurable, ["ofIndicators"] = indicators.Confidence.OfIndicators },
            ["residualRisk"] = new JsonObject
            {
                ["total"] = indicators.Risk.Total,
                ["byKind"] = new JsonArray(indicators.Risk.ByKind.Select(item => (JsonNode)new JsonObject { ["kind"] = item.Key, ["count"] = item.Count }).ToArray())
            },
            ["limitations"] = new JsonArray(evaluation.Limitations.Select(item => (JsonNode)item).ToArray())
        };
    }

    // A seção de texto que o agente lê: o que bloqueia e o que pede entrada primeiro, depois os indicadores.
    public static void Append(StringBuilder text, DeliveryEvaluation evaluation)
    {
        text.AppendLine("## Avaliação final (estimativa por regras escritas, sem nota única)");
        text.AppendLine($"Gates: {evaluation.Gates.Outcome}{(evaluation.Gates.BlocksAutomaticCompletion ? ". A conclusão automática da tarefa está impedida; isto não bloqueia PR nem merge no provedor" : "")}.");
        foreach (var gate in evaluation.Gates.Results.Where(gate => gate.Status != DeliveryGateStatuses.Passed))
        {
            text.AppendLine($"- [{gate.Status}] {gate.Why}");
            if (NextStep(gate.Id) is { } next) text.AppendLine($"  Para liberar: {next}");
        }
        foreach (var line in Lines(evaluation.Indicators))
            text.AppendLine($"- {line.Name}: {line.Summary}");
        foreach (var issue in evaluation.Gates.PolicyIssues) text.AppendLine($"- Política do projeto: {issue.Message}");
        text.AppendLine();
    }

    /// <summary>Como um teste é ligado a um critério de história: o mesmo texto no próximo passo, na nota por história e no brief.</summary>
    public const string CriterionMarkGuide =
        "Para um teste contar como evidência de um critério de história, cite no nome dele a história e a posição do critério, contando as caixas de aceite dela no backlog de cima para baixo (US-8 CA2), num teste novo ou em linha alterada, uma marca por critério; depois commite, revise de novo (spock_review_changes) e confira.";

    /// <summary>
    /// O que o agente precisa chamar ou informar para o gate passar, em palavras. Vale só para o que o agente consegue fazer; o que depende de uma
    /// pessoa diz isso. O Spock nunca aceita do agente o resultado de um teste: só conta a execução que ele mesmo observou.
    /// </summary>
    internal static string? NextStep(string gateId) => gateId switch
    {
        DeliveryGateIds.CriteriaPresent or DeliveryGateIds.CriteriaWithEvidence =>
            "chame spock_delivery_check com story (o id da história do backlog que o pedido cita, como US-16; várias, até 3, separadas por vírgula) para o Spock ler os critérios de aceite e medir a cobertura; sem história no pedido, os critérios vêm do item ou da revisão que a pessoa rodou. Escreva os testes e o código que cobrem cada critério e cite-os no PR. " + CriterionMarkGuide,
        DeliveryGateIds.ReviewFresh =>
            "chame spock_review_changes de novo (com a pasta limpa ele revisa os commits da branch contra a base) e depois spock_delivery_check. Uma revisão feita antes do commit continua valendo depois dele se o conteúdo não mudou.",
        DeliveryGateIds.TestsObserved =>
            "o Spock só conta testes que ele mesmo executou: chame spock_run_checks com kind=test (ele roda o que a pessoa autorizou na tela Qualidade, em Verificações) e depois spock_delivery_check de novo. Se ele disser que a verificação não está autorizada, peça à pessoa que autorize e relate no PR o que você rodou à mão (npm test, dotnet test) como relato, sem dizer que este gate passou. Mudou código depois da execução, rode de novo.",
        _ => null
    };

    private sealed record Line(string Id, string Name, string State, string Summary, string Method);

    private static IEnumerable<Line> Lines(DeliveryIndicators indicators)
    {
        yield return new(indicators.Coverage.Id, indicators.Coverage.Name, indicators.Coverage.State,
            indicators.Coverage is { State: IndicatorStates.Measured, Ratio: { } ratio }
                ? $"{indicators.Coverage.Covered} de {indicators.Coverage.Total} critérios com evidência ({Percent(ratio)}), critérios {Origin(indicators.Coverage.CriteriaOrigin)}"
                : $"não mensurável: {indicators.Coverage.Reason}", Version(indicators.Coverage.Method));
        yield return new(indicators.Plan.Id, indicators.Plan.Name, indicators.Plan.State,
            indicators.Plan is { State: IndicatorStates.Measured, Ratio: { } planRatio }
                ? $"{indicators.Plan.Touched} de {indicators.Plan.Mappable} passos conferíveis com arquivos tocados ({Percent(planRatio)}); {indicators.Plan.ExtraScope.Count} arquivo(s) fora do plano"
                : $"não mensurável: {indicators.Plan.Reason}", Version(indicators.Plan.Method));
        yield return new(indicators.Tests.Id, indicators.Tests.Name, indicators.Tests.State,
            indicators.Tests.State == IndicatorStates.Measured
                ? $"execução {indicators.Tests.Execution}; {indicators.Tests.ProductionWithTest} de {indicators.Tests.ProductionFilesChanged} arquivos de produção alterados com teste correspondente alterado; {indicators.Tests.DeletedTestFiles.Count} teste(s) apagado(s)"
                : $"execução {indicators.Tests.Execution}; não mensurável: {indicators.Tests.Reason}", Version(indicators.Tests.Method));
        yield return new(indicators.Code.Id, indicators.Code.Name, indicators.Code.State,
            $"{indicators.Code.Findings} achado(s), {indicators.Code.Open} em aberto e {indicators.Code.Resolved} resolvido(s)", Version(indicators.Code.Method));
        yield return new(indicators.Risk.Id, indicators.Risk.Name, indicators.Risk.State,
            indicators.Risk.Total == 0 ? "nenhuma pendência na lista (não é aprovação: veja os limites)"
                : $"{indicators.Risk.Total} pendência(s): {string.Join(", ", indicators.Risk.ByKind.Select(item => $"{item.Key} {item.Count}"))}", Version(indicators.Risk.Method));
        yield return new(indicators.Confidence.Id, indicators.Confidence.Name, indicators.Confidence.State,
            $"{indicators.Confidence.Level} ({indicators.Confidence.Measurable} de {indicators.Confidence.OfIndicators} indicadores mensuráveis)", Version(indicators.Confidence.Method));
        yield return new(indicators.Similarity.Id, indicators.Similarity.Name, indicators.Similarity.State, "não implementado: o produto não tem índice vetorial", Version(indicators.Similarity.Method));
    }

    private static string Origin(string? origin) => origin switch
    {
        CriteriaOrigins.Inferred => "inferidos do texto do item",
        CriteriaOrigins.Backlog => "lidos da história do backlog do projeto",
        _ => "informados"
    };

    private static string Percent(double value) => (value * 100).ToString("0.#", CultureInfo.InvariantCulture) + "%";

    // O método começa com "id/versão:"; só isso interessa ao resumo.
    private static string Version(string method) => method.Split(':', 2)[0];
}
