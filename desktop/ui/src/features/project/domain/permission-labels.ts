/** O motor decide o que pode virar regra e manda `kind` e `scope` como texto: uma classe nova aparece como veio até ganhar frase. */
const RULE_LABEL: Record<string, string> = {
  'file.write:decision-record': 'Registrar a decisão de arquitetura em um arquivo novo do projeto'
};

export function permissionRuleLabel(rule: { kind: string; scope: string }): string {
  return RULE_LABEL[`${rule.kind}:${rule.scope}`] ?? `${rule.kind} (${rule.scope})`;
}
