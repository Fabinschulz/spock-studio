using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Management;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Integrations;

/// <param name="MatchedBy">branch (a chave está no nome da branch, ou a branch é a que a tarefa combinou) ou title (a chave está no título).</param>
/// <param name="Synced">A tarefa existe entre os itens que o Spock já sincronizou; falso quando só a chave comprova a relação.</param>
public sealed record PullRequestTicketLink(string Key, string? Title, string? Url, string? Provider, string? Status, string MatchedBy, bool Synced);

public sealed record PullRequestView(string IntegrationId, string Provider, DateTimeOffset ReadAt, PullRequestInspection PullRequest, IReadOnlyList<PullRequestTicketLink> Tickets);

// O pull request lido ao vivo, só leitura, a pedido da pessoa e do projeto autorizado. Não grava nada do pull request em disco (só o
// registro de que a leitura houve) e não escreve no provedor. Uma tarefa só é ligada ao pull request com prova: a chave aparece
// na branch ou no título, ou a tarefa combinou aquela branch.
public sealed class PullRequestInspector(ProjectIntegrationService projects, ConnectionService connections, ConnectorRegistry connectors, IClock clock, IAuditLog audit)
{
    public const int MaxTickets = 5;

    internal static readonly Regex KeyInText = new(@"(?<![A-Za-z0-9])([A-Za-z][A-Za-z0-9]*-\d+)(?![0-9])", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));

    public async Task<PullRequestView> InspectAsync(string projectId, string? integrationId, string number, string? key, string? branch, CancellationToken ct)
    {
        if (number.Length is 0 or > 10 || !number.All(char.IsAsciiDigit)) throw new ParamException("'number' precisa ser o número do pull request.");
        if (key is not null && !TaskDeliveryMatcher.IsKey(key)) throw new ParamException("'key' não tem o formato de uma chave de tarefa (APP-123).");
        if (branch is not null && !TaskDeliveryMatcher.IsBranch(branch)) throw new ParamException("'branch' não tem o formato de um nome de branch.");

        var integration = Source(projectId, integrationId, number);
        var connector = (IPullRequestInspectionConnector)connectors.Require(integration.Provider);
        var access = await connections.AccessForAsync(connections.Require(integration.ConnectionId), ct);

        PullRequestInspection inspection;
        try
        {
            inspection = await connector.InspectPullRequestAsync(access, integration.Scope, number, ct);
        }
        catch (EngineException ex)
        {
            Record(integration, number, ex.Code, gaps: 0);
            throw;
        }

        Record(integration, number, error: null, inspection.Gaps.Count);
        return new PullRequestView(integration.Id, integration.Provider, clock.UtcNow, inspection, Tickets(projectId, inspection, key, branch));
    }

    private ProjectIntegration Source(string projectId, string? integrationId, string number)
    {
        if (integrationId is not null)
        {
            var chosen = projects.Require(projectId, integrationId);
            return Offers(chosen) ? chosen : throw new ParamException("Esta fonte não tem pull requests no recorte.");
        }

        var sources = projects.List(projectId).Where(Offers).ToList();
        if (sources.Count == 0) throw new EngineException("INTEGRATION_NOT_FOUND", "Este projeto não tem uma fonte de pull requests vinculada. Vincule o GitHub em Serviços.");
        if (sources.Count == 1) return sources[0];

        // Mais de uma fonte: a que já sincronizou este número é a do pull request. Duas com o mesmo número é ambíguo, e quem pede escolhe.
        var holding = sources.Where(source => projects.Data(source).Items.ContainsKey($"{DataKinds.PullRequests}:{number}")).ToList();
        return holding.Count == 1 ? holding[0] : throw new ParamException("Há mais de uma fonte de pull requests neste projeto: informe 'integrationId'.");
    }

    private bool Offers(ProjectIntegration integration) =>
        integration.Scope.DataKinds.Contains(DataKinds.PullRequests) && connectors.Require(integration.Provider) is IPullRequestInspectionConnector;

    // Só o número do pull request, a fonte e quantas partes não foram lidas: nunca o conteúdo nem a credencial.
    private void Record(ProjectIntegration integration, string number, string? error, int gaps) =>
        audit.Record(AuditActions.IntegrationPullRequestRead, new JsonObject
        {
            ["projectId"] = integration.ProjectId, ["integrationId"] = integration.Id, ["number"] = number, ["gaps"] = gaps, ["error"] = error
        });

    private List<PullRequestTicketLink> Tickets(string projectId, PullRequestInspection inspection, string? key, string? branch)
    {
        var proofs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (text, by) in new[] { (inspection.HeadBranch, "branch"), (inspection.Title, "title") })
        {
            foreach (Match match in KeyInText.Matches(text))
                proofs.TryAdd(match.Groups[1].Value, by);
        }
        // A branch que a tarefa combinou com o agente comprova a tarefa mesmo sem a chave escrita nela.
        if (key is not null && branch is not null && string.Equals(branch, inspection.HeadBranch, StringComparison.OrdinalIgnoreCase))
            proofs[key] = "branch";

        var known = projects.List(projectId)
            .SelectMany(source => projects.Data(source).Items.Values.Select(stored => (Source: source, stored.Item)))
            .Where(entry => entry.Item.Kind == DataKinds.Issues)
            .ToList();

        var links = new List<PullRequestTicketLink>();
        foreach (var (candidate, by) in proofs.OrderBy(pair => pair.Value == "branch" ? 0 : 1).ThenBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
        {
            var found = known.FirstOrDefault(entry => string.Equals(entry.Item.ExternalId, candidate, StringComparison.OrdinalIgnoreCase));
            if (found.Item is { } task)
                links.Add(new PullRequestTicketLink(task.ExternalId, WorkItemText.ClipLine(task.Title, 300), UrlOrNull(task.Url), found.Source.Provider, WorkItemText.ClipLine(task.Status, 80), by, Synced: true));
            // A chave que o chamador disse ser da tarefa e que a branch ou o título provam vale mesmo sem a tarefa sincronizada.
            else if (key is not null && string.Equals(candidate, key, StringComparison.OrdinalIgnoreCase))
                links.Add(new PullRequestTicketLink(key, null, null, null, null, by, Synced: false));
        }
        return links.Take(MaxTickets).ToList();
    }

    private static string? UrlOrNull(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri.AbsoluteUri : null;
}
