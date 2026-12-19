using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Management;

// Só lê o que já foi sincronizado: não chama provedor, não grava nada e não usa modelo de linguagem.
/// <param name="includeSource">Quem consome decide quais fontes entram. A IDE passa um filtro pela política (<see cref="IdeLevel.None"/>
/// fica de fora); a tela da pessoa não filtra.</param>
/// <param name="reviews">Leitura das revisões da Qualidade, só para a regra de entrega com pendência. Sem ela a regra não é avaliada.</param>
/// <param name="revealItems">De quais fontes a chave e o título do item podem sair. A IDE só os recebe nos níveis que a política libera
/// (<see cref="IdeLevel.Items"/> em diante); nulo é a tela da pessoa, que vê tudo.</param>
public sealed class ManagementService(WorkspaceAuthorizer workspace, IntegrationHub hub, IClock clock, IRiskHistoryStore? riskHistory = null,
    Func<ProjectIntegration, bool>? includeSource = null, IReviewReader? reviews = null, Func<ProjectIntegration, bool>? revealItems = null)
{
    public const int DefaultWeeks = 8;
    public const int MinWeeks = 2;
    public const int MaxWeeks = 26;

    // Ficam na resposta para a interface dizer que faltam.
    public static readonly IReadOnlyList<NotCalculated> NotCalculatedYet =
    [
        new("scopeChange", "Mudança de escopo", "Precisa comparar o escopo do marco no começo e agora, e o histórico do escopo ainda não é guardado."),
        new("predictability", "Previsibilidade", "Precisa do que foi planejado por período, que ainda não é sincronizado.")
    ];

    public Portfolio Portfolio()
    {
        var now = clock.UtcNow;
        var projects = workspace.Projects().Select(project => ProjectRow(project, now)).ToList();
        // Quem pede atenção vem primeiro. Sem ferramenta não é atenção, é falta de dado: fica depois dos que têm dado.
        var ordered = projects
            .OrderByDescending(p => p.Signals.Count(signal => signal.Id != PortfolioSignals.NoSources))
            .ThenBy(p => p.Sources == 0)
            .ThenBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new Portfolio(now, DefaultWeeks, ordered);
    }

    public ProjectMetrics Metrics(string projectId, int? weeks)
    {
        var period = weeks ?? DefaultWeeks;
        if (period is < MinWeeks or > MaxWeeks)
            throw new ParamException($"'weeks' precisa estar entre {MinWeeks} e {MaxWeeks}.");

        var now = clock.UtcNow;
        var sources = Sources(projectId);
        var metricSources = sources.Select(source => new MetricSource(
            source.Integration.Id,
            source.Integration.Provider,
            source.Integration.Scope.ResourceName,
            PortfolioSignals.LastFinished(source.Data)?.Status,
            source.Data.LastCompleteAt,
            PortfolioSignals.LastFinished(source.Data)?.Status == SyncStatus.Succeeded)).ToList();

        var kinds = ItemsByKind(sources)
            .Select(group => FlowCalculator.Compute(group.Key, group.Value, now, period))
            .ToList();

        return new ProjectMetrics(projectId, now, period, now.AddDays(-7 * period), now,
            Complete(sources), metricSources, kinds, NotCalculatedYet);
    }

    public ProjectForecast Forecast(string projectId)
    {
        var now = clock.UtcNow;
        var sources = Sources(projectId);
        var complete = Complete(sources);
        var kinds = ItemsByKind(sources).Select(group => ForecastCalculator.Compute(group.Key, group.Value, now, complete)).ToList();
        return new ProjectForecast(projectId, now, ForecastCalculator.Method, complete, ForecastCalculator.Assumptions,
            ForecastCalculator.Limitations, kinds);
    }

    public ProjectMilestones Milestones(string projectId)
    {
        var now = clock.UtcNow;
        var sources = Sources(projectId);
        var complete = Complete(sources);
        var byKind = ItemsByKind(sources)
            .Select(group => (Kind: group.Key, Result: MilestoneCalculator.Compute(group.Key, group.Value, now, complete)))
            .ToList();

        var ordered = byKind.SelectMany(entry => entry.Result.Milestones)
            .OrderBy(milestone => milestone.Open == 0)
            .ThenBy(milestone => milestone.DueDate is null)
            .ThenBy(milestone => milestone.DueDate)
            .ThenBy(milestone => milestone.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(milestone => milestone.Kind, StringComparer.Ordinal)
            .ToList();
        return new ProjectMilestones(projectId, now, complete, ordered.Take(MilestoneCalculator.MaxMilestones).ToList(),
            Math.Max(0, ordered.Count - MilestoneCalculator.MaxMilestones), byKind.Select(entry => entry.Result.Unassigned).ToList(),
            MilestoneCalculator.Assumptions, MilestoneCalculator.Limitations);
    }

    /// <summary>
    /// As tarefas abertas que o Spock já sincronizou, para a pessoa escolher em qual trabalhar. Só issues e itens de trabalho: pull
    /// request não é tarefa a começar. Lê o que está guardado, sem chamar o provedor. <paramref name="limit"/> pede mais que as
    /// <see cref="ProjectOpenItems.MaxItems"/> mais recentes, até <see cref="ProjectOpenItems.MaxRequested"/>.
    /// </summary>
    // mine: só as tarefas em nome da pessoa. Sem fonte que diga quem ela é, a lista vem inteira e diz por quê: filtrar no escuro
    // daria uma lista vazia que parece verdade.
    public ProjectOpenItems OpenItems(string projectId, int? limit = null, bool mine = false)
    {
        var take = Math.Clamp(limit ?? ProjectOpenItems.MaxItems, 1, ProjectOpenItems.MaxRequested);
        var sources = Sources(projectId);
        // Chave e título só saem de fonte que o consumidor pode ver; a tela da pessoa vê todas.
        var visible = sources.Where(source => revealItems is null || revealItems(source.Integration)).ToList();
        var open = visible
            .SelectMany(source => source.Data.Items.Values.Select(stored => (source.Integration, Item: stored.Item)))
            .Where(entry => entry.Item.Kind == DataKinds.Issues && DeliveryRules.IsOpen(entry.Item))
            .OrderByDescending(entry => entry.Item.UpdatedAt)
            .ThenBy(entry => entry.Item.ExternalId, StringComparer.Ordinal)
            .ToList();

        var viewers = Viewers(visible.Select(source => source.Integration));
        var limitations = new List<string>();
        var filtered = mine && viewers.Count > 0;
        if (filtered) open = [.. open.Where(entry => entry.Item.Assignees.Any(name => viewers.Contains(name, StringComparer.Ordinal)))];
        else if (mine) limitations.Add("A fonte não diz quem é você: aparecem todas as tarefas abertas, não só as suas.");
        var complete = Complete(sources);
        if (sources.Count > 0 && !complete) limitations.Add("A última sincronização de alguma fonte não terminou: a lista pode estar desatualizada.");
        if (open.Count > take) limitations.Add($"Só as {take} mais recentes de {open.Count} aparecem.");

        var pullRequests = visible
            .Where(source => source.Integration.Scope.DataKinds.Contains(DataKinds.PullRequests))
            .SelectMany(source => source.Data.Items.Values.Select(stored => (source.Integration, Item: stored.Item)))
            .Where(entry => entry.Item.Kind == DataKinds.PullRequests)
            .ToList();
        var items = open.Take(take).Select(entry => OpenItem(entry.Integration, entry.Item, pullRequests)).ToList();
        return new ProjectOpenItems(projectId, clock.UtcNow, complete, open.Count, items, limitations, viewers, filtered);
    }

    private static OpenWorkItem OpenItem(ProjectIntegration integration, WorkItem item, IReadOnlyList<(ProjectIntegration Integration, WorkItem Item)> pullRequests)
    {
        var detail = item.Detail;
        return new OpenWorkItem(integration.Provider, item.ExternalId, item.Title, item.Type, item.Status, item.StatusCategory, item.Priority, item.Url, item.UpdatedAt, item.Assignees,
            item.Description, detail?.AcceptanceCriteriaField?.Text, item.Parent, item.Labels, detail?.Components ?? [], detail?.Subtasks?.Select(subtask => subtask.Key).ToList() ?? [],
            item.BlockedBy, detail?.Links?.Select(link => new OpenItemLink(link.Type, link.Direction, link.Relation, link.Key, link.Title, link.Status)).ToList() ?? [],
            PullRequestOf(item.ExternalId, pullRequests));
    }

    // Só chave no formato do Jira é procurada: o número solto de uma issue do GitHub aparece em qualquer título.
    private static OpenItemPullRequest? PullRequestOf(string key, IReadOnlyList<(ProjectIntegration Integration, WorkItem Item)> pullRequests)
    {
        if (pullRequests.Count == 0 || !TaskDeliveryMatcher.IsKey(key)) return null;
        var pattern = TaskDeliveryMatcher.KeyPattern(key);
        var found = pullRequests
            .Where(entry => TaskDeliveryMatcher.MatchedByKey(entry.Item, pattern))
            .OrderByDescending(entry => entry.Item.UpdatedAt)
            .ThenBy(entry => entry.Item.ExternalId, StringComparer.Ordinal)
            .FirstOrDefault();
        return found.Item is null ? null : new OpenItemPullRequest(found.Integration.Provider, found.Item.ExternalId, found.Item.Title, TaskDeliveryMatcher.State(found.Item), found.Item.Url);
    }

    // A conta de um login Atlassian (OAuth) não é o nome que aparece como responsável: sem identidade confiável, a lista não afirma "só minhas".
    private IReadOnlyList<string> Viewers(IEnumerable<ProjectIntegration> integrations)
    {
        var wanted = integrations.Select(integration => integration.ConnectionId).ToHashSet(StringComparer.Ordinal);
        return hub.Connections.List()
            .Where(connection => wanted.Contains(connection.Id) && connection.CredentialSource != CredentialSources.OAuth && connection.Account.Length > 0)
            .Select(connection => connection.Account)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// O pull request que o agente abriu para a tarefa: o que tem a branch combinada como cabeça ou a chave da tarefa na branch ou no
    /// título. Lê o que a sincronização guardou, sem chamar o provedor: o pull request só aparece depois da próxima sincronização.
    /// </summary>
    public ProjectTaskDelivery TaskDelivery(string projectId, string? key, string? branch)
    {
        if (key is null && branch is null) throw new ParamException("Informe 'key' ou 'branch' da tarefa.");
        if (key is not null && !TaskDeliveryMatcher.IsKey(key)) throw new ParamException("'key' não tem o formato de uma chave de tarefa (APP-123).");
        if (branch is not null && !TaskDeliveryMatcher.IsBranch(branch)) throw new ParamException("'branch' não tem o formato de um nome de branch.");

        var sources = Sources(projectId)
            .Where(source => revealItems is null || revealItems(source.Integration))
            .Where(source => source.Integration.Scope.DataKinds.Contains(DataKinds.PullRequests))
            .ToList();

        var found = sources
            .SelectMany(source => source.Data.Items.Values.Select(stored => (source.Integration, Item: stored.Item)))
            .Where(entry => entry.Item.Kind == DataKinds.PullRequests)
            .Select(entry => (entry.Integration, entry.Item, By: TaskDeliveryMatcher.MatchedBy(entry.Item, branch, key)))
            .Where(entry => entry.By is not null)
            .OrderBy(entry => entry.By == TaskDeliveryMatcher.ByBranch ? 0 : 1)
            .ThenByDescending(entry => entry.Item.UpdatedAt)
            .ThenBy(entry => entry.Item.ExternalId, StringComparer.Ordinal)
            .ToList();

        var limitations = new List<string>();
        var complete = Complete(sources);
        if (sources.Count == 0) limitations.Add("Nenhuma fonte com pull requests está ligada a este projeto.");
        else if (!complete) limitations.Add("A última sincronização de alguma fonte não terminou: o pull request pode existir e ainda não ter chegado.");
        if (sources.Count > 0 && found.Count == 0)
            limitations.Add($"A branch só é lida nos {SyncService.MaxPullRequestDetails} pull requests abertos atualizados mais recentemente; os outros só são achados pela chave no título.");
        if (found.Count > ProjectTaskDelivery.MaxPullRequests) limitations.Add($"Só os {ProjectTaskDelivery.MaxPullRequests} mais prováveis de {found.Count} aparecem.");

        var shown = found.Take(ProjectTaskDelivery.MaxPullRequests).ToList();
        var (projectReviews, decisions) = shown.Any(entry => entry.Item.PullRequest is not null) ? ReadReviews(projectId) : NoReviews;
        var pullRequests = shown.Select(entry => new TaskPullRequest(
            entry.Integration.Provider, entry.Item.ExternalId, entry.Item.Title, TaskDeliveryMatcher.State(entry.Item), entry.Item.Url,
            entry.Item.PullRequest?.HeadBranch, entry.Item.PullRequest?.BaseBranch, entry.Item.UpdatedAt, entry.By!,
            entry.Item.PullRequest?.MergeableState, entry.Item.PullRequest?.ChangedFiles,
            TaskDeliveryMatcher.ChecksOf(entry.Item.PullRequest), TaskDeliveryMatcher.ReviewsOf(entry.Item.PullRequest),
            entry.Item.PullRequest?.HeadSha, TaskDeliveryMatcher.ReviewOf(entry.Item.PullRequest?.HeadSha, projectReviews, decisions))).ToList();
        return new ProjectTaskDelivery(projectId, clock.UtcNow, complete, sources.Count > 0, pullRequests, limitations);
    }

    // A entrega não depende da Qualidade: se a leitura das revisões falhar, o pull request aparece, só sem revisão casada.
    private static readonly (IReadOnlyList<ReviewRecord> Reviews, DecisionLog Decisions) NoReviews = ([], DecisionLog.Empty);

    private (IReadOnlyList<ReviewRecord> Reviews, DecisionLog Decisions) ReadReviews(string projectId)
    {
        if (reviews is null) return NoReviews;
        try
        {
            return (reviews.List(projectId), reviews.LoadDecisions(projectId));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return NoReviews;
        }
    }

    public ProjectRisks Risks(string projectId)
    {
        var now = clock.UtcNow;
        var sources = Sources(projectId);
        var byKind = ItemsByKind(sources);
        return new ProjectRisks(projectId, now, Complete(sources), byKind.Count > 0, EvaluateRisks(projectId, sources, byKind, now),
            reviews is null ? RiskRules.WithoutQuality : RiskRules.All);
    }

    private List<ProjectRisk> EvaluateRisks(string projectId, IReadOnlyList<(ProjectIntegration Integration, SyncedData Data, ConnectionStatus Connection)> sources,
        IReadOnlyList<KeyValuePair<string, List<WorkItem>>> byKind, DateTimeOffset now)
    {
        var delivery = reviews is null || sources.Count == 0 ? null : DeliveryPendingRule.Evaluate(reviews.List(projectId), reviews.LoadDecisions(projectId),
            sources.Select(source => source.Integration.Id).ToHashSet(StringComparer.Ordinal),
            integrationId => revealItems is null || sources.Any(source => source.Integration.Id == integrationId && revealItems(source.Integration)),
            RiskRules.MaxItems);
        return RiskRules.Evaluate(byKind, now, delivery);
    }

    // Só registra com todas as fontes completas: uma leitura parcial faria um risco parecer resolvido quando só faltou chegar.
    public bool CaptureRisks(string projectId)
    {
        if (riskHistory is null) return false;
        var sources = Sources(projectId);
        if (!Complete(sources)) return false;
        var byKind = ItemsByKind(sources);
        if (byKind.Count == 0) return false;

        var now = clock.UtcNow;
        var current = RiskHistoryBuilder.Entries(EvaluateRisks(projectId, sources, byKind, now));
        lock (riskHistory)
        {
            var existing = riskHistory.Load(projectId);
            var changed = existing.Count == 0 || !RiskHistoryBuilder.Same(existing[^1].Risks, current);
            riskHistory.Save(projectId, RiskHistoryBuilder.Append(existing, current, now));
            return changed;
        }
    }

    public ProjectRiskHistory RiskHistory(string projectId)
    {
        if (!workspace.IsAuthorized(projectId)) throw EngineErrors.ProjectNotAuthorized();
        return RiskHistoryBuilder.Build(projectId, clock.UtcNow, riskHistory?.Load(projectId) ?? []);
    }

    private static bool Complete(IReadOnlyCollection<(ProjectIntegration Integration, SyncedData Data, ConnectionStatus Connection)> sources) =>
        sources.Count > 0 && sources.All(source => PortfolioSignals.LastFinished(source.Data)?.Status == SyncStatus.Succeeded);

    private PortfolioProject ProjectRow(AuthorizedProject project, DateTimeOffset now)
    {
        var sources = Sources(project.ProjectId);
        var from = now.AddDays(-7 * DefaultWeeks);
        var kinds = ItemsByKind(sources)
            .Select(group => new KindSnapshot(
                group.Key,
                group.Value.Count,
                group.Value.Count(DeliveryRules.IsOpen),
                group.Value.Count(DeliveryRules.IsInProgress),
                group.Value.Count(item => DeliveryRules.IsDelivered(item) && item.ClosedAt >= from && item.ClosedAt < now),
                group.Value.Any(item => item.DueDate is not null) ? group.Value.Count(item => DeliveryRules.IsOverdue(item, now)) : null))
            .ToList();

        var readAt = sources.Select(source => source.Data.AsOf).Where(at => at is not null).Order().FirstOrDefault();

        return new PortfolioProject(project.ProjectId, project.DisplayName, project.DisplayPath, sources.Count, kinds, readAt,
            PortfolioSignals.For(sources, kinds, readAt, now));
    }

    private List<(ProjectIntegration Integration, SyncedData Data, ConnectionStatus Connection)> Sources(string projectId)
    {
        var connections = hub.Connections.List().ToDictionary(c => c.Id, c => c.Status, StringComparer.Ordinal);
        return hub.Projects.List(projectId)
            .Where(integration => includeSource?.Invoke(integration) ?? true)
            .Select(integration => (integration, hub.Projects.Data(integration),
                connections.GetValueOrDefault(integration.ConnectionId, ConnectionStatus.Disconnected)))
            .ToList();
    }

    private static List<KeyValuePair<string, List<WorkItem>>> ItemsByKind(
        IEnumerable<(ProjectIntegration Integration, SyncedData Data, ConnectionStatus Connection)> sources) =>
        sources
            .SelectMany(source => source.Data.Items.Values.Select(stored => stored.Item))
            .GroupBy(item => item.Kind, StringComparer.Ordinal)
            .OrderBy(group => group.Key == DataKinds.Issues ? 0 : group.Key == DataKinds.PullRequests ? 1 : 2)
            .ThenBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new KeyValuePair<string, List<WorkItem>>(group.Key, group.ToList()))
            .ToList();
}
