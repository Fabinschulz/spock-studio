import type { PermissionRuleUses } from '@/shared/schema';
import { formatEngineDate } from '@/shared/utils';

/** O motor decide o que pode virar regra e manda `kind` e `scope` como texto: uma classe nova aparece como veio até ganhar frase. */
const RULE_LABEL: Record<string, string> = {
  'file.write:decision-record': 'Registrar a decisão de arquitetura em um arquivo novo do projeto'
};

export function permissionRuleLabel(rule: { kind: string; scope: string }): string {
  return RULE_LABEL[`${rule.kind}:${rule.scope}`] ?? `${rule.kind} (${rule.scope})`;
}

/** Linha própria sob o título: sem data não há linha, e não há separador à frente de um trecho que abre a linha. */
export function permissionRuleCreatedLabel(createdAt: string | null | undefined): string | null {
  const value = createdAt?.trim();
  return value ? `Criada ${formatEngineDate(value)}` : null;
}

/** `null` é auditoria que não pôde ser lida: "Sem dado", nunca zero. */
export function permissionRuleUsesLabel(uses: PermissionRuleUses | null): string {
  if (uses === null) return 'Sem dado';
  if (uses.approvals === 0) return 'Nenhum uso registrado';
  const count = `${uses.approvals} ${uses.approvals === 1 ? 'uso' : 'usos'}`;
  return uses.lastUsedAt ? `${count} · último em ${formatEngineDate(uses.lastUsedAt)}` : count;
}

export function permissionRuleSkippedLabel(uses: PermissionRuleUses | null): string | null {
  if (uses === null || uses.skipped <= 0) return null;
  const count = uses.skipped === 1 ? '1 ação pulada' : `${uses.skipped} ações puladas`;
  return `${count} porque a regra foi revogada antes de executar`;
}

/** A contagem sai da auditoria, que pode não ter tudo: nunca é dita como total. */
export function permissionRuleCoverageLabel(usesSince: string | null, usesComplete: boolean): string | null {
  if (usesSince === null) return null;
  const since = `Usos contados desde ${formatEngineDate(usesSince)}`;
  return usesComplete ? `${since}.` : `${since}: a auditoria guarda só os registros mais recentes.`;
}
