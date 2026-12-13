namespace Mariliz.Application.PullRequestOps;

/// <param name="Actor">Precisa ser <c>person</c>: o protocolo não autentica quem chama, mas o agente nunca tem este caminho (nenhum destes métodos está no MCP nem no Boot).</param>
/// <param name="Title">Criar e atualizar. Em branco ao criar, o motor propõe um rascunho feito da tarefa e das evidências do ciclo.</param>
/// <param name="Body">Corpo do PR (criar, atualizar), texto do comentário ou motivo do pedido de alterações; opcional ao aprovar.</param>
public sealed record PrPrepareRequest(
    string ProjectId, string Action, string? IntegrationId, string? TaskId, int? Number, string? Head, string? Base,
    string? Title, string? Body, bool? Draft, string? MergeMethod, string? Actor);

/// <param name="Action">O que o diálogo mostrava; precisa ser a ação do token.</param>
/// <param name="Number">O número do PR que o diálogo mostrava (nulo ao criar); precisa ser o do token.</param>
/// <param name="ContentHash">O hash do que o diálogo mostrava; precisa ser o do token. É o que impede confirmar um texto que a pessoa não viu.</param>
public sealed record PrConfirmRequest(string ProjectId, string ConfirmationId, string Action, int? Number, string ContentHash, string? Actor);

public sealed record PrPrecondition(string Id, string Label, string Status, string Detail);

public sealed record PrTargetView(int? Number, string? Url, string? Head, string? Base, string? Title, string? State);

/// <param name="Text">O texto enviado: corpo do PR, comentário ou motivo. O que está aqui é exatamente o que vai ao provedor.</param>
public sealed record PrContentView(string? Title, string? Text, bool Draft, string? MergeMethod);

public sealed record PrChecksSummary(int Total, int Passed, int Failed, int Pending, bool Read, IReadOnlyList<string> Failing, IReadOnlyList<string> Waiting);

/// <summary>O resumo que a pessoa lê antes de mesclar: para onde vai, qual commit, com que método, o estado dos checks e das revisões.</summary>
public sealed record PrMergeSummary(
    string Base, string Head, string HeadSha, string Method, IReadOnlyList<string> AllowedMethods, string MergeableState,
    PrChecksSummary Checks, IReadOnlyList<string> Approvals, IReadOnlyList<string> ChangesRequested);

/// <summary>
/// A revisão da ação antes de enviar. <see cref="ConfirmationId"/> só existe quando nenhuma pré-condição está pendente ou bloqueada; sem ele, nada pode
/// ser confirmado. <see cref="Distinction"/> diz o que esta ação NÃO faz (aprovar a avaliação do Spock, aprovar o PR e mesclar são três coisas).
/// </summary>
public sealed record PrProposal(
    string Action,
    string Level,
    string Provider,
    string Repository,
    string IntegrationId,
    string? TaskId,
    PrTargetView Target,
    PrContentView Content,
    string ContentHash,
    bool Generated,
    IReadOnlyList<PrPrecondition> Preconditions,
    bool CanConfirm,
    string? ConfirmationId,
    DateTimeOffset? ExpiresAt,
    string Effect,
    string Distinction,
    string? HeadSha,
    PrMergeSummary? MergeSummary);

/// <param name="Registered">O artefato do PR foi registrado na tarefa do ciclo.</param>
/// <param name="StepAdvanced">O passo do preparo do pull request foi concluído pela guarda do ciclo.</param>
public sealed record PrCycleLink(string TaskId, bool Registered, bool StepAdvanced, string? Note);

public sealed record PrResult(
    string Action, string Repository, int Number, string? Url, string State, string? MergeSha, string? TaskId, PrCycleLink? Cycle);
