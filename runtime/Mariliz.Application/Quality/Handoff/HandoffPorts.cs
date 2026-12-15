using Mariliz.Application.Execution;

namespace Mariliz.Application.Quality.Handoff;

/// <param name="Items">Os critérios de aceite como o ticket os traz (lidos de <see cref="ItemCriteriaReader"/>).</param>
/// <param name="Note">Por que não há critérios, quando não há: item não sincronizado, sem descrição, sem seção reconhecível.</param>
public sealed record TaskCriteria(IReadOnlyList<string> Items, string? Note);

/// <summary>Liga o handoff aos itens que o Spock já sincronizou (o mesmo caminho da revisão da Qualidade por item).</summary>
public sealed class SyncedItemCriteriaSource(ReviewItemService items) : IHandoffCriteriaSource
{
    public TaskCriteria Find(string projectId, string key)
    {
        try
        {
            var found = items.Search(projectId, key).Items.FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase));
            if (found is null) return new TaskCriteria([], $"O item {key} não está entre os itens sincronizados deste projeto.");
            var criteria = items.Criteria(projectId, found.IntegrationId, found.Key);
            return new TaskCriteria(criteria.Criteria, criteria.Note);
        }
        catch (EngineException ex)
        {
            return new TaskCriteria([], ex.Message);
        }
    }
}
