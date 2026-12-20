using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Audit;

public sealed partial class ProjectAuditService
{
    // As entradas de auditoria sobre o ciclo de trabalho: boot, repositório, execução e regras de permissão.
    private static IEnumerable<AuditEntry> DescribeWorkflow(AuditRecord record, Dictionary<string, (bool Feeds, string Kinds, bool Tracks)> state, Dictionary<string, string> names)
    {
        var d = record.Detail;
        var integrationId = Text(d, "integrationId");
        var resource = Clean(Text(d, "resource"));
        AuditEntry Entry(string suffix, string category, string title, string detail) =>
            new($"audit:{record.Line}{suffix}", record.At, category, title, detail, AuditSources.Audit, null, record.Line);

        switch (record.Action)
        {
            case AuditActions.ReadinessTicketComment:
                yield return Entry("", AuditCategories.Change, $"Prontidão da tarefa {Clean(Text(d, "taskKey"))} registrada no ticket",
                    $"Rodada {Clean(Text(d, "round"))}, resultado {Clean(Text(d, "state"))}, confirmada pela pessoa. O texto do comentário não é registrado aqui.");
                break;
            case AuditActions.RepositoryPrepared:
                yield return Entry("", AuditCategories.Change, $"Ambiente isolado preparado para a branch {Clean(Text(d, "workBranch"))}",
                    $"Partiu de {Clean(Text(d, "baseBranch"))} ({(JsonRead.Flag(d, "created") ? "ambiente novo" : "ambiente já existente retomado")}; base: {Clean(Text(d, "fetch"))}). A pasta original do projeto não foi alterada.");
                break;
            case AuditActions.WorkspaceDiscarded:
                yield return Entry("", AuditCategories.Change, $"Ambiente isolado descartado: {Clean(Text(d, "branch"))}",
                    "Só depois de conferir que não havia alteração nem commit sem envio. O pedido e o registro ficaram como evidência.");
                break;
            case AuditActions.RunLinked:
                yield return Entry("", AuditCategories.Change, $"Execução ligada a {ItemText(d)}", $"Execução {Clean(Text(d, "runId"))}. O vínculo fica só neste computador.");
                break;
            case AuditActions.RunUnlinked:
                yield return Entry("", AuditCategories.Change, $"Execução desligada de {ItemText(d)}", $"Execução {Clean(Text(d, "runId"))}.");
                break;
            case AuditActions.ProfileRefreshed:
                yield return Entry("", AuditCategories.Read, "Perfil de tecnologias do projeto atualizado",
                    $"{Count(Count(d, "technologies"), "tecnologia", "tecnologias")}; {Count(Count(d, "changes"), "mudança", "mudanças")} desde o perfil anterior.");
                break;
            case AuditActions.AssistantAnswered:
                yield return Entry("", AuditCategories.Model, "Pergunta de gestão respondida pela IA",
                    $"{Count(Count(d, "facts"), "fato consultado", "fatos consultados")}, {Count(d, "cited")} citado(s) e {Count(d, "rejected")} recusado(s) na conferência; " +
                    $"{Count(d, "inputTokens")} tokens de entrada e {Count(d, "outputTokens")} de saída.");
                break;
            case AuditActions.InvestigationAnswered:
                yield return Entry("", AuditCategories.Model, "Investigação de gestão concluída pela IA",
                    $"{Count(Count(d, "rounds"), "rodada", "rodadas")}, {Count(Count(d, "consulted"), "evidência citada", "evidências citadas")} e {Count(d, "rejected")} recusada(s); " +
                    $"{Count(Count(d, "modelCalls"), "chamada", "chamadas")} ao modelo, {Count(d, "inputTokens")} tokens de entrada e {Count(d, "outputTokens")} de saída.");
                break;
            case AuditActions.BootStarted:
                yield return Entry("", AuditCategories.Context, "Boot iniciado", $"{BootLabel(Text(d, "mode"))} a partir de {Clean(Text(d, "origin"))}. O texto do pedido não é registrado.");
                break;
            case AuditActions.BootIntentModel:
                yield return Entry("", AuditCategories.Model, "Pedido interpretado com ajuda da IA",
                    $"{(Text(d, "stage") == "failed" ? "A resposta do modelo não serviu" : "O modelo respondeu")}; {Count(Count(d, "proposed"), "capacidade proposta", "capacidades propostas")}; " +
                    $"{Count(d, "inputTokens")} tokens de entrada e {Count(d, "outputTokens")} de saída. O texto do pedido não é registrado.");
                break;
            case AuditActions.ConversationTurn:
                yield return Entry("", AuditCategories.Model, ConversationTitle(Text(d, "state"), JsonRead.Flag(d, "limited")),
                    $"{Count(d["tools"] is JsonArray tools ? tools.Count : 0, "leitura do Spock", "leituras do Spock")}, " +
                    $"{Count(Count(d, "modelCalls"), "chamada", "chamadas")} ao modelo, {Count(d, "inputTokens")} tokens de entrada e {Count(d, "outputTokens")} de saída. " +
                    "A pergunta e a resposta não são registradas aqui.");
                break;
            case AuditActions.PipelineProgress:
                yield return Entry("", AuditCategories.Change, PipelineProgressTitle(Text(d, "outcome")), PipelineProgressDetail(d));
                break;
            case AuditActions.PermissionRuleCreated:
                yield return Entry("", AuditCategories.Decision, $"Regra \"sempre permitir\" criada: {RuleLabel(Text(d, "kind"), Text(d, "scope"))}",
                    $"Regra {Clean(Text(d, "ruleId"))}, criada na aprovação da execução {Clean(Text(d, "runId"))}. Vale neste projeto até ser revogada; essas ações deixam de esperar a pessoa.");
                break;
            case AuditActions.PermissionRuleRevoked:
                yield return Entry("", AuditCategories.Decision, $"Regra \"sempre permitir\" revogada: {RuleLabel(Text(d, "kind"), Text(d, "scope"))}",
                    $"Regra {Clean(Text(d, "ruleId"))}. As próximas ações desse tipo voltam a esperar a aprovação da pessoa.");
                break;
            case AuditActions.PermissionRuleUsed:
                yield return Entry("", AuditCategories.Change, "Aprovação dispensada pela regra \"sempre permitir\"",
                    $"Execução {Clean(Text(d, "runId"))}: {Count(d["actionIds"] is JsonArray used ? used.Count : 0, "ação aprovada", "ações aprovadas")} pela regra {Clean(Text(d, "ruleId"))}, sem esperar a pessoa.");
                break;
            case AuditActions.PermissionRuleSkipped:
                yield return Entry("", AuditCategories.Change, "Ação não executada: a regra \"sempre permitir\" foi revogada",
                    $"Execução {Clean(Text(d, "runId"))}: a regra {Clean(Text(d, "ruleId"))} deixou de valer antes da execução, e a ação ficou sem executar.");
                break;
            case AuditActions.PermissionRuleFileQuarantined:
                yield return Entry("", AuditCategories.Access, "Arquivo de regras \"sempre permitir\" ilegível",
                    "O arquivo foi posto de lado e nenhuma regra vale até a pessoa criar de novo. As aprovações voltam a ser manuais.");
                break;
            case AuditActions.BootFinished:
                yield return Entry("", AuditCategories.Context, "Boot encerrado",
                    $"{BootLabel(Text(d, "mode"))}: {Clean(Text(d, "state"))}{(Text(d, "outcome") is { Length: > 0 } outcome ? $", resultado {Clean(outcome)}" : "")}; {Count((d["capabilities"] as JsonArray)?.Count ?? 0, "capacidade usada", "capacidades usadas")}.");
                break;
            default:
                yield return Entry("", AuditCategories.Change, $"Operação registrada: {Clean(record.Action)}", "");
                break;
        }
    }
}
