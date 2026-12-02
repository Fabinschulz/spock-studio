using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Quality;

/// <summary>De que item sincronizado a revisão partiu. O motor relê o item: título e tipo nunca vêm do que a tela mandou.</summary>
/// <param name="SyncedAsOf">Até quando os dados do item valiam quando a revisão rodou.</param>
public sealed record ReviewOrigin(string Provider, string IntegrationId, string Key, string Title, string Type, string Url, DateTimeOffset? SyncedAsOf);

public sealed record ReviewItemSummary(string IntegrationId, string Provider, string ProviderName, string Source, string Key, string Title, string Type,
    string Status, string StatusCategory, string Url, bool HasDescription, bool HasCriteria);

public sealed record ReviewItemList(IReadOnlyList<ReviewItemSummary> Items, int Total, DateTimeOffset? AsOf);

/// <param name="Note">Por que não há critérios, quando não há: o texto não tem descrição ou ela não traz uma seção que o Spock reconheça.</param>
public sealed record ReviewItemCriteria(ReviewOrigin Origin, IReadOnlyList<string> Criteria, string Method, bool Truncated, string? Note, bool Complete);

/// <summary>
/// D2: liga a revisão da Qualidade a um item que o Spock já sincronizou. Só lê o que está no disco (nenhuma chamada ao provedor) e não
/// depende da política do vínculo para a IDE: quem escolhe o item é a pessoa, vê os critérios e os edita antes de rodar a revisão.
/// </summary>
public sealed class ReviewItemService(WorkspaceAuthorizer workspace, IntegrationHub hub)
{
    public const int MaxListed = 30;
    public const int MaxQuery = 120;

    public ReviewItemList Search(string projectId, string? query)
    {
        Authorize(projectId);
        var term = query?.Trim();
        if (term is { Length: > MaxQuery }) throw new EngineException("REVIEW_ITEM_QUERY_TOO_LONG", $"A busca passa de {MaxQuery} caracteres.");
        var names = ProviderNames();

        var matches = new List<(ProjectIntegration Integration, StoredWorkItem Stored)>();
        DateTimeOffset? asOf = null;
        foreach (var integration in hub.Projects.List(projectId))
        {
            var data = hub.Projects.Data(integration);
            if (data.AsOf is { } at && (asOf is null || at > asOf)) asOf = at;
            matches.AddRange(data.Items.Values
                .Where(stored => stored.Item.Kind == DataKinds.Issues && Matches(stored.Item, term))
                .Select(stored => (integration, stored)));
        }

        var ordered = matches
            .OrderBy(match => match.Stored.Item.StatusCategory == StatusCategories.Done)
            .ThenByDescending(match => match.Stored.Item.UpdatedAt)
            .ThenBy(match => match.Stored.Item.ExternalId, StringComparer.Ordinal)
            .ToList();
        var shown = ordered.Take(MaxListed).Select(match => Summary(match.Integration, match.Stored.Item, names)).ToList();
        return new ReviewItemList(shown, ordered.Count, asOf);
    }

    public ReviewItemCriteria Criteria(string projectId, string integrationId, string key)
    {
        var (integration, data, item) = Find(projectId, integrationId, key);
        var criteria = ItemCriteriaReader.Read(item.Description);
        var note = criteria.Items.Count > 0 ? null
            : item.Description is null ? "O item não tem descrição, ou foi sincronizado antes de ela ser lida: sincronize de novo ou escreva os critérios à mão."
            : "A descrição não traz uma seção \"Critérios de aceite\" nem cenários Dado/Quando/Então que o Spock reconheça: escreva os critérios à mão.";
        return new ReviewItemCriteria(OriginOf(integration, data, item), criteria.Items, criteria.Method, criteria.Truncated, note,
            PortfolioSignals.LastFinished(data)?.Status == SyncStatus.Succeeded);
    }

    /// <summary>A origem que a revisão grava, relida do item sincronizado.</summary>
    public ReviewOrigin Origin(string projectId, string integrationId, string key)
    {
        var (integration, data, item) = Find(projectId, integrationId, key);
        return OriginOf(integration, data, item);
    }

    private (ProjectIntegration Integration, SyncedData Data, WorkItem Item) Find(string projectId, string integrationId, string key)
    {
        Authorize(projectId);
        var integration = hub.Projects.Require(projectId, integrationId);
        var data = hub.Projects.Data(integration);
        var wanted = key.Trim().TrimStart('#');
        var item = data.Items.Values.Select(stored => stored.Item)
            .FirstOrDefault(candidate => candidate.Kind == DataKinds.Issues && string.Equals(candidate.ExternalId, wanted, StringComparison.OrdinalIgnoreCase));
        return item is null
            ? throw new EngineException("REVIEW_ITEM_NOT_FOUND", "Este item não está entre os sincronizados deste projeto. Sincronize a fonte de novo na tela de Integrações.")
            : (integration, data, item);
    }

    private static ReviewOrigin OriginOf(ProjectIntegration integration, SyncedData data, WorkItem item) =>
        new(integration.Provider, integration.Id, item.ExternalId, item.Title, item.Type, item.Url, data.AsOf);

    private ReviewItemSummary Summary(ProjectIntegration integration, WorkItem item, IReadOnlyDictionary<string, string> names) =>
        new(integration.Id, integration.Provider, names.GetValueOrDefault(integration.Provider, integration.Provider), integration.Scope.ResourceName,
            item.ExternalId, item.Title, item.Type, item.Status, item.StatusCategory, item.Url, item.Description is not null,
            ItemCriteriaReader.Read(item.Description).Items.Count > 0);

    private static bool Matches(WorkItem item, string? term) =>
        string.IsNullOrEmpty(term)
        || item.ExternalId.Contains(term, StringComparison.OrdinalIgnoreCase)
        || item.Title.Contains(term, StringComparison.OrdinalIgnoreCase);

    private Dictionary<string, string> ProviderNames() =>
        hub.Connectors.Catalog().ToDictionary(descriptor => descriptor.Provider, descriptor => descriptor.Name, StringComparer.Ordinal);

    private void Authorize(string projectId)
    {
        if (!workspace.IsAuthorized(projectId)) throw EngineErrors.ProjectNotAuthorized();
    }
}
