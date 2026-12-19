using System.Text.Json.Serialization;

namespace Mariliz.Application.Permissions;

/// <param name="Kind">O tipo da ação (ActionGovernance.FileWrite).</param>
/// <param name="Scope">A classe do alvo, calculada pelo motor (PermissionPolicy.DecisionRecordScope); nunca vem do cliente.</param>
/// <param name="PolicyVersion">Se a natureza do tipo mudar um dia, subir a versão da política invalida as regras antigas.</param>
public sealed record PermissionRule(
    string Id, string ProjectId, string Kind, string Scope, int PolicyVersion, DateTimeOffset CreatedAt, DateTimeOffset? RevokedAt)
{
    [JsonIgnore]
    public bool IsActive => RevokedAt is null;
}

/// <param name="Uses">Nulo quando a auditoria não pôde ser lida: a tela mostra "Sem dado", nunca zero.</param>
public sealed record PermissionRuleView(PermissionRule Rule, PermissionRuleUsage? Uses);

/// <param name="UsesSince">De quando vem a contagem de uso (o registro mais antigo lido).</param>
/// <param name="UsesComplete">Falso se a auditoria lida não começa no primeiro registro: a contagem vale só desde <paramref name="UsesSince"/>.</param>
public sealed record PermissionRuleListing(IReadOnlyList<PermissionRuleView> Rules, DateTimeOffset? UsesSince, bool UsesComplete);
