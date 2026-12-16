namespace Mariliz.Application.Management;

/// <summary>Uma tarefa ainda não concluída, como a fonte a descreve; nada aqui é calculado nem inferido.</summary>
/// <param name="Source">O provedor de onde veio (jira, github).</param>
/// <param name="Key">O id como a pessoa o escreve (APP-123, #45).</param>
/// <param name="Description">Texto livre da fonte, com o teto de <see cref="Integrations.WorkItemText"/>. Nulo: sem descrição ou item sincronizado antes de ela ser lida.</param>
/// <param name="Criteria">O campo de critérios de aceite, quando a conexão o configura. Nulo: não há campo ou não foi lido.</param>
/// <param name="BlockedBy">As chaves que bloqueiam o item e ainda estão abertas. Lista vazia: lido e não há; nulo: não foi lido.</param>
/// <param name="Links">Todos os vínculos entre itens que a fonte devolveu, com tipo e direção do ponto de vista deste item. Vazio também quando não foram lidos.</param>
/// <param name="PullRequest">O pull request sincronizado que cita a chave no título ou na branch; nulo quando nenhum foi achado (o que não prova que o agente não abriu um).</param>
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
    IReadOnlyList<string> Assignees,
    string? Description = null,
    string? Criteria = null,
    string? ParentKey = null,
    IReadOnlyList<string>? Labels = null,
    IReadOnlyList<string>? Components = null,
    IReadOnlyList<string>? Subtasks = null,
    IReadOnlyList<string>? BlockedBy = null,
    IReadOnlyList<OpenItemLink>? Links = null,
    OpenItemPullRequest? PullRequest = null);

/// <param name="Type">O nome do tipo de vínculo na fonte (Blocks, Relates).</param>
/// <param name="Direction">inward ou outward, do ponto de vista do item.</param>
public sealed record OpenItemLink(string Type, string Direction, string Relation, string Key, string? Title, string? Status);

/// <param name="State">draft, open, merged ou closed.</param>
public sealed record OpenItemPullRequest(string Source, string Number, string Title, string State, string Url);

/// <param name="Total">Quantas tarefas abertas existem nas fontes; <see cref="Items"/> traz só as primeiras, as mais recentes.</param>
/// <param name="Complete">Falso quando alguma fonte não terminou a última sincronização: a lista pode estar atrasada.</param>
/// <param name="Mine">Verdadeiro quando a lista já é só das tarefas em nome da pessoa (pedido "minhas" e fonte que diz quem ela é).</param>
/// <param name="Viewers">Como a conta conectada aparece como responsável nas fontes (nome no Jira por token, login no GitHub). Vazio quando a fonte não diz quem é a pessoa (login Atlassian, por exemplo): "só minhas" não se pode afirmar.</param>
public sealed record ProjectOpenItems(
    string ProjectId,
    DateTimeOffset GeneratedAt,
    bool Complete,
    int Total,
    IReadOnlyList<OpenWorkItem> Items,
    IReadOnlyList<string> Limitations,
    IReadOnlyList<string>? Viewers = null,
    bool Mine = false)
{
    public const int MaxItems = 30;

    /// <summary>O teto de quem pede mais: a lista continua cabendo numa resposta só.</summary>
    public const int MaxRequested = 100;

    /// <summary>O valor do filtro <c>assignee</c> que pede só as tarefas da pessoa.</summary>
    public const string MineValue = "me";
}
