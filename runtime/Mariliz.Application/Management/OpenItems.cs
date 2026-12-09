namespace Mariliz.Application.Management;

/// <summary>Uma tarefa ainda não concluída, como a fonte a descreve; nada aqui é calculado nem inferido.</summary>
/// <param name="Source">O provedor de onde veio (jira, github).</param>
/// <param name="Key">O id como a pessoa o escreve (APP-123, #45).</param>
public sealed record OpenWorkItem(
    string Source,
    string Key,
    string Title,
    string Type,
    string Status,
    string StatusCategory,
    string? Priority,
    string Url,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<string> Assignees);

/// <param name="Total">Quantas tarefas abertas existem nas fontes; <see cref="Items"/> traz só as primeiras, as mais recentes.</param>
/// <param name="Complete">Falso quando alguma fonte não terminou a última sincronização: a lista pode estar atrasada.</param>
public sealed record ProjectOpenItems(
    string ProjectId,
    DateTimeOffset GeneratedAt,
    bool Complete,
    int Total,
    IReadOnlyList<OpenWorkItem> Items,
    IReadOnlyList<string> Limitations)
{
    public const int MaxItems = 30;
}
