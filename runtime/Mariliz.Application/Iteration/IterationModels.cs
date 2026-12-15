namespace Mariliz.Application.Iteration;

/// <summary>
/// Onde a divergência aparece, dita pela pessoa: uma referência (arquivo, critério, achado, passo ou indicador), nunca o conteúdo. O texto
/// <paramref name="Note"/> é curto e passa pela redação de segredos.
/// </summary>
public sealed record DivergenceRef(string Kind, string Ref, string Note);

/// <summary>Um dado que sustenta a classificação da causa: de onde veio e o que ele diz.</summary>
public sealed record CauseEvidence(string Kind, string Ref, string Detail);

/// <param name="RuleId">A regra que classificou a causa (<c>R-CTX-01</c>…); o texto da regra está no documento do método.</param>
/// <param name="StartStep">O primeiro passo do ciclo que precisa ser refeito por causa desta divergência; nulo quando a causa é indeterminada.</param>
public sealed record Divergence(
    string Id, string Kind, string Ref, string Description, string Cause, string RuleId, IReadOnlyList<CauseEvidence> Evidence, string? StartStep, string Proposal);

public sealed record CauseTally(string Cause, int Count);

/// <param name="Reason">Por que este passo é refeito: é o início (causa) ou depende da saída de outro passo reaberto.</param>
public sealed record AffectedStep(string StepId, string Name, string State, string Reason);

/// <param name="Gates"><c>passed</c>, <c>blocked</c>, <c>needs_input</c> ou <c>unknown</c> (sem avaliação).</param>
/// <param name="StartSteps">Onde a reabertura começa. Cada passo daqui cascateia sobre os que dependem da saída dele.</param>
/// <param name="StartBasis"><c>cause</c> (saiu das divergências), <c>person</c> (a pessoa escolheu), <c>default</c> (causa indeterminada: o passo da implementação, dito) ou <c>none</c>.</param>
public sealed record CriticalAnalysis(
    string Method,
    string TaskId,
    int Iteration,
    string? EvaluationRef,
    string? EvaluationInputsHash,
    string Gates,
    int? PlanVersion,
    string? PlanStatus,
    IReadOnlyList<Divergence> Divergences,
    IReadOnlyList<CauseTally> Causes,
    string PrimaryCause,
    IReadOnlyList<string> StartSteps,
    string StartBasis,
    IReadOnlyList<AffectedStep> Reopen,
    IReadOnlyList<string> Proposals,
    IReadOnlyList<string> Limitations);

/// <summary>O que o plano aprovado diz sobre a tarefa, para a análise saber se havia plano aprovado e se ele dava para conferir contra o diff.</summary>
public sealed record IterationPlanFacts(int? Version, string? Status, bool StepsMeasured);

/// <summary>O artefato como estava quando a pessoa decidiu. Fica na decisão: reabrir o passo marca o artefato como substituído, e o retrato daqui é o que prova o que existia.</summary>
public sealed record PreservedArtifact(string ArtifactId, string StepId, string Kind, string Hash, string Ref);

public sealed record ReopenedStep(string StepId, string Result, string Note);

/// <summary>O escopo mudou: que chaves saíram e entraram na seleção do plano, e a versão nova do plano que isso gerou.</summary>
public sealed record ScopeChange(IReadOnlyList<string> Remove, IReadOnlyList<ScopeAdd> Add, string? PlanId, int? FromVersion, int? NewVersion);

public sealed record ScopeAdd(string Key, string Title);

/// <summary>
/// Uma decisão da pessoa sobre a entrega, com o que a sustentou. Nada aqui é apagado depois: a decisão seguinte vira outra linha.
/// </summary>
/// <param name="Key">Hash do conteúdo do pedido: o mesmo pedido repetido devolve esta decisão em vez de criar outra.</param>
/// <param name="Reason">Por que a pessoa decidiu assim.</param>
/// <param name="Problem">O problema identificado.</param>
/// <param name="Expected">O resultado esperado.</param>
/// <param name="Guidance">A orientação de correção para quem vai refazer.</param>
/// <param name="MaxIterations">O limite de iterações em vigor quando a decisão foi tomada.</param>
public sealed record DecisionRecord(
    string Id,
    string Key,
    int Iteration,
    string Kind,
    string State,
    DateTimeOffset At,
    string Actor,
    string Reason,
    string? Problem,
    string? Expected,
    string? Guidance,
    IReadOnlyList<DivergenceRef> Evidence,
    string? EvaluationRef,
    string? EvaluationInputsHash,
    string? Gates,
    int? PlanVersion,
    CriticalAnalysis? Analysis,
    IReadOnlyList<PreservedArtifact> Preserved,
    IReadOnlyList<ReopenedStep> Reopened,
    ScopeChange? Scope,
    int MaxIterations);

/// <summary>Tudo o que se decidiu sobre uma tarefa: um arquivo por tarefa, ao lado do registro dela.</summary>
public sealed record TaskIterations(string Contract, string ProjectId, string TaskId, int MaxIterations, DateTimeOffset UpdatedAt, IReadOnlyList<DecisionRecord> Decisions);

/// <summary>O que a tela lê: a iteração em curso, o limite, o histórico e o que o Spock não faz aqui.</summary>
/// <param name="Iteration">A tentativa em curso: 1 mais as iterações já fechadas por pedido de alteração ou rejeição.</param>
/// <param name="Exhausted">Verdadeiro quando fechar a iteração em curso passaria do limite: a pessoa precisa subir o limite ou assumir à mão.</param>
/// <param name="OutsideSpock">Ações que existem no provedor Git e que este painel não faz.</param>
public sealed record IterationView(string TaskId, int Iteration, int MaxIterations, bool Exhausted, IReadOnlyList<DecisionRecord> Decisions, IReadOnlyList<string> OutsideSpock);

public sealed record DecisionOutcome(DecisionRecord Decision, IterationView View, bool Created);
