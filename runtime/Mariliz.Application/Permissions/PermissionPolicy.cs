using Mariliz.Application.Execution;
using Mariliz.Application.Workflows;

namespace Mariliz.Application.Permissions;

// A lista do que pode ser "sempre permitido" é código, não dado: o enum do schema de approval.required tem outros tipos
// (command.run, dependency.install...) que o motor não executa e nunca podem ser dispensados de aprovação. Um tipo novo
// não herda permissão por entrar no enum; precisa entrar aqui, com o escopo que o motor sabe calcular.
internal static class PermissionPolicy
{
    public const int CurrentVersion = 1;

    // Arquivo novo de registro de decisão, no alvo que só o motor escolhe (ActionGovernance.IsDecisionTarget).
    public const string DecisionRecordScope = "decision-record";

    private static readonly IReadOnlyList<(string Kind, string Scope)> AlwaysAllowable = [(ActionGovernance.FileWrite, DecisionRecordScope)];

    public static string? ScopeFor(string kind) => AlwaysAllowable.Where(item => item.Kind == kind).Select(item => item.Scope).FirstOrDefault();

    // O escopo da ação é do alvo que o motor gravou no diário, nunca do que o agente ou o cliente disseram.
    public static string? ScopeOf(JournalAction action) =>
        action.Kind == ActionGovernance.FileWrite && ActionGovernance.IsDecisionTarget(action.Target) ? DecisionRecordScope : null;

    // O que está no arquivo de regras vale só se ainda for permitido: uma linha editada com outro tipo ou versão é ignorada.
    public static bool Applies(PermissionRule rule) =>
        rule.IsActive && rule.PolicyVersion == CurrentVersion && ScopeFor(rule.Kind) is { } scope && scope == rule.Scope;
}
