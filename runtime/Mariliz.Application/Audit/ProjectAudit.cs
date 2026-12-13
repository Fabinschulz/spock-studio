using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Permissions;
using Mariliz.Application.Ports;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Audit;

// Junta o arquivo de auditoria e o diário das execuções sem copiar nada para um terceiro lugar. Nunca mostra credencial, texto de pedido, título de item nem o texto de uma decisão. Não diz quem: o produto ainda não tem identidade de pessoa.
public sealed class ProjectAuditService(WorkspaceAuthorizer workspace, IClock clock, IRunStore store, IAuditReader? audit = null, IntegrationHub? integrations = null)
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 200;

    public ProjectAuditTrail Read(string projectId, IReadOnlyList<string> categories, int? limit, DateTimeOffset? before)
    {
        if (!workspace.IsAuthorized(projectId)) throw EngineErrors.ProjectNotAuthorized();
        var known = AuditCategories.All.Select(category => category.Id).ToHashSet(StringComparer.Ordinal);
        if (categories.Any(category => !known.Contains(category))) throw new EngineException("AUDIT_CATEGORY_UNKNOWN", "Essa categoria de auditoria não existe.");
        var page = Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);

        var all = new List<AuditEntry>();
        var sources = new List<AuditSource>();
        Collect(AuditSources.Audit, "Arquivo de auditoria", audit is null ? null : () => FromAuditFile(projectId), all, sources);
        Collect(AuditSources.Journal, "Diário das execuções", () => FromJournals(projectId), all, sources);

        var visible = all
            .Where(entry => categories.Count == 0 || categories.Contains(entry.Category))
            .Where(entry => before is null || entry.At < before)
            .OrderByDescending(entry => entry.At)
            .ThenBy(entry => entry.Source, StringComparer.Ordinal)
            .ThenByDescending(entry => entry.AuditLine ?? 0)
            .ThenBy(entry => entry.Id, StringComparer.Ordinal)
            .ToList();

        var entries = visible.Take(page).ToList();
        // Quem tem exatamente o instante da fronteira entra nesta página: um empate não faz uma entrada sumir entre duas páginas.
        if (visible.Count > page) entries.AddRange(visible.Skip(page).TakeWhile(entry => entry.At == entries[^1].At));
        var next = visible.Count > entries.Count ? entries[^1].At : (DateTimeOffset?)null;
        var counts = AuditCategories.All.Select(category => new AuditCategory(category.Id, category.Label, all.Count(entry => entry.Category == category.Id))).ToList();
        return new ProjectAuditTrail(projectId, clock.UtcNow, entries, next, sources, counts);
    }

    private static void Collect(string source, string label, Func<IReadOnlyList<AuditEntry>>? read, List<AuditEntry> all, List<AuditSource> sources)
    {
        if (read is null) return;
        try
        {
            var entries = read();
            all.AddRange(entries);
            sources.Add(new AuditSource(source, label, entries.Count, true));
        }
        catch (Exception ex) when (ex is EngineException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            sources.Add(new AuditSource(source, label, 0, false));
        }
    }

    private IReadOnlyList<AuditEntry> FromAuditFile(string projectId)
    {
        var records = audit!.ReadAll();
        // Os eventos de conexão não carregam o projeto: valem para este projeto as conexões que ele já usou ou usa.
        var connectionIds = records
            .Where(record => ProjectOf(record) == projectId && record.Detail["connectionId"] is JsonValue)
            .Select(record => Text(record.Detail, "connectionId"))
            .Concat(integrations?.Projects.List(projectId).Select(integration => integration.ConnectionId) ?? [])
            .ToHashSet(StringComparer.Ordinal);

        var result = new List<AuditEntry>();
        // O estado de cada vínculo, na ordem do arquivo, para dizer "de fechada para aberta" e não só "aberta".
        var state = new Dictionary<string, (bool Feeds, string Kinds)>(StringComparer.Ordinal);
        // O recurso de cada vínculo: pelo arquivo (vínculo, recorte, desvínculo) ou, para um vínculo de hoje, pelo que ele é agora.
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var integration in integrations?.Projects.List(projectId) ?? []) names[integration.Id] = Clean(integration.Scope.ResourceName);
        foreach (var record in records.Where(record => ProjectOf(record) == projectId && record.Detail["resource"] is JsonValue))
            names[Text(record.Detail, "integrationId")] = Clean(Text(record.Detail, "resource"));

        foreach (var record in records.OrderBy(record => record.Line))
        {
            var inProject = ProjectOf(record) == projectId;
            if (!inProject && !(AuditActions.IsConnection(record.Action) && connectionIds.Contains(Text(record.Detail, "connectionId")))) continue;
            result.AddRange(Describe(record, state, names));
        }
        return result;
    }

    private static string? ProjectOf(AuditRecord record) => record.Detail["projectId"] is JsonValue ? Text(record.Detail, "projectId") : null;

    internal static IEnumerable<AuditEntry> Describe(AuditRecord record, Dictionary<string, (bool Feeds, string Kinds)> state, Dictionary<string, string> names)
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
                state[integrationId] = (feeds, kinds);
                yield return Entry("", AuditCategories.Access, $"Fonte vinculada ao projeto: {resource}", $"Dados lidos: {kinds}. Política de contexto de IA: {Policy(feeds)}.");
                break;
            }
            case AuditActions.IntegrationScopeChanged:
            {
                var kinds = KindsText(d);
                var feeds = Flag(d, "feedsKnowledge");
                var known = state.TryGetValue(integrationId, out var previous);
                state[integrationId] = (feeds, kinds);
                var changedPolicy = !known || previous.Feeds != feeds;
                var changedKinds = !known || previous.Kinds != kinds;
                if (known && changedPolicy)
                    yield return Entry("p", AuditCategories.Context, $"Política de contexto de IA de {resource}: de {Policy(previous.Feeds)} para {Policy(feeds)}",
                        feeds ? "Os itens sincronizados passam a poder virar contexto dos agentes." : "Os itens sincronizados deixam de poder virar contexto dos agentes.");
                if (known && changedKinds)
                    yield return Entry("k", AuditCategories.Access, $"Recorte de {resource} alterado: de {previous.Kinds} para {kinds}",
                        "O que saiu do recorte foi apagado do que já estava sincronizado.");
                if (!known)
                    yield return Entry("", AuditCategories.Access, $"Recorte ou política de {resource} alterados", $"Dados lidos: {kinds}. Política de contexto de IA: {Policy(feeds)}.");
                else if (!changedPolicy && !changedKinds)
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
            case AuditActions.DecisionRecorded:
                yield return Entry("", AuditCategories.Decision, "Decisão gerencial registrada",
                    $"{Count(Count(d, "facts"), "fato do momento", "fatos do momento")} e {Count(Count(d, "runs"), "execução relacionada", "execuções relacionadas")}." + (Flag(d, "redacted") ? " Houve redação de segredo no texto." : ""));
                break;
            case AuditActions.KnowledgeProposed:
                yield return Entry("", AuditCategories.Decision, "Conhecimento proposto como candidato",
                    $"Origem: {Clean(Text(d, "source"))}; {Count(Count(d, "conflicts"), "conflito", "conflitos")}. Um candidato não entra no contexto até uma pessoa aprovar.");
                break;
            case AuditActions.KnowledgeApproved:
                yield return Entry("", AuditCategories.Decision, "Conhecimento aprovado por uma pessoa",
                    "Passa a valer no contexto do projeto." + (Text(d, "supersedes").Length > 0 ? " Substituiu um conhecimento anterior." : "") + (Flag(d, "edited") ? " O texto foi editado na aprovação." : ""));
                break;
            case AuditActions.KnowledgeRejected:
                yield return Entry("", AuditCategories.Decision, "Candidato de conhecimento recusado", "O candidato ficou guardado, fora do contexto.");
                break;
            case AuditActions.KnowledgeInvalidated:
                yield return Entry("", AuditCategories.Decision, "Conhecimento invalidado por uma pessoa", "Saiu do contexto do projeto e continua guardado.");
                break;
            case AuditActions.KnowledgePublished:
                yield return Entry("", AuditCategories.Decision, "Conhecimento gravado no repositório",
                    "Uma pessoa aprovou a gravação de um arquivo em .spock/knowledge. Ele viaja com o clone e continua sujeito à revisão do repositório.");
                break;
            case AuditActions.KnowledgeUnpublished:
                yield return Entry("", AuditCategories.Decision, "Conhecimento retirado do repositório", "O arquivo foi apagado; o registro do conhecimento continua guardado.");
                break;
            case AuditActions.KnowledgeImported:
                yield return Entry("", AuditCategories.Decision, "Conhecimento do repositório trazido como candidato",
                    $"{Count(Count(d, "proposed"), "arquivo virou candidato", "arquivos viraram candidatos")}. Um candidato não entra no contexto até uma pessoa aprovar.");
                break;
            case AuditActions.SharedKnowledgePromoted:
                yield return Entry("", AuditCategories.Decision, "Conhecimento do projeto promovido à biblioteca",
                    "Passou a valer, como referência, nos outros projetos seus da mesma stack que ligaram o consumo.");
                break;
            case AuditActions.SharedKnowledgeDemoted:
                yield return Entry("", AuditCategories.Decision, "Conhecimento da biblioteca despromovido",
                    "Sai do contexto de todos os projetos na próxima atualização do índice e continua guardado.");
                break;
            case AuditActions.SharedKnowledgeConsumption:
                yield return Entry("", AuditCategories.Context, Flag(d, "enabled") ? "Projeto passou a usar a biblioteca compartilhada" : "Projeto deixou de usar a biblioteca compartilhada",
                    Flag(d, "enabled") ? "Conhecimento promovido de outros projetos seus, da mesma stack, entra como referência." : "O conhecimento compartilhado sai do contexto na próxima atualização do índice.");
                break;
            case AuditActions.SharedKnowledgeRead:
                yield return Entry("", AuditCategories.Context, "Conhecimento compartilhado entregue ao contexto",
                    "Um conhecimento promovido de outro projeto seu foi lido por uma busca neste projeto, como referência.");
                break;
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
            case AuditActions.CloudLinked:
                yield return Entry("", AuditCategories.Access, $"Conexão cloud vinculada: {Clean(Text(d, "name"))}",
                    $"{Count(Count(d, "capabilities"), "leitura liberada", "leituras liberadas")}; agentes: {(Flag(d, "agentAccess") ? "liberados" : "fechados")}.");
                break;
            case AuditActions.CloudScopeChanged:
                yield return Entry("", AuditCategories.Access, "Escopo de uma conexão cloud alterado",
                    $"{Count(d["capabilities"] is JsonArray caps ? caps.Count : 0, "leitura liberada", "leituras liberadas")}; agentes: de {(Flag(d, "agentAccessBefore") ? "liberados" : "fechados")} para {(Flag(d, "agentAccess") ? "liberados" : "fechados")}.");
                break;
            case AuditActions.CloudUnlinked:
                yield return Entry("", AuditCategories.Access, "Conexão cloud desvinculada do projeto", "Nenhuma leitura dela vale mais para este projeto.");
                break;
            case AuditActions.CloudRead:
                yield return Entry("", AuditCategories.Read, $"Leitura cloud: {Clean(Text(d, "capability"))}", CloudReadDetail(d));
                break;
            case AuditActions.CloudConnectionCreated:
                yield return Entry("", AuditCategories.Credential, $"Conexão cloud criada: {Clean(Text(d, "name"))}", $"Provedor: {Clean(Text(d, "provider"))}. Nenhuma credencial foi guardada pelo Spock.");
                break;
            case AuditActions.CloudConnectionValidated:
                yield return Entry("", AuditCategories.Credential, $"Conexão cloud validada: {Clean(Text(d, "name"))}", $"Estado: {Clean(Text(d, "status"))}.");
                break;
            case AuditActions.CloudPermissionsChecked:
                yield return Entry("", AuditCategories.Credential, $"Permissões verificadas: {Clean(Text(d, "name"))}",
                    $"{Count(d, "allowed")} liberadas, {Count(d, "denied")} negadas, {Count(d, "failed")} sem resposta.");
                break;
            case AuditActions.CloudConnectionRemoved:
                yield return Entry("", AuditCategories.Credential, $"Conexão cloud removida: {Clean(Text(d, "name"))}", "Só o registro saiu: a credencial nunca esteve com o Spock.");
                break;
            case AuditActions.IacRuntimePinned:
                yield return Entry("", AuditCategories.Change, $"{(Text(d, "engine") == "openTofu" ? "OpenTofu" : "Terraform")} {Clean(Text(d, "version"))} fixado no projeto",
                    (Flag(d, "automatic") ? "Fixado no primeiro uso, para que uma instalação nova não troque a versão. " : "Escolha feita na tela Infraestrutura. ")
                    + (Text(d, "source") == "managed" ? "Binário gerenciado pelo Spock." : "Binário instalado fora do Spock."));
                break;
            case AuditActions.IacValidate:
                yield return Entry("", AuditCategories.Read, "Infraestrutura validada",
                    $"{Count(d, "folders")} pasta(s); {Count(d, "invalid")} inválida(s), {Count(d, "unformatted")} fora do formato. Nada mudou na nuvem nem no projeto.");
                break;
            case AuditActions.IacPlan:
                yield return Entry("", AuditCategories.Read, $"Plano de infraestrutura gerado ({Clean(Text(d, "workspace"))})",
                    $"Criar {Count(d, "create")}, alterar {Count(d, "update")}, substituir {Count(d, "replace")}, destruir {Count(d, "delete")}; " +
                    $"{Count(d, "findings")} achado(s). Nada mudou na nuvem.");
                break;
            case AuditActions.IacDrift:
                yield return Entry("", AuditCategories.Read, $"Drift de infraestrutura verificado ({Clean(Text(d, "workspace"))})",
                    Text(d, "status") == "failed" ? "A verificação falhou. Nada mudou na nuvem nem no state."
                    : $"{Count(d, "changed")} recurso(s) alterado(s) e {Count(d, "deleted")} apagado(s) fora da ferramenta; {Count(d, "unmanaged")} na conta fora do state. " +
                      "Nada mudou na nuvem nem no state.");
                break;
            case AuditActions.IacDriftScheduleChanged:
                yield return Entry("", AuditCategories.Change, Flag(d, "enabled") ? $"Verificação de drift agendada a cada {Count(d, "intervalHours")} h" : "Verificação de drift agendada desligada",
                    $"Pasta {Clean(Text(d, "folder"))}, ambiente {Clean(Text(d, "workspace"))}. Roda enquanto o Spock está aberto e só lê a nuvem.");
                break;
            case AuditActions.IacDriftScheduleFailed:
                yield return Entry("", AuditCategories.Read, "Verificação de drift agendada não rodou", $"Código {Clean(Text(d, "code"))}. Tenta de novo no próximo intervalo.");
                break;
            case AuditActions.IacBootstrapWritten:
                yield return Entry("", AuditCategories.Change, $"Bootstrap do state gravado ({Clean(Text(d, "provider"))})",
                    $"{Count(d, "files")} arquivo(s) em {Clean(Text(d, "folder"))}. O bucket só é criado depois, pelo plano e apply aprovados.");
                break;
            case AuditActions.IacGenerated:
                yield return Entry("", AuditCategories.Change, $"Infraestrutura gerada no modelo ({Clean(Text(d, "provider"))})",
                    $"{Count(d, "files")} arquivo(s) em {Clean(Text(d, "folder"))}. Nada foi criado na nuvem: isso só acontece pelo plano e apply aprovados.");
                break;
            case AuditActions.IacArchitectureDrafted:
                yield return Entry("", AuditCategories.Read, "Desenho de infraestrutura proposto pela IA",
                    $"{Count(d, "attempts")} tentativa(s), {Count(d, "inputTokens")} tokens de entrada e {Count(d, "outputTokens")} de saída. Nada foi gravado.");
                break;
            case AuditActions.IacStateRead:
                yield return Entry("", AuditCategories.Read, "State de infraestrutura consultado",
                    $"Pasta {Clean(Text(d, "folder"))}, ambiente {Clean(Text(d, "workspace"))}: {Count(d, "resources")} recurso(s). Só endereços, nenhum valor.");
                break;
            case AuditActions.IacStateUnlocked:
                yield return Entry("", AuditCategories.Change, "Trava do state liberada (force-unlock)",
                    $"Pasta {Clean(Text(d, "folder"))}, ambiente {Clean(Text(d, "workspace"))}, trava {Clean(Text(d, "lockId"))}, com confirmação da pessoa.");
                break;
            case AuditActions.IacApplyApproved:
                yield return Entry("", AuditCategories.Decision, $"Plano {Clean(Text(d, "planId"))} aprovado para aplicar",
                    $"Ambiente {Clean(Text(d, "workspace"))}; destruição {(Flag(d, "destroyConfirmed") ? "confirmada" : "não havia")}; " +
                    $"riscos {(Flag(d, "risksAccepted") ? "aceitos" : "não havia graves")}.");
                break;
            case AuditActions.IacApply:
                yield return Entry("", AuditCategories.Change, $"Plano {Clean(Text(d, "planId"))} aplicado na nuvem",
                    Flag(d, "verified") ? "Verificado: o plano seguinte não tem mudanças."
                    : Flag(d, "applied") ? $"Aplicado com divergência: {Count(d, "remaining")} mudança(s) ainda pendente(s)."
                    : $"Falhou; {Count(d, "remaining")} mudança(s) ficaram pendentes.");
                break;
            case AuditActions.IacRuntimeUnpinned:
                yield return Entry("", AuditCategories.Change, "Ferramenta de infraestrutura do projeto de volta à escolha automática", "Vale a versão compatível mais nova até o próximo uso.");
                break;
            case AuditActions.IntegrationSyncBookkeepingFailed:
                yield return Entry("", AuditCategories.Read, "O registro do fim de uma sincronização falhou", "Os itens lidos ficaram gravados; o erro ficou no tipo registrado.");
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
            case AuditActions.PipelineProgress:
                yield return Entry("", AuditCategories.Change, PipelineProgressTitle(Text(d, "outcome")), PipelineProgressDetail(d));
                break;
            case AuditActions.QualityReviewed:
                yield return Entry("", AuditCategories.Read, "Alterações revisadas pelo Spock",
                    $"Revisão de {ReviewModeLabel(Text(d, "mode"))}: {Clean(Text(d, "verdict"))}; {Count(Count(d, "files"), "arquivo", "arquivos")} e {Count(Count(d, "findings"), "achado", "achados")}. Só leitura: nada no projeto foi alterado.{SentPackages(d)}");
                break;
            case AuditActions.QualityFindingDecided:
                yield return Entry("", AuditCategories.Decision, "Decisão sobre um achado da revisão",
                    $"{DecisionLabel(Text(d, "decision"))} ({Clean(Text(d, "ruleId"))}). A justificativa fica só neste computador, junto da revisão.");
                break;
            case AuditActions.QualityDeliveryDecided:
                yield return Entry("", AuditCategories.Decision, Text(d, "decision") == "approved" ? "Entrega aprovada pela pessoa" : "Entrega recusada pela pessoa",
                    "Assinatura humana sobre o relatório da revisão; o veredito do motor não muda.");
                break;
            case AuditActions.QualityAssessmentCreated:
            case AuditActions.QualityAssessmentChecked:
                yield return Entry("", AuditCategories.Read, record.Action == AuditActions.QualityAssessmentCreated ? "Avaliação do sistema criada" : "Ambiente da avaliação conferido de novo",
                    $"Ambiente {AssessmentKindLabel(Text(d, "kind"))}, {Count(Count(d, "origins"), "origem permitida", "origens permitidas")}. " +
                    (Text(d, "problem").Length > 0 ? $"A conferência parou em {Clean(Text(d, "problem"))}." : "A aplicação respondeu.") +
                    " Só leitura de cabeçalhos: nada foi enviado nem alterado na aplicação.");
                break;
            case AuditActions.QualityAssessmentCredentialsSet:
                yield return Entry("", AuditCategories.Credential, "Credenciais de teste informadas para uma avaliação",
                    "Ficam só na memória do Spock enquanto a avaliação está aberta: não são gravadas em disco e não podem ser recuperadas depois.");
                break;
            case AuditActions.QualityAssessmentCredentialsDiscarded:
                yield return Entry("", AuditCategories.Credential, "Credenciais de teste descartadas", "A pessoa pediu o descarte antes do fim da avaliação.");
                break;
            case AuditActions.QualityAssessmentCancelled:
                yield return Entry("", AuditCategories.Decision, "Avaliação do sistema cancelada", "As credenciais de teste que estivessem na memória foram descartadas.");
                break;
            case AuditActions.QualityAssessmentPlanSet:
                yield return Entry("", AuditCategories.Decision, "Plano de testes registrado na avaliação",
                    $"{Count(Count(d, "scenarios"), "cenário", "cenários")}, plano {Clean(Text(d, "planHash"))}. O plano não leva senha: a credencial entra só por referência.");
                break;
            case AuditActions.QualityAssessmentSurfaceScanned:
                yield return Entry("", AuditCategories.Read, "Rotas e telas lidas do código para a avaliação",
                    $"{Count(d, "pages")} telas, {Count(d, "endpoints")} endpoints, {Count(d, "unresolved")} não resolvidos, em {Count(Count(d, "filesRead"), "arquivo", "arquivos")}. Só leitura: nada foi executado nem alterado no projeto.");
                break;
            case AuditActions.QualityAssessmentSurfaceObserved:
                yield return Entry("", AuditCategories.Read, "Aplicação aberta lida para o mapa da avaliação",
                    $"{Count(Count(d, "pages"), "página", "páginas")} abertas, {Count(Count(d, "brokenLinks"), "link quebrado", "links quebrados")}. Só leitura: o Spock seguiu links, sem clicar em botão, digitar nem escrever.");
                break;
            case AuditActions.QualityAssessmentPlanApproved:
                yield return Entry("", AuditCategories.Decision, "Plano de testes aprovado pela pessoa",
                    $"Versão {Count(d, "version")}, plano {Clean(Text(d, "planHash"))}, {Count(Count(d, "scenarios"), "cenário", "cenários")}. A versão fica guardada como foi aprovada: um plano alterado depois pede nova aprovação.");
                break;
            case AuditActions.QualityAssessmentRunStarted:
                yield return Entry("", AuditCategories.Change, "Execução de testes no navegador iniciada",
                    $"Plano {Clean(Text(d, "planHash"))}, execução {Clean(Text(d, "runId"))}. O Spock executa só o plano aprovado, nas origens listadas, e barra escrita que o cenário não declarou.");
                break;
            case AuditActions.QualityAssessmentRunFinished:
                yield return Entry("", AuditCategories.Read, "Execução de testes no navegador terminou",
                    $"Estado {Clean(Text(d, "state"))}: {Count(d, "passed")} aprovados, {Count(d, "failed")} reprovados, {Count(d, "blocked")} bloqueados, {Count(d, "inconclusive")} inconclusivos, {Count(d, "notRun")} não executados. As credenciais de teste foram descartadas.");
                break;
            case AuditActions.QualityAssessmentRunPaused:
                yield return Entry("", AuditCategories.Change, "Execução de testes pausada pela pessoa",
                    $"Execução {Clean(Text(d, "runId"))}. O passo que estava rodando termina e o seguinte espera; o tempo parado não conta nos prazos.");
                break;
            case AuditActions.QualityPackageExported:
                yield return Entry("", AuditCategories.Change, "Pacote da avaliação salvo em Downloads",
                    $"{Count(Count(d, "files"), "arquivo", "arquivos")}, {Count(Count(d, "omitted"), "fora do pacote", "fora do pacote")}. O pacote fica só neste computador, até a pessoa mandá-lo a alguém.");
                break;
            case AuditActions.QualityEvidenceCommented:
                yield return Entry("", AuditCategories.Change, "Comentário sobre uma evidência da avaliação", "O texto fica só neste computador e passa pela redação de segredos antes de gravar.");
                break;
            case AuditActions.QualityAssessmentRunResumed:
                yield return Entry("", AuditCategories.Change, "Execução de testes retomada pela pessoa", $"Execução {Clean(Text(d, "runId"))}.");
                break;
            case AuditActions.QualityPublicationConfirmed:
                yield return Entry("", AuditCategories.Decision, "Publicação no Jira confirmada pela pessoa",
                    $"{Count(Count(d, "items"), "item", "itens")} e {Count(Count(d, "images"), "imagem", "imagens")} em {Clean(Text(d, "site"))}, prévia {Clean(Text(d, "previewHash"))}. A confirmação vale só para esta prévia.");
                break;
            case AuditActions.QualityPublicationFinished:
                var published = d["sent"] is JsonArray sent ? sent.OfType<JsonObject>().ToList() : [];
                var keys = string.Join(", ", published.Select(item => Clean(Text(item, "key"))).Where(key => key.Length > 0));
                yield return Entry("", AuditCategories.Change, "Resultado da avaliação publicado no Jira",
                    $"Estado {Clean(Text(d, "state"))} em {Clean(Text(d, "site"))}: {Count(published.Count, "item publicado", "itens publicados")}{(keys.Length > 0 ? " (" + keys + ")" : "")}, {Count(Count(d, "failed"), "não enviado", "não enviados")}.");
                break;
            case AuditActions.QualityAssessmentRemoved:
                yield return Entry("", AuditCategories.Decision, "Avaliação do sistema apagada", "O registro e as evidências dela foram apagados deste computador.");
                break;
            case AuditActions.QualityDataTargetSet:
                yield return Entry("", AuditCategories.Decision, "Banco marcado como de teste para uma avaliação",
                    $"Banco {Clean(Text(d, "connectionId"))}, isolamento {Clean(Text(d, "isolation"))}. A partir daqui o Spock pode inserir linhas neste banco, só pelo plano de dados que a pessoa aprovar.");
                break;
            case AuditActions.QualityDataTargetCleared:
                yield return Entry("", AuditCategories.Decision, "Banco de teste desmarcado na avaliação", "O plano de dados e a credencial de escrita dela foram descartados.");
                break;
            case AuditActions.QualityDataCredentialsSet:
                yield return Entry("", AuditCategories.Credential, "Credencial de escrita do banco de teste informada",
                    "Fica só na memória do Spock, separada da senha de leitura do banco: não é gravada em disco e não pode ser recuperada depois.");
                break;
            case AuditActions.QualityDataCredentialsDiscarded:
                yield return Entry("", AuditCategories.Credential, "Credencial de escrita do banco de teste descartada", "Motivo: " + Clean(Text(d, "reason")) + ".");
                break;
            case AuditActions.QualityDataPlanSet:
                yield return Entry("", AuditCategories.Decision, "Plano de dados de teste registrado",
                    $"{Count(Count(d, "operations"), "operação", "operações")}, plano {Clean(Text(d, "planHash"))}. O plano só insere linhas; nenhum valor de coluna vai para esta trilha.");
                break;
            case AuditActions.QualityDataPrepared:
                yield return Entry("", AuditCategories.Change, "Dados de teste criados no banco de teste",
                    $"{Count(Count(d, "created"), "linha criada", "linhas criadas")} de {Count(d, "planned")} previstas" +
                    (Text(d, "code").Length > 0 ? $"; a preparação parou em {Clean(Text(d, "code"))}" : "") + ". Cada linha ficou no inventário, para a limpeza apagar só elas.");
                break;
            case AuditActions.QualityDataCleaned:
                yield return Entry("", AuditCategories.Change, "Dados de teste apagados do banco de teste",
                    $"{Count(Count(d, "cleaned"), "linha apagada", "linhas apagadas")}, {Count(d, "remaining")} ainda no banco" +
                    (Text(d, "code").Length > 0 ? $" ({Clean(Text(d, "code"))})" : "") + ". Só as linhas do inventário foram tocadas.");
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

    private IReadOnlyList<AuditEntry> FromJournals(string projectId)
    {
        var result = new List<AuditEntry>();
        foreach (var journal in store.ListJournals(projectId))
        {
            var at = journal.FinishedAt ?? journal.StartedAt;
            AuditEntry Entry(string suffix, DateTimeOffset when, string category, string title, string detail) =>
                new($"journal:{journal.RunId}{suffix}", when, category, title, detail, AuditSources.Journal, journal.RunId, null);

            if (journal.Kind is RunKinds.Apply or RunKinds.Revert or RunKinds.Security or RunKinds.Idea or RunKinds.Infrastructure)
            {
                var applied = journal.Ops.Count(op => op.Status == OpStatus.Applied);
                var reverted = journal.Ops.Count(op => op.Status == OpStatus.Reverted);
                if (journal.Kind == RunKinds.Idea && applied > 0)
                    result.Add(Entry("", at, AuditCategories.Change, "Documentos da ideia gravados",
                        $"{Count(applied, "arquivo gravado", "arquivos gravados")} na pasta de arquitetura do projeto depois da aprovação."));
                else if (journal.Kind == RunKinds.Security && applied > 0)
                    result.Add(Entry("", at, AuditCategories.Change, "Correção de segurança aplicada",
                        $"{Count(applied, "arquivo gravado", "arquivos gravados")} depois da aprovação."));
                else if (journal.Kind == RunKinds.Apply && applied > 0)
                    result.Add(Entry("", at, AuditCategories.Change, journal.RolledBack ? "Aplicação do Harness desfeita na hora" : "Harness aplicado ao projeto",
                        $"{Count(applied, "arquivo gravado", "arquivos gravados")}{(journal.RolledBack ? ", e tudo foi desfeito porque a aplicação falhou no meio" : "")}."));
                else if (journal.Kind == RunKinds.Revert && reverted > 0)
                    result.Add(Entry("", at, AuditCategories.Change, "Aplicação do Harness revertida", $"{Count(reverted, "arquivo restaurado", "arquivos restaurados")} ao que era antes."));
            }

            // A aprovação que liga as ações propostas por agentes ao que foi executado: o que um agente fez no projeto.
            var executed = journal.Actions.Where(action => action.Status == JournalAction.Executed).ToList();
            if (journal.ApprovedAt is { } approvedAt && journal.Actions.Count > 0)
            {
                var (title, detail) = Decision(journal, executed.Count);
                result.Add(Entry("a", approvedAt, AuditCategories.Change, title, detail));
            }
            foreach (var (action, index) in executed.Select((action, index) => (action, index)))
                result.Add(Entry($"x{index}", at, AuditCategories.Change, $"Ação de agente executada: {Clean(action.Summary)}", $"Destino: {Clean(action.Target)}."));

            if (journal.ModelUsage is { } usage && usage.Calls > 0)
                result.Add(Entry("m", at, AuditCategories.Model, "Uso de modelo de IA",
                    $"{Count(usage.Calls, "chamada", "chamadas")} ao provedor, {usage.InputTokens + usage.OutputTokens} tokens ({usage.InputTokens} de entrada, {usage.OutputTokens} de saída)."));
        }
        return result;
    }

    // A decisão da pessoa sobre as ações propostas: recusar tudo também passa pela aprovação aberta, e não pode virar "aprovadas".
    // Uma aprovação dispensada por regra diz qual foi, para não passar por clique da pessoa.
    private static (string Title, string Detail) Decision(RunJournal journal, int executed)
    {
        var total = journal.Actions.Count;
        var approved = journal.ApprovedActions
            ?? journal.Actions.Count(action => action.Status is JournalAction.Approved or JournalAction.Executed or JournalAction.Conflict or JournalAction.Failed);
        if (approved == 0)
            return ("Ações propostas por agentes recusadas", $"Nenhuma das {Count(total, "ação proposta", "ações propostas")} foi aprovada; nada foi executado.");

        var counted = approved == total ? Count(total, "ação aprovada", "ações aprovadas") : $"{approved} de {total} ações aprovadas";
        var rules = journal.Actions.Where(action => action.ApprovedBy == ApprovalOrigins.Rule && action.RuleId is not null)
            .Select(action => Clean(action.RuleId!)).Distinct(StringComparer.Ordinal).ToList();
        return rules.Count == 0
            ? ("Ações propostas por agentes aprovadas", $"{counted}; {Count(executed, "executada", "executadas")}.")
            : ("Ações propostas por agentes aprovadas pela regra \"sempre permitir\"",
                $"{counted} pela regra {string.Join(", ", rules)}, sem esperar a pessoa; {Count(executed, "executada", "executadas")}.");
    }

    private static string RuleLabel(string kind, string scope) =>
        kind == ActionGovernance.FileWrite && scope == PermissionPolicy.DecisionRecordScope
            ? "registros de decisão de arquitetura"
            : $"{Clean(kind)} ({Clean(scope)})";

    private const int ShownPaths = 8;

    private static string IdeReadTitle(string tool) => tool switch
    {
        "search_project" or "spock_search_project" => "Trechos do índice entregues à IDE",
        "project_briefing" or "spock_project_briefing" => "Resumo do projeto entregue à IDE",
        "decisions" or "spock_decisions" => "Decisões registradas entregues à IDE",
        _ => $"Contexto entregue à IDE: {Clean(tool)}"
    };

    // A IDE diz o próprio nome no início da conversa MCP; a trilha repete o que ela disse, sem conferir.
    // O texto do prompt nunca é gravado; só o que motivou o aviso.
    private static string PromptSignalsDetail(JsonObject d)
    {
        var signals = d["signals"] is JsonArray list ? list.OfType<JsonValue>().Select(item => item.TryGetValue<string>(out var s) ? s : "").ToList() : [];
        var what = signals.Select(signal => signal switch
        {
            "version_changed" => "o contexto mudou desde o começo da sessão",
            "hint:management" => "sugestão de ferramenta para gestão",
            "hint:architecture" => "sugestão de ferramenta para arquitetura",
            "hint:infrastructure" => "sugestão de ferramenta para infraestrutura",
            _ when signal.StartsWith("stale:", StringComparison.Ordinal) => "fonte desatualizada",
            _ => ""
        }).Where(text => text.Length > 0).Distinct().ToList();
        var version = Clean(Text(d, "contextVersion"));
        return what.Count == 0 ? $"Versão {version}." : $"Versão {version}: {string.Join("; ", what)}.";
    }

    // Só os códigos do que motivou o lembrete; o texto do lembrete e as alterações nunca são gravados.
    private static string StopSignalsDetail(JsonObject d)
    {
        var signals = d["signals"] is JsonArray list ? list.OfType<JsonValue>().Select(item => item.TryGetValue<string>(out var s) ? s : "").ToList() : [];
        var what = signals.Select(signal => signal switch
        {
            "review-missing" => "havia alteração sem revisão",
            "review-stale" => "a pasta mudou depois da última revisão",
            "blocking-findings" => "a revisão atual tem achado bloqueante em aberto",
            "version-check" => "arquivo de versão alterado",
            "knowledge-propose" => "alteração grande, convite para propor conhecimento",
            _ => ""
        }).Where(text => text.Length > 0).Distinct().ToList();
        return what.Count == 0 ? "O agente foi reaberto uma vez." : $"O agente foi reaberto uma vez: {string.Join("; ", what)}.";
    }

    // O texto do pedido nunca é gravado: só o modo, o que foi usado e como terminou.
    private static string IdeIndexDetail(JsonObject d)
    {
        var documents = $"{Count(Count(d, "documents"), "documento", "documentos")} no índice";
        switch (Text(d, "outcome"))
        {
            case Engineering.KnowledgeRefreshOutcomes.UpToDate:
                return $"Nada mudou desde a última conferência: {documents}.";
            case Engineering.KnowledgeRefreshOutcomes.Updated:
                return $"{Count(Count(d, "updated"), "fonte regravada", "fontes regravadas")} e {Count(Count(d, "removed"), "retirada", "retiradas")}: {documents}.";
            case Engineering.KnowledgeRefreshOutcomes.Partial:
                return $"Atualizado em parte: {Count(Count(d, "pending"), "fonte ficou", "fontes ficaram")} por indexar; {documents}.";
            default:
                var code = Clean(Text(d, "errorCode"));
                return $"A atualização falhou{(code.Length > 0 ? $" ({code})" : "")}: a busca respondeu com o índice que já existia.";
        }
    }

    private static string PipelineProgressTitle(string? outcome) => outcome switch
    {
        "opened" => "Tarefa do ciclo aberta",
        "opened_from_plan" => "Tarefa do ciclo aberta a partir do plano aprovado",
        "linked_to_plan" => "Tarefa do ciclo ligada ao plano aprovado",
        "reopened_request" => "Pedido ligado a uma tarefa do ciclo que já existia",
        "registered" => "Artefato registrado na tarefa do ciclo",
        "advanced" => "Passo do ciclo concluído",
        "handoff" => "Tarefa levada ao agente",
        _ => "Progresso da tarefa do ciclo"
    };

    private static string PipelineProgressDetail(JsonObject d)
    {
        var step = Clean(Text(d, "step"));
        var kind = Clean(Text(d, "kind"));
        var basis = Text(d, "basis") is { Length: > 0 } b ? (b == "observed" ? "observado pelo Spock" : "declarado") : "";
        var parts = new List<string> { $"Tarefa {Clean(Text(d, "traceId"))}" };
        if (step.Length > 0) parts.Add($"passo {step}");
        if (kind.Length > 0) parts.Add($"artefato {kind}");
        if (basis.Length > 0) parts.Add(basis);
        parts.Add($"por {Clean(Text(d, "actor"))}");
        return string.Join("; ", parts) + ". Só o tipo e o hash do artefato ficam registrados, nunca o conteúdo.";
    }

    private static string IdeBootDetail(JsonObject d)
    {
        var capabilities = d["capabilities"] is JsonArray list
            ? list.OfType<JsonValue>().Select(item => item.TryGetValue<string>(out var id) ? Clean(id) : "").Where(id => id.Length > 0).ToList()
            : [];
        var outcome = Text(d, "outcome");
        var used = capabilities.Count == 0 ? "nenhuma capacidade usada" : $"{Count(capabilities.Count, "capacidade usada", "capacidades usadas")}: {string.Join(", ", capabilities.Take(ShownPaths))}";
        var client = Clean(Text(d, "client"));
        return $"{BootLabel(Text(d, "mode"))}: {Clean(Text(d, "state"))}{(outcome.Length > 0 ? $", resultado {Clean(outcome)}" : "")}; {used}. Só leitura, e o texto do pedido não é registrado." +
               (client.Length > 0 ? $" Cliente MCP informado: {client}." : "");
    }

    // Só o código da recusa e quem a causou: nunca o caminho, o texto nem os argumentos do pedido.
    private static string IdeDeniedDetail(JsonObject d)
    {
        var what = Text(d, "tool") is { Length: > 0 } tool ? $"ferramenta {Clean(tool)}" : Text(d, "hook") is { Length: > 0 } hook ? $"hook de {(hook == "prompt" ? "prompt" : "sessão")}" : "pedido";
        var asker = Clean(Text(d, "client"));
        return $"Recusa {Clean(Text(d, "code"))} em {what}." + (asker.Length > 0 ? $" Cliente MCP informado: {asker}." : "");
    }

    private static string IdeReadDetail(JsonObject d)
    {
        var tool = Text(d, "tool");
        // Chamada registrada pelo servidor: sem itens nem arquivos, só se foi atendida.
        if (Text(d, "outcome") is { Length: > 0 } outcome)
        {
            var served = outcome == "ok" ? "Consulta atendida." : $"Consulta recusada ({Clean(Text(d, "errorCode"))}).";
            var asker = Clean(Text(d, "client"));
            return asker.Length > 0 ? $"{served} Cliente MCP informado: {asker}." : served;
        }
        var paths = d["paths"] is JsonArray list ? list.OfType<JsonValue>().Select(item => item.TryGetValue<string>(out var path) ? Clean(path) : "").Where(path => path.Length > 0).ToList() : [];
        var files = Count(d, "files");
        var what = tool switch
        {
            "search_project" or "spock_search_project" when paths.Count > 0 =>
                $"{Count(Count(d, "items"), "trecho", "trechos")} de {Count(files, "arquivo ou decisão", "arquivos ou decisões")}: {string.Join(", ", paths.Take(ShownPaths))}{(files > ShownPaths ? $" e mais {files - ShownPaths}" : "")}.",
            "decisions" or "spock_decisions" => $"{Count(Count(d, "items"), "decisão", "decisões")}.",
            "project_briefing" or "spock_project_briefing" => "Tecnologias, comandos, estado do Harness e decisões recentes.",
            _ => $"{Count(Count(d, "items"), "item", "itens")}."
        };
        var client = Clean(Text(d, "client"));
        return client.Length > 0 ? $"{what} Cliente MCP informado: {client}." : what;
    }

    private static string Policy(bool feeds) => feeds ? "aberta" : "fechada";

    private static string KindsText(JsonObject d) =>
        d["dataKinds"] is JsonArray kinds && kinds.Count > 0
            ? string.Join(", ", kinds.OfType<JsonValue>().Select(kind => kind.TryGetValue<string>(out var text) ? KindLabel(text) : "?"))
            : "nenhum";

    private static string KindLabel(string kind) => kind switch { DataKinds.Issues => "issues", DataKinds.PullRequests => "pull requests", _ => Clean(kind) };

    private static string SyncStatus(string status) => status switch
    {
        "succeeded" or "Succeeded" => "Concluída",
        "partial" or "Partial" => "Parcial",
        "failed" or "Failed" => "Falhou",
        _ => "Terminou"
    };

    private static string CloudReadDetail(JsonObject d)
    {
        var who = Text(d, "caller") == "agent" ? $"agente{(Text(d, "client") is { Length: > 0 } client ? $" ({Clean(client)})" : "")}" : "pessoa";
        var where = Text(d, "region") is { Length: > 0 } region ? $", região {Clean(region)}" : "";
        var outcome = Text(d, "outcome") is "ok" or "" ? Count(Count(d, "rows"), "item lido", "itens lidos") + (Flag(d, "truncated") ? " (havia mais)" : "") : $"recusada: {Clean(Text(d, "outcome"))}";
        return $"{Clean(Text(d, "provider"))}{where}, pedida por {who}; {outcome}.";
    }

    // A consulta de vulnerabilidades é a única revisão que envia algo para fora, e só a pedido: a trilha diz quantos pacotes foram.
    private static string SentPackages(JsonObject d) =>
        Count(d, "packagesSent") is > 0 and var sent ? $" A pedido, {sent} pacote(s) com versão foram enviados a uma base pública de vulnerabilidades (sem caminho nem código)." : "";

    private static string ReviewModeLabel(string mode) => mode switch
    {
        "branch" => "branch",
        "commit" => "commit",
        _ => "alterações locais"
    };

    private static string DecisionLabel(string decision) => decision switch
    {
        "dismissed_false_positive" => "Descartado como falso positivo",
        "accepted_risk" => "Risco aceito",
        "fix_requested" => "Correção pedida",
        _ => "Confirmado"
    };

    private static string BootLabel(string mode) => mode switch
    {
        "project" => "Project Boot",
        "recovery" => "Boot de recuperação",
        "work" => "Work Boot",
        "autonomous" => "Boot autônomo",
        _ => "Boot de pedido"
    };

    private static string Count(int value, string one, string many) => $"{value} {(value == 1 ? one : many)}";

    private static string ItemText(JsonObject d) =>
        $"{(Text(d, "kind") == DataKinds.PullRequests ? "pull request" : "issue")} {Clean(Text(d, "externalId"))}";

    // A trilha mostra campo ausente como zero ou vazio: o registro é antigo ou de uma versão que não gravava o campo.
    private static int Count(JsonObject d, string name) => JsonRead.Int(d, name) ?? 0;

    private static bool Flag(JsonObject d, string name) => JsonRead.Flag(d, name);

    private static string AssessmentKindLabel(string kind) => kind switch
    {
        "local" => "local",
        "development" => "de desenvolvimento",
        "staging" => "de homologação",
        _ => "de outro tipo"
    };

    private static string Text(JsonObject d, string name) => JsonRead.Text(d, name) ?? "";

    // Só valores de vocabulário fixo entram no texto; o resto vira um rótulo genérico.
    private static string PullRequestWriteTitle(JsonObject d, string? source)
    {
        var action = Text(d, "action") switch
        {
            "create" => "criar o pull request",
            "update" => "atualizar o pull request",
            "comment" => "comentar no pull request",
            "approve" => "aprovar o pull request no provedor",
            "request_changes" => "pedir alterações no pull request",
            "merge" => "mesclar o pull request",
            _ => "operar o pull request"
        };
        var outcome = Text(d, "outcome") switch
        {
            "prepared" => "Preparada a ação de ",
            "sending" => "Enviando a ação de ",
            "done" => "Feita a ação de ",
            "failed" => "Falhou a ação de ",
            "refused" => "Recusada a ação de ",
            _ => "Ação de "
        };
        var number = Text(d, "number");
        var target = number.Length > 0 ? $" {number}" : "";
        return $"{outcome}{action}{target} em {source ?? "uma fonte vinculada"}";
    }

    private static string Clean(string text)
    {
        var flat = string.Join(' ', new string(text.Select(ch => char.IsControl(ch) ? ' ' : ch).ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return flat.Length > 160 ? flat[..160].TrimEnd() + "…" : flat;
    }
}
