namespace Mariliz.Application.Permissions;

// Fica na pasta de dados do Spock, não no projeto: o agente que propõe a ação não cria a regra que a dispensa.
public interface IPermissionRuleStore
{
    // Todas as regras do projeto, ativas e revogadas. Uma falha de leitura sobe: quem decide trata como "sem regra".
    IReadOnlyList<PermissionRule> List(string projectId);

    // Devolve a regra ativa de mesmo tipo e escopo, se já existir; senão grava a candidata. Created diz qual dos dois.
    (PermissionRule Rule, bool Created) Activate(PermissionRule candidate);

    // Nulo quando a regra não existe ou já estava revogada.
    PermissionRule? Revoke(string projectId, string ruleId, DateTimeOffset at);
}
