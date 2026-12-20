namespace Mariliz.Application.Readiness;

public static class ReadinessContract
{
    public const string Round = "task.readiness.round.v1";

    /// <summary>A versão do conjunto de regras: uma rodada guarda com qual conjunto foi avaliada, para a leitura ser conferível depois.</summary>
    public const string RuleSet = "readiness-rules/1";
}

public static class ReadinessStates
{
    /// <summary>Há pergunta bloqueante sem resposta aceita: a tarefa não segue para a implementação.</summary>
    public const string Blocked = "blocked";

    public const string Implementable = "implementable";

    /// <summary>As regras não acharam sinal de impacto. Não prova que não há: só que nada no texto ou no mapa aponta.</summary>
    public const string NoImpact = "no_impact";

    /// <summary>O Spock não leu o ticket por inteiro (ou ainda não avaliou): dado ausente, e dado ausente nunca libera.</summary>
    public const string NotAssessed = "not_assessed";
}

public static class ReadinessOrigins
{
    public const string Rule = "rule";
    public const string Model = "model";
}

public static class ReadinessQuestionStatuses
{
    public const string Open = "open";

    /// <summary>Uma resposta válida cobriu o que a regra pede, ou trouxe o que faltava e abriu uma pergunta de seguimento.</summary>
    public const string Answered = "answered";

    /// <summary>O ticket passou a dizer o que faltava (ou o impacto deixou de existir): ninguém precisou responder.</summary>
    public const string Resolved = "resolved";

    /// <summary>A pessoa dispensou uma pergunta opcional com um motivo escrito. Pergunta obrigatória nunca chega a este estado.</summary>
    public const string Dismissed = "dismissed";
}

public static class ReadinessTriggers
{
    public const string Initial = "initial";
    public const string Reevaluate = "reevaluate";
    public const string Answer = "answer";
    public const string Dismiss = "dismiss";
    public const string Model = "model";
}

/// <summary>A quem a pergunta costuma caber. Papéis, nunca nomes de pessoas.</summary>
public static class ReadinessOwners
{
    public const string Analyst = "analyst";
    public const string Customer = "customer";
    public const string Documentation = "documentation";
    public const string SystemOwner = "system_owner";

    public static readonly IReadOnlyList<string> All = [Analyst, Customer, Documentation, SystemOwner];
}

public static class ReadinessAnswerSources
{
    public const string Other = "other";

    public static readonly IReadOnlyList<string> All = [.. ReadinessOwners.All, Other];
}

public static class ReadinessAnswerKinds
{
    public const string Answer = "answer";
    public const string Dismiss = "dismiss";
}

public static class ReadinessModelStates
{
    public const string NotRequested = "not_requested";
    public const string Unavailable = "unavailable";
    public const string Used = "used";
    public const string Failed = "failed";
}

public static class ReadinessErrors
{
    public const string TaskBlocked = "TASK_BLOCKED";
    public const string QuestionNotFound = "READINESS_QUESTION_NOT_FOUND";
    public const string QuestionClosed = "READINESS_QUESTION_CLOSED";
    public const string RequiredNotDismissable = "READINESS_REQUIRED_NOT_DISMISSABLE";
    public const string ReasonInvalid = "READINESS_REASON_INVALID";
    public const string TicketNotFound = "READINESS_TICKET_NOT_FOUND";
    public const string TicketNotRead = "READINESS_TICKET_NOT_READ";
    public const string NotEvaluated = "READINESS_NOT_EVALUATED";
    public const string AnswerHasSecret = "READINESS_ANSWER_HAS_SECRET";
    public const string StoreBusy = "READINESS_STORE_BUSY";
}

/// <param name="Source"><c>ticket</c> (descrição, critérios ou comentário), <c>link</c> (vínculo do item), <c>project</c> (o que o índice do projeto sabe) ou <c>signal</c>.</param>
public sealed record ReadinessEvidence(string Source, string Excerpt);

/// <param name="Kind"><c>answer</c> ou <c>dismiss</c>.</param>
/// <param name="Source">De onde a pessoa tirou a resposta (<see cref="ReadinessAnswerSources"/>), escolhido por ela.</param>
/// <param name="Who">Nome ou área, digitado pela pessoa e opcional: o app não tem identidade de usuário, então nada aqui é conferido.</param>
/// <param name="Reference">Link ou nome do documento de onde veio a informação, opcional.</param>
/// <param name="Valid">A resposta passou na conferência (não vazia, não evasiva). Resposta inválida fica registrada e não conta.</param>
/// <param name="Sufficient">A resposta trouxe tudo o que a regra pede. Válida e insuficiente abre uma pergunta de seguimento.</param>
public sealed record ReadinessAnswer(
    DateTimeOffset At, string Actor, string Kind, string Source, string? Who, string Text, string? Reference, bool Valid, bool Sufficient, string? Note);

/// <param name="Rule">O código da regra que gerou a pergunta (ou <c>model</c>).</param>
/// <param name="Why">O impacto que a pergunta protege, em uma frase.</param>
/// <param name="Owners">Os papéis a quem a pergunta costuma caber.</param>
/// <param name="ParentId">Em seguimento, a pergunta que o originou.</param>
public sealed record ReadinessQuestion(
    string Id,
    string Rule,
    string Origin,
    bool Blocking,
    string Text,
    string Why,
    IReadOnlyList<string> Owners,
    ReadinessEvidence? Evidence,
    string Status,
    string? ParentId,
    int OpenedInRound,
    int? ClosedInRound,
    string? ClosedBy,
    IReadOnlyList<ReadinessAnswer> Answers);

/// <param name="HasImpact">O resultado da porta de impacto: só com impacto as regras de lacuna rodam.</param>
/// <param name="Basis"><c>rules</c> (texto do ticket) ou <c>rules_and_map</c> (texto do ticket mais o mapa de dependentes do projeto).</param>
/// <param name="Dependents">Quantos arquivos dependem do que a tarefa toca; nulo é "Sem dado" (o mapa não respondeu).</param>
public sealed record ReadinessImpact(
    bool HasImpact,
    string Kind,
    string Risk,
    IReadOnlyList<string> Signals,
    int? Dependents,
    int? Tests,
    int? EvidenceFiles,
    string Basis,
    IReadOnlyList<string> Notes);

/// <param name="State">Um de <see cref="ReadinessModelStates"/>.</param>
public sealed record ReadinessModelResult(string State, string? Code, int Added);

public sealed record ReadinessRound(
    string Contract,
    string ProjectId,
    string TaskKey,
    int Round,
    int? Parent,
    DateTimeOffset At,
    string Trigger,
    string Actor,
    string InputHash,
    string RuleSet,
    string State,
    ReadinessImpact Impact,
    IReadOnlyList<ReadinessQuestion> Questions,
    IReadOnlyList<string> Opened,
    IReadOnlyList<string> Closed,
    ReadinessModelResult Model,
    string Hash);

public sealed record ReadinessRoundSummary(
    int Round, DateTimeOffset At, string Trigger, string Actor, string State, IReadOnlyList<string> Opened, IReadOnlyList<string> Closed, int BlockingOpen);

public sealed record ReadinessReason(string Code, string Message);

/// <param name="Summary">Começo da descrição do ticket, sem segredo, para o texto que a pessoa copia dizer o que a tarefa pede.</param>
/// <param name="Round">A rodada atual; nula quando ainda não houve avaliação.</param>
/// <param name="ModelConfigured">Há um modelo configurado: sem ele, as perguntas por modelo não existem e a tela diz isso.</param>
public sealed record ReadinessView(
    string ProjectId,
    string TaskKey,
    string? Title,
    string? Summary,
    string State,
    ReadinessReason? Reason,
    int BlockingOpen,
    int OptionalOpen,
    ReadinessRound? Round,
    IReadOnlyList<ReadinessRoundSummary> History,
    bool ModelConfigured);
