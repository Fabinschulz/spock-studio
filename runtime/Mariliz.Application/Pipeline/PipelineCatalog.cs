using Mariliz.Application.Boot;

namespace Mariliz.Application.Pipeline;

/// <summary>
/// Quando o passo é obrigatório, opcional ou dispensado, conforme o tipo e o risco da tarefa (o vocabulário do brief do Boot). A primeira regra
/// que casa vale; <see cref="Kinds"/> ou <see cref="Risks"/> nulos casam com qualquer valor. Sem regra que case, o passo é obrigatório.
/// </summary>
public sealed record StepApplicability(IReadOnlyList<string>? Kinds, IReadOnlyList<string>? Risks, string Level, string Reason);

/// <summary>Um fato que o artefato de saída precisa trazer, com os valores aceitos, para o passo poder ir a <c>done</c>.</summary>
public sealed record ApprovalCheck(string Fact, IReadOnlyList<string> Allowed, string Explanation);

/// <summary>
/// Um dos 16 passos do ciclo como dado: entrada exigida (tipos de artefato), dono, saída exigida, critério de aprovação e as regras de
/// aplicabilidade. A guarda de transição só lê isto; nenhum passo é tratado por um <c>if</c> próprio.
/// </summary>
public sealed record StepDefinition(
    string Id,
    int Order,
    string Name,
    string Owner,
    IReadOnlyList<string> Inputs,
    string Output,
    string Criterion,
    IReadOnlyList<ApprovalCheck> Checks,
    IReadOnlyList<StepApplicability> Rules);

public static class PipelineCatalog
{
    private static readonly IReadOnlyList<string> Investigation = [TaskKinds.Investigation];
    private static readonly IReadOnlyList<string> Security = [TaskKinds.Security];
    private static readonly IReadOnlyList<string> Bugfix = [TaskKinds.Bugfix];
    private static readonly IReadOnlyList<string> Low = [TaskRisks.Low];
    private static readonly IReadOnlyList<string> Medium = [TaskRisks.Medium];
    private static readonly IReadOnlyList<string> High = [TaskRisks.High];

    private const string NoChange = "Investigação não altera o projeto: não há mudança a planejar, validar, testar nem entregar.";

    private static StepApplicability Dismiss(IReadOnlyList<string>? kinds, IReadOnlyList<string>? risks, string reason) => new(kinds, risks, Applicability.Dismissed, reason);

    private static StepApplicability Optional(IReadOnlyList<string>? kinds, IReadOnlyList<string>? risks, string reason) => new(kinds, risks, Applicability.Optional, reason);

    private static StepApplicability Require(IReadOnlyList<string>? kinds, IReadOnlyList<string>? risks, string reason) => new(kinds, risks, Applicability.Required, reason);

    private static readonly IReadOnlyList<ApprovalCheck> None = [];

    /// <summary>Os 16 passos, na ordem do ciclo.</summary>
    public static readonly IReadOnlyList<StepDefinition> All =
    [
        new(StepIds.Intake, 1, "Entrada da tarefa", StepOwners.Engine, [], ArtifactKinds.TicketSnapshot,
            "O item foi lido por inteiro (descrição, anexos e campos) e o retrato dele tem hash.", None, []),

        new(StepIds.Context, 2, "Contexto do projeto", StepOwners.Engine, [ArtifactKinds.TicketSnapshot], ArtifactKinds.ContextPackage,
            "Um pacote de contexto foi entregue para esta tarefa, com o que entrou e o que ficou de fora.", None, []),

        new(StepIds.Feasibility, 3, "Viabilidade", StepOwners.Agent, [ArtifactKinds.ContextPackage], ArtifactKinds.FeasibilityAssessment,
            "O agente disse se a tarefa é viável com o que o projeto já tem, e o que falta se não for.", None,
            [
                Optional(Investigation, null, "Investigação não propõe mudança: a viabilidade é opcional."),
                Optional(Bugfix, Low, "Correção pequena: a viabilidade é opcional."),
            ]),

        new(StepIds.Knowledge, 4, "Conhecimento aprovado", StepOwners.Engine, [ArtifactKinds.ContextPackage], ArtifactKinds.KnowledgeRefs,
            "As decisões e o conhecimento aprovado que cobrem a área foram consultados e ficaram referenciados.", None, []),

        new(StepIds.Impact, 5, "Impacto", StepOwners.Engine, [ArtifactKinds.ContextPackage], ArtifactKinds.ImpactMap,
            "O mapa do que a mudança toca (arquivos, módulos, contratos) foi calculado.", None,
            [
                Optional(Investigation, null, "Investigação não altera nada: o impacto é opcional."),
                Optional(Bugfix, Low, "Correção pequena: o impacto é opcional."),
            ]),

        new(StepIds.Risk, 6, "Risco", StepOwners.Engine, [ArtifactKinds.TicketSnapshot, ArtifactKinds.ImpactMap], ArtifactKinds.RiskAssessment,
            "O tipo e o risco da tarefa foram avaliados (o brief do Boot) e o risco ficou registrado.", None,
            [
                Optional(Investigation, null, "Investigação não altera nada: a avaliação de risco é opcional."),
                Optional(null, Low, "Risco baixo: a avaliação de risco é opcional."),
            ]),

        new(StepIds.TechPlan, 7, "Plano técnico", StepOwners.Agent,
            [ArtifactKinds.ContextPackage, ArtifactKinds.ImpactMap, ArtifactKinds.RiskAssessment], ArtifactKinds.TechnicalPlan,
            "O plano técnico existe, com os passos e os arquivos que cada um toca, e tem hash.", None,
            [
                Dismiss(Investigation, null, NoChange),
                Optional(Bugfix, Low, "Correção pequena: o plano técnico é opcional."),
            ]),

        new(StepIds.PlanValidation, 8, "Validação do plano", StepOwners.Person, [ArtifactKinds.TechnicalPlan], ArtifactKinds.PlanApproval,
            "Uma pessoa aprovou o plano, ligado ao hash do que ela viu.",
            [new ApprovalCheck(FactKeys.Decision, ["approved"], "A aprovação precisa ser do plano (decision=approved).")],
            [
                Dismiss(Investigation, null, NoChange),
                Require(Security, null, "Mudança de segurança sempre passa pela validação do plano."),
                Dismiss(null, Low, "Risco baixo: o plano não passa por validação separada."),
                Optional(null, Medium, "Risco médio: a validação do plano é opcional."),
            ]),

        new(StepIds.Workspace, 9, "Ambiente da tarefa", StepOwners.Engine, [ArtifactKinds.TechnicalPlan, ArtifactKinds.PlanApproval], ArtifactKinds.TaskEnvironment,
            "A branch e a worktree isoladas da tarefa existem e estão ligadas só a ela.", None,
            [Dismiss(Investigation, null, NoChange)]),

        new(StepIds.Implementation, 10, "Implementação", StepOwners.Agent, [ArtifactKinds.TaskEnvironment], ArtifactKinds.ChangeSet,
            "A mudança foi feita na worktree da tarefa e o commit (ou o diff) tem hash.", None,
            [Dismiss(Investigation, null, NoChange)]),

        new(StepIds.Tests, 11, "Testes", StepOwners.Agent, [ArtifactKinds.ChangeSet], ArtifactKinds.TestReport,
            "Os testes rodaram sobre a mudança e passaram.",
            [new ApprovalCheck(FactKeys.Result, ["passed"], "O resultado dos testes precisa ser result=passed.")],
            [Dismiss(Investigation, null, NoChange)]),

        new(StepIds.CodeReview, 12, "Revisão de código", StepOwners.Engine, [ArtifactKinds.ChangeSet], ArtifactKinds.ReviewReport,
            "Uma revisão da Qualidade leu a mudança desta tarefa e ficou gravada.", None,
            [Dismiss(Investigation, null, NoChange)]),

        new(StepIds.Judges, 13, "Juízes", StepOwners.Engine, [ArtifactKinds.ReviewReport], ArtifactKinds.JudgeVerdict,
            "Os juízes independentes da revisão opinaram e o parecer ficou registrado.", None,
            [
                Dismiss(Investigation, null, NoChange),
                Require(Security, null, "Mudança de segurança sempre passa pelos juízes."),
                Dismiss(null, Low, "Risco baixo: os juízes são dispensados."),
                Optional(null, Medium, "Risco médio: os juízes são opcionais."),
            ]),

        new(StepIds.Evals, 14, "Evals", StepOwners.Engine, [ArtifactKinds.ChangeSet], ArtifactKinds.EvalReport,
            "Os evals do projeto rodaram sobre a mudança e passaram.",
            [new ApprovalCheck(FactKeys.Result, ["passed"], "O resultado dos evals precisa ser result=passed.")],
            [
                Dismiss(Investigation, null, NoChange),
                Require(Security, null, "Mudança de segurança sempre roda os evals."),
                Dismiss(null, Low, "Risco baixo: os evals são dispensados."),
                Optional(null, Medium, "Risco médio: os evals são opcionais."),
            ]),

        new(StepIds.Evidence, 15, "Consolidação das evidências", StepOwners.Engine,
            [ArtifactKinds.ReviewReport, ArtifactKinds.TestReport, ArtifactKinds.JudgeVerdict, ArtifactKinds.EvalReport], ArtifactKinds.DeliveryEvaluation,
            "A avaliação da entrega foi calculada e nenhum gate bloqueante reprovou.",
            [new ApprovalCheck(FactKeys.Gates, ["passed"], "Os gates da entrega precisam estar passed: blocked ou needs_input seguram o passo.")],
            [Dismiss(Investigation, null, NoChange)]),

        new(StepIds.PullRequest, 16, "Preparo do pull request", StepOwners.Agent, [ArtifactKinds.DeliveryEvaluation], ArtifactKinds.PullRequest,
            "O pull request existe, está ligado a esta tarefa e a nenhuma outra.", None,
            [Dismiss(Investigation, null, NoChange)]),
    ];

    private static readonly IReadOnlyDictionary<string, StepDefinition> ById = All.ToDictionary(step => step.Id, StringComparer.Ordinal);

    private static readonly IReadOnlyDictionary<string, StepDefinition> ByOutput = All.ToDictionary(step => step.Output, StringComparer.Ordinal);

    public static StepDefinition? Find(string? id) => id is not null && ById.TryGetValue(id, out var step) ? step : null;

    /// <summary>O passo que produz o tipo de artefato; todo tipo do vocabulário tem exatamente um produtor.</summary>
    public static StepDefinition? ProducerOf(string kind) => ByOutput.GetValueOrDefault(kind);

    public static (string Level, string Reason) Resolve(StepDefinition step, string kind, string risk)
    {
        foreach (var rule in step.Rules)
        {
            if (rule.Kinds is not null && !rule.Kinds.Contains(kind, StringComparer.Ordinal)) continue;
            if (rule.Risks is not null && !rule.Risks.Contains(risk, StringComparer.Ordinal)) continue;
            return (rule.Level, rule.Reason);
        }
        return (Applicability.Required, "Passo obrigatório do ciclo.");
    }
}
