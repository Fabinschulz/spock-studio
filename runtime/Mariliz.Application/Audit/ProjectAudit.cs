using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Permissions;
using Mariliz.Application.Ports;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Audit;

// Junta o arquivo de auditoria e o diário das execuções sem copiar nada para um terceiro lugar. Nunca mostra credencial, texto de pedido, título de item nem o texto de uma decisão. Não diz quem: o produto ainda não tem identidade de pessoa.
public sealed partial class ProjectAuditService(WorkspaceAuthorizer workspace, IClock clock, IRunStore store, IAuditReader? audit = null, IntegrationHub? integrations = null)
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
        var state = new Dictionary<string, (bool Feeds, string Kinds, bool Tracks)>(StringComparer.Ordinal);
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

    internal static IEnumerable<AuditEntry> Describe(AuditRecord record, Dictionary<string, (bool Feeds, string Kinds, bool Tracks)> state, Dictionary<string, string> names) =>
        DomainOf(record.Action) switch
        {
            "integration" or "connection" or "channel" => DescribeIntegrations(record, state, names),
            "decision" or "knowledge" => DescribeKnowledge(record, state, names),
            "ide" => DescribeIde(record, state, names),
            "cloud" => DescribeCloud(record, state, names),
            "iac" => DescribeIac(record, state, names),
            "quality" => DescribeQuality(record, state, names),
            _ => DescribeWorkflow(record, state, names)
        };

    // O prefixo do nome da ação (integration.linked, iac.apply...) diz a que assunto ela pertence.
    private static string DomainOf(string action)
    {
        var dot = action.IndexOf('.');
        return dot < 0 ? action : action[..dot];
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
        "tracker_updated" => "Card do provedor atualizado ao iniciar a análise",
        "tracker_failed" => "Não foi possível atualizar o card do provedor ao iniciar a análise",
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
            "search_project" or "spock_search_project" when Count(d, "items") == 0 => "Busca sem resultado: nenhum trecho entregue.",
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

    private static string ConversationTitle(string state, bool limited) => state switch
    {
        "answered" when limited => "Conversa respondida pela IA no limite de leituras",
        "answered" => "Conversa respondida pela IA",
        "model_unavailable" => "Conversa sem modelo configurado: respondeu o Boot",
        "cancelled" => "Conversa parada pela pessoa antes da resposta",
        _ => "Conversa: o modelo não respondeu"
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
