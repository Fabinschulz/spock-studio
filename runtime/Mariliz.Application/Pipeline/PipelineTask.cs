using System.Text.Json.Serialization;
using Mariliz.Application.Planning;

namespace Mariliz.Application.Pipeline;

/// <param name="Basis"><c>declared</c> (quem criou disse), <c>derived</c> (saiu do texto do pedido pela mesma leitura do Boot) ou <c>default</c> (nada se sabia).</param>
public sealed record PipelineClassification(string Kind, string Risk, string Basis);

/// <summary>A versão do plano de várias tarefas de que esta tarefa saiu. O motor conferiu que a chave está na seleção daquela versão.</summary>
public sealed record PipelinePlanLink(string PlanId, int Version, string ContentHash, string Status);

public sealed record PipelinePullRequest(int Number, string? Url);

/// <summary>
/// O estado de um dos 16 passos, com a definição do contrato como era quando a tarefa foi criada (a tarefa carrega o próprio contrato: mudar o
/// catálogo depois não reescreve o que já foi feito).
/// </summary>
/// <param name="StateReason">Por que está <c>skipped</c>, <c>blocked</c> ou <c>failed</c>; sempre preenchido nesses estados.</param>
/// <param name="StateBasis">Em <c>skipped</c>: <c>policy</c> (o catálogo dispensou pelo tipo e risco) ou <c>declared</c> (alguém dispensou um opcional).</param>
public sealed record PipelineStep(
    string Id,
    int Order,
    string Name,
    string Owner,
    IReadOnlyList<string> Inputs,
    string Output,
    string Criterion,
    string Applicability,
    string ApplicabilityReason,
    string State,
    string? StateReason,
    string? StateBasis,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    DateTimeOffset UpdatedAt);

/// <summary>
/// Uma referência ao que o passo produziu: o tipo, o hash e onde achar. Nunca o conteúdo, nem segredo.
/// </summary>
/// <param name="Hash">Hex minúsculo (16 a 64 caracteres) do conteúdo que o artefato representa.</param>
/// <param name="Ref">Onde achar o original (id de entrega, de revisão, branch, URL do pull request); curto, sem segredo.</param>
/// <param name="Basis"><c>observed</c> (o motor leu e calculou) ou <c>declared</c> (quem chamou afirmou).</param>
/// <param name="Source">O adaptador que leu (<see cref="ArtifactSources"/>) ou <c>declared</c>.</param>
/// <param name="Facts">Fatos curtos que o critério do passo lê (<c>result=passed</c>).</param>
/// <param name="Superseded">Verdadeiro quando o passo foi reaberto: o artefato fica no histórico e não conta mais.</param>
/// <param name="Impact">Só nos artefatos que o Spock leu do mapa do índice (impacto e plano técnico): os testes a rodar, os pontos cegos, o corte e os arquivos velhos. Arquivos do projeto e faixas, nunca trecho de código.</param>
public sealed record PipelineArtifact(
    string Id,
    string StepId,
    string Kind,
    string Hash,
    string Ref,
    string Basis,
    string Source,
    IReadOnlyDictionary<string, string> Facts,
    DateTimeOffset RegisteredAt,
    string RegisteredBy,
    bool Superseded,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ItemImpact? Impact = null);

/// <param name="Kind"><c>create</c>, <c>step</c> (mudança de estado), <c>artifact</c>, <c>classification</c> ou <c>binding</c> (branch, worktree, PR).</param>
public sealed record PipelineTransition(DateTimeOffset At, string Actor, string Kind, string? StepId, string? From, string? To, string Reason);

/// <summary>
/// A tarefa do ciclo tarefa → pull request. O <see cref="TaskId"/> é estável e serve de <c>traceId</c> para ligar boot, execução, worktree, revisão,
/// entrega de contexto e pull request. Tudo o que está aqui é referência; o conteúdo dos artefatos fica onde já estava.
/// </summary>
/// <param name="Key">A chave do item (ABC-123): junto com o projeto, é a identidade da tarefa.</param>
/// <param name="Keys">Todas as chaves ligadas à tarefa, a principal primeiro (um pedido pode juntar itens relacionados).</param>
public sealed record PipelineTask(
    string Contract,
    string CatalogVersion,
    string TaskId,
    string ProjectId,
    string Key,
    IReadOnlyList<string> Keys,
    PipelineClassification Classification,
    PipelinePlanLink? Plan,
    string? Branch,
    string? WorktreePath,
    PipelinePullRequest? PullRequest,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<PipelineStep> Steps,
    IReadOnlyList<PipelineArtifact> Artifacts,
    IReadOnlyList<PipelineTransition> History);

public static class TaskStatuses
{
    /// <summary>Todos os passos obrigatórios estão <c>done</c>.</summary>
    public const string Done = "done";

    /// <summary>Algum passo está <c>blocked</c> ou <c>failed</c>.</summary>
    public const string Blocked = "blocked";

    /// <summary>Há passo obrigatório a fazer.</summary>
    public const string Open = "open";
}

/// <summary>O que falta para o passo avançar: uma entrada, a saída, a ordem ou o critério. É a mesma lista que a recusa cita.</summary>
/// <param name="Kind"><c>order</c>, <c>input</c>, <c>output</c>, <c>criterion</c>, <c>owner</c> ou <c>state</c>.</param>
public sealed record Gap(string Kind, string Ref, string Detail);

/// <summary>Se o passo pode começar e se pode terminar agora, e o que falta se não pode.</summary>
/// <param name="Feed">Quem alimenta o passo (<see cref="StepFeeds"/>): a tela distingue o que ninguém produz ainda do que apenas não aconteceu.</param>
public sealed record StepReadiness(string StepId, bool CanStart, bool CanComplete, IReadOnlyList<Gap> Missing, string Feed);

/// <summary>A tarefa como a tela e o agente a leem: o registro mais o que se calcula dele.</summary>
public sealed record PipelineTaskView(PipelineTask Task, string Status, string? CurrentStep, IReadOnlyList<StepReadiness> Readiness);

public sealed record PipelineOutcome(PipelineTaskView View, bool Created);

public sealed record PipelineTaskSummary(
    string TaskId, string Key, string Kind, string Risk, string Status, string? CurrentStep, string? Branch, PipelinePullRequest? PullRequest,
    int RequiredDone, int RequiredTotal, DateTimeOffset UpdatedAt);
