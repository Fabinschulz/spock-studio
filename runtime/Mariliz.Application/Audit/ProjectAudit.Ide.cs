using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Audit;

public sealed partial class ProjectAuditService
{
    // As entradas de auditoria sobre o uso do Spock pela IDE.
    private static IEnumerable<AuditEntry> DescribeIde(AuditRecord record, Dictionary<string, (bool Feeds, string Kinds, bool Tracks)> state, Dictionary<string, string> names)
    {
        var d = record.Detail;
        var integrationId = Text(d, "integrationId");
        var resource = Clean(Text(d, "resource"));
        AuditEntry Entry(string suffix, string category, string title, string detail) =>
            new($"audit:{record.Line}{suffix}", record.At, category, title, detail, AuditSources.Audit, null, record.Line);

        switch (record.Action)
        {
            case AuditActions.IdeContextRead:
                yield return Entry("", AuditCategories.Context, IdeReadTitle(Text(d, "tool")), IdeReadDetail(d));
                break;
            case AuditActions.IdeBootstrap:
                yield return Entry("", AuditCategories.Context, "Contexto de abertura entregue à IDE pelo hook de sessão",
                    $"Versão {Clean(Text(d, "contextVersion"))}: {Count(Count(d, "items"), "item", "itens")}, {Count(Count(d, "usedTokens"), "token", "tokens")}.");
                break;
            case AuditActions.IdePrompt:
                yield return Entry("", AuditCategories.Context, "Aviso entregue à IDE pelo hook por prompt", PromptSignalsDetail(d));
                break;
            case AuditActions.IdeStop:
                yield return Entry("", AuditCategories.Context, "Lembrete de fim de turno entregue à IDE pelo hook de encerramento", StopSignalsDetail(d));
                break;
            case AuditActions.IdeBoot:
                yield return Entry("", AuditCategories.Context, "Boot pedido pela IDE", IdeBootDetail(d));
                break;
            case AuditActions.IdeDenied:
                yield return Entry("", AuditCategories.Access, "Pedido da IDE recusado pelo Spock", IdeDeniedDetail(d));
                break;
            case AuditActions.IdeIndexRefreshed:
                yield return Entry("", AuditCategories.Context, "Índice de busca conferido antes de uma busca da IDE", IdeIndexDetail(d));
                break;
            case AuditActions.IdeConfigured:
                yield return Entry("", AuditCategories.Access, "Spock configurado numa ferramenta pela tela",
                    $"Ferramenta: {Clean(Text(d, "ide"))}. Servidor: {Clean(Text(d, "serverName"))}. Resultado: {Clean(Text(d, "outcome"))}. O servidor lê só este projeto.");
                break;
            default:
                yield return Entry("", AuditCategories.Change, $"Operação registrada: {Clean(record.Action)}", "");
                break;
        }
    }
}
