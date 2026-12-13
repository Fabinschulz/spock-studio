using Mariliz.Application.Execution;

namespace Mariliz.Application.Quality.Handoff;

/// <summary>Onde o último handoff de cada branch de tarefa fica: um registro por (projeto, branch), que sobrevive ao fechamento do app.</summary>
public interface IHandoffStore
{
    /// <summary>O registro gravado, ou nulo se não existe ou está ilegível, de outra versão ou de outro lugar (vai para quarentena, sem derrubar nada).</summary>
    QaHandoff? Find(string projectId, string branch);

    /// <summary>Grava (arquivo temporário e troca) no lugar do registro da branch.</summary>
    void Save(string projectId, string branch, QaHandoff handoff);
}

/// <param name="Items">Os critérios de aceite como o ticket os traz (lidos de <see cref="ItemCriteriaReader"/>).</param>
/// <param name="Note">Por que não há critérios, quando não há: item não sincronizado, sem descrição, sem seção reconhecível.</param>
public sealed record TaskCriteria(IReadOnlyList<string> Items, string? Note);

/// <summary>De onde saem os critérios de aceite do item da tarefa. Só lê o que o Spock já sincronizou: nenhuma chamada ao provedor.</summary>
public interface IHandoffCriteriaSource
{
    TaskCriteria Find(string projectId, string key);
}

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
