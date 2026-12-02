using Mariliz.Application.Execution;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Permissions;

// Puro: não lê disco nem relógio. Tudo ou nada: uma ação sem regra deixa a pausa inteira para a pessoa, nunca há aprovação parcial automática.
internal static class RuleMatcher
{
    // Pausa sem ações continua manual: não há o que a regra dispense.
    public static RuleMatch? Match(string projectId, IReadOnlyList<JournalAction> actions, IReadOnlyList<PermissionRule> rules)
    {
        if (actions.Count == 0) return null;
        var byAction = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var action in actions)
        {
            if (action.Status != JournalAction.Proposed || RuleFor(projectId, action, rules) is not { } rule) return null;
            byAction[action.Id] = rule.Id;
        }
        return new RuleMatch(byAction);
    }

    // A regra cobre a ação só pelo que o motor calculou: tipo, classe do alvo e a política de escrita do projeto.
    public static PermissionRule? RuleFor(string projectId, JournalAction action, IReadOnlyList<PermissionRule> rules)
    {
        if (PermissionPolicy.ScopeOf(action) is not { } scope) return null;
        if (!PathGuard.TryNormalize(action.Target, out var path, out _) || !ManagedScope.IsWritable(path)) return null;
        return rules.FirstOrDefault(rule =>
            rule.ProjectId == projectId && rule.Kind == action.Kind && rule.Scope == scope && PermissionPolicy.Applies(rule));
    }
}
