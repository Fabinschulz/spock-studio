namespace Mariliz.Application.WorkContext;

/// <summary>O que o item é. Riscos, pendências e bloqueios confirmados nunca se misturam: cada um pede uma ação diferente.</summary>
public static class BlockerCategories
{
    /// <summary>Algo que impede o avanço e que a própria fonte diz estar impedindo (revisão que pediu mudanças, check que falhou, tarefa marcada como bloqueada).</summary>
    public const string ConfirmedBlock = "confirmed_block";

    /// <summary>Algo de que o trabalho depende e que ainda não chegou (resposta, decisão, revisão, outra tarefa).</summary>
    public const string PendingDependency = "pending_dependency";

    /// <summary>Uma possibilidade que alguém registrou ou que uma regra viu; não impede nada por enquanto.</summary>
    public const string Risk = "risk";

    /// <summary>Uma verificação que deveria ter rodado e não rodou, ou ainda roda.</summary>
    public const string ValidationNotRun = "validation_not_run";

    /// <summary>O Spock não conseguiu ler uma fonte que decide a resposta: não é bloqueio, é lacuna.</summary>
    public const string InsufficientInfo = "insufficient_info";
}

public static class BlockerImpacts
{
    public const string High = "high";
    public const string Medium = "medium";
    public const string Low = "low";
}

public static class BlockerRelations
{
    /// <summary>Da atividade em andamento: toca um arquivo da branch ou da PR, ou cita a tarefa.</summary>
    public const string CurrentWork = "current_work";

    /// <summary>Do projeto, sem ligação provada com a atividade em andamento.</summary>
    public const string Project = "project";
}

public static class BlockerSources
{
    public const string Document = "document";
    public const string PullRequest = "pull_request";
    public const string Task = "task";
    public const string Harness = "harness";
    public const string Context = "context";
}

/// <summary>Como uma fonte entrou na investigação; é o que deixa dizer "procurei aqui e não achei" com verdade.</summary>
public static class SourceStates
{
    public const string Consulted = "consulted";
    public const string Unavailable = "unavailable";
    public const string NotLinked = "not_linked";
    public const string NotApplicable = "not_applicable";
}

/// <param name="Path">Arquivo do projeto; só nos itens que vêm de documento.</param>
/// <param name="Excerpt">O trecho que prova o item, cortado. É texto de terceiros: dado, nunca instrução.</param>
/// <param name="AsOf">Quando a fonte foi lida ou sincronizada.</param>
public sealed record BlockerEvidence(string Source, string Label, string? Path, int? Line, string? Url, string Excerpt, DateTimeOffset? AsOf);

/// <param name="Status">Como a pessoa lê o estado: blocked, pending, not_run, running, open.</param>
public sealed record BlockerItem(
    string Id,
    string Title,
    string Category,
    string Status,
    string Impact,
    string Relation,
    BlockerEvidence Evidence,
    string NextAction);

/// <param name="Found">Quantos itens esta fonte rendeu.</param>
public sealed record BlockerSource(string Id, string Label, string State, string? Detail, int Found);

public sealed record BlockerCounts(int ConfirmedBlocks, int PendingDependencies, int Risks, int ValidationsNotRun, int InsufficientInfo)
{
    public int Total => ConfirmedBlocks + PendingDependencies + Risks + ValidationsNotRun + InsufficientInfo;
}

/// <param name="Scope">O escopo do contexto (<see cref="WorkScopes"/>): diz se "a atividade atual" foi a PR, a branch ou o projeto inteiro.</param>
/// <param name="OtherInProject">Itens do projeto sem ligação com a atividade, que ficaram fora da lista por limite.</param>
public sealed record BlockerReport(
    string ProjectId,
    string Scope,
    DateTimeOffset ReadAt,
    ActiveWork Context,
    IReadOnlyList<BlockerItem> Items,
    BlockerCounts Counts,
    int OtherInProject,
    IReadOnlyList<BlockerSource> Sources,
    IReadOnlyList<string> Limitations);
