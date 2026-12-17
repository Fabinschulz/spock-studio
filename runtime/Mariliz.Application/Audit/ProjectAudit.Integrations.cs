using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Audit;

public sealed partial class ProjectAuditService
{
    // As entradas de auditoria sobre fontes, conexões e canais.
    private static IEnumerable<AuditEntry> DescribeIntegrations(AuditRecord record, Dictionary<string, (bool Feeds, string Kinds, bool Tracks)> state, Dictionary<string, string> names)
    {
        var d = record.Detail;
        var integrationId = Text(d, "integrationId");
        var resource = Clean(Text(d, "resource"));
        AuditEntry Entry(string suffix, string category, string title, string detail) =>
            new($"audit:{record.Line}{suffix}", record.At, category, title, detail, AuditSources.Audit, null, record.Line);

        switch (record.Action)
        {
            case AuditActions.IntegrationLinked:
            {
                var kinds = KindsText(d);
                var feeds = Flag(d, "feedsKnowledge");
                state[integrationId] = (feeds, kinds, Flag(d, "trackProgress"));
                yield return Entry("", AuditCategories.Access, $"Fonte vinculada ao projeto: {resource}", $"Dados lidos: {kinds}. Política de contexto de IA: {Policy(feeds)}.");
                break;
            }
            case AuditActions.IntegrationScopeChanged:
            {
                var kinds = KindsText(d);
                var feeds = Flag(d, "feedsKnowledge");
                var tracks = Flag(d, "trackProgress");
                var known = state.TryGetValue(integrationId, out var previous);
                state[integrationId] = (feeds, kinds, tracks);
                var changedPolicy = !known || previous.Feeds != feeds;
                var changedKinds = !known || previous.Kinds != kinds;
                var changedTracking = known && previous.Tracks != tracks;
                if (changedTracking)
                    yield return Entry("t", AuditCategories.Access, $"Atualização do card em {resource}: {(tracks ? "ligada" : "desligada")}",
                        tracks
                            ? "Ao iniciar a análise de uma tarefa deste projeto, o Spock comenta no card e o move para andamento."
                            : "O Spock não escreve mais no card ao iniciar a análise de uma tarefa deste projeto.");
                if (known && changedPolicy)
                    yield return Entry("p", AuditCategories.Context, $"Política de contexto de IA de {resource}: de {Policy(previous.Feeds)} para {Policy(feeds)}",
                        feeds ? "Os itens sincronizados passam a poder virar contexto dos agentes." : "Os itens sincronizados deixam de poder virar contexto dos agentes.");
                if (known && changedKinds)
                    yield return Entry("k", AuditCategories.Access, $"Recorte de {resource} alterado: de {previous.Kinds} para {kinds}",
                        "O que saiu do recorte foi apagado do que já estava sincronizado.");
                if (!known)
                    yield return Entry("", AuditCategories.Access, $"Recorte ou política de {resource} alterados", $"Dados lidos: {kinds}. Política de contexto de IA: {Policy(feeds)}.");
                else if (!changedPolicy && !changedKinds && !changedTracking)
                    yield return Entry("", AuditCategories.Access, $"Recorte e política de {resource} salvos sem mudança", $"Dados lidos: {kinds}. Política de contexto de IA: {Policy(feeds)}.");
                break;
            }
            case AuditActions.IntegrationUnlinked:
                state.Remove(integrationId);
                yield return Entry("", AuditCategories.Access, $"Fonte desvinculada do projeto: {resource}", "O que estava sincronizado dela foi apagado deste computador.");
                break;
            case AuditActions.IntegrationSynced:
                yield return Entry("", AuditCategories.Read, $"Leitura de {names.GetValueOrDefault(integrationId) ?? "uma fonte vinculada"}", $"{SyncStatus(Text(d, "status"))}; {Count(Count(d, "fetched"), "item lido", "itens lidos")}.");
                break;
            case AuditActions.IntegrationWorkItemPrepared:
                yield return Entry("", AuditCategories.Read, $"Ticket lido por inteiro em {names.GetValueOrDefault(integrationId) ?? "uma fonte vinculada"}",
                    $"{Count(Count(d, "comments"), "comentário", "comentários")}, {Count(Count(d, "attachments"), "anexo", "anexos")} ({Count(Count(d, "downloaded"), "baixado", "baixados")}, {Count(Count(d, "refused"), "recusado ou adiado", "recusados ou adiados")}).");
                break;
            case AuditActions.IntegrationAttachmentInterpreted:
                yield return Entry("", AuditCategories.Read,
                    Flag(d, "leftComputer") ? "Anexo do ticket interpretado por um modelo externo" : "Anexo do ticket lido pelo Spock",
                    Flag(d, "leftComputer")
                        ? $"A imagem foi enviada ao provedor {Clean(Text(d, "provider"))} (modelo {Clean(Text(d, "model"))}), a pedido e com a confirmação da pessoa; resultado: {Clean(Text(d, "status"))}."
                        : $"Texto extraído no computador, sem modelo; {Count(Count(d, "secretsMasked"), "trecho com segredo mascarado", "trechos com segredo mascarado")}.");
                break;
            case AuditActions.IntegrationPullRequestRead:
                yield return Entry("", AuditCategories.Read, $"Leitura do pull request {Text(d, "number")} de {names.GetValueOrDefault(integrationId) ?? "uma fonte vinculada"}",
                    $"Só leitura, a pedido da pessoa; nada foi gravado no provedor. {Count(Count(d, "gaps"), "parte não lida", "partes não lidas")}.");
                break;
            case AuditActions.IntegrationPullRequestWrite:
                yield return Entry("", AuditCategories.Decision, PullRequestWriteTitle(d, names.GetValueOrDefault(integrationId)),
                    "Ação da pessoa no provedor Git, com confirmação por ação. O texto enviado e a credencial não ficam no registro: só o resumo (hash) do conteúdo.");
                break;
            case AuditActions.IntegrationSyncListenerFailed:
                yield return Entry("", AuditCategories.Read, "Um ouvinte do fim da sincronização falhou", "A sincronização foi gravada; o erro ficou no tipo registrado.");
                break;
            case AuditActions.ConnectionCreated:
                yield return Entry("", AuditCategories.Credential, $"Conexão criada: {Clean(Text(d, "name"))}", $"Provedor: {Clean(Text(d, "provider"))}. Conexão usada por este projeto.");
                break;
            case AuditActions.ConnectionCredentialUpdated:
                yield return Entry("", AuditCategories.Credential, $"Credencial atualizada: {Clean(Text(d, "name"))}", "A nova credencial foi conferida com o provedor antes de substituir a antiga.");
                break;
            case AuditActions.ConnectionDisconnected:
                yield return Entry("", AuditCategories.Credential, $"Conexão desconectada: {Clean(Text(d, "name"))}",
                    Flag(d, "revoked") ? "A autorização foi revogada no provedor e apagada deste computador." : "A credencial foi apagada deste computador.");
                break;
            case AuditActions.ConnectionOAuthRenewed:
                yield return Entry("", AuditCategories.Credential, $"Autorização renovada: {Clean(Text(d, "name"))}", "O acesso concedido pelo login com a conta foi renovado sem a pessoa entrar de novo.");
                break;
            case AuditActions.ConnectionAuthLost:
                yield return Entry("", AuditCategories.Credential, $"Autorização perdida: {Clean(Text(d, "name"))}", "O provedor não aceita mais a autorização. É preciso entrar de novo; os vínculos e o histórico sincronizado ficam.");
                break;
            case AuditActions.ConnectionRemoved:
                yield return Entry("", AuditCategories.Credential, $"Conexão removida: {Clean(Text(d, "name"))}", "A conexão e a credencial saíram deste computador.");
                break;
            case AuditActions.IntegrationSyncBookkeepingFailed:
                yield return Entry("", AuditCategories.Read, "O registro do fim de uma sincronização falhou", "Os itens lidos ficaram gravados; o erro ficou no tipo registrado.");
                break;
            default:
                yield return Entry("", AuditCategories.Change, $"Operação registrada: {Clean(record.Action)}", "");
                break;
        }
    }
}
