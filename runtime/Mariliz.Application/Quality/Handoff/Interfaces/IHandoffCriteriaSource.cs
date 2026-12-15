namespace Mariliz.Application.Quality.Handoff;

/// <summary>De onde saem os critérios de aceite do item da tarefa. Só lê o que o Spock já sincronizou: nenhuma chamada ao provedor.</summary>
public interface IHandoffCriteriaSource
{
    TaskCriteria Find(string projectId, string key);
}
