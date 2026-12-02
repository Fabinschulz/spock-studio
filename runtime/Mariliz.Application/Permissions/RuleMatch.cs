namespace Mariliz.Application.Permissions;

/// <param name="RuleByAction">Cada ação da pausa e a regra que a cobre. Só existe quando todas as ações têm regra.</param>
internal sealed record RuleMatch(IReadOnlyDictionary<string, string> RuleByAction)
{
    public IReadOnlyList<string> ActionIds => [.. RuleByAction.Keys];

    public IReadOnlyList<string> RuleIds => [.. RuleByAction.Values.Distinct(StringComparer.Ordinal)];
}
