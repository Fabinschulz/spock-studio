/**
 * Códigos estáveis de omissão do pacote de contexto (`budget`, `ide_closed`, …): o mesmo vocabulário do motor e do MCP.
 * O texto em português é só para a tela; o código é o que importa para telemetria.
 */

export const OMISSION_LABEL: Readonly<Record<string, string>> = {
  budget: 'orçamento',
  limit: 'limite do foco',
  duplicate: 'duplicado',
  ide_closed: 'fonte fechada à IDE',
  outside_role: 'fora do papel',
  withheld: 'fora das regras de conhecimento'
};

export function omissionLabel(code: string): string {
  return OMISSION_LABEL[code] ?? code;
}

/** O motivo como título de um grupo ("Passou do orçamento (2)"): diz o que aconteceu com o item, não só a causa. */
const OMISSION_HEADLINE: Readonly<Record<string, string>> = {
  budget: 'Passou do orçamento',
  limit: 'Passou do limite do foco',
  duplicate: 'Duplicado',
  ide_closed: 'Fonte fechada à IDE',
  outside_role: 'Fora do papel',
  withheld: 'Fora das regras de conhecimento'
};

export function omissionHeadline(code: string): string {
  return OMISSION_HEADLINE[code] ?? code;
}

/** Conta por código: "orçamento (2), fonte fechada à IDE". */
export function summarizeOmissionCodes(items: readonly { code: string }[]): string | null {
  if (items.length === 0) return null;
  const counts = new Map<string, number>();
  for (const item of items) counts.set(item.code, (counts.get(item.code) ?? 0) + 1);
  return [...counts.entries()]
    .map(([code, n]) => (n > 1 ? `${omissionLabel(code)} (${n})` : omissionLabel(code)))
    .join(', ');
}

/**
 * Motivo no formato `code: texto` (como em `ContextSelection.Of` para skipped): devolve o código conhecido, senão null.
 */
export function codeFromReason(reason: string | null | undefined): string | null {
  if (!reason) return null;
  const match = /^([a-z_]+):\s*/.exec(reason);
  const code = match?.[1];
  if (!code) return null;
  return code in OMISSION_LABEL ? code : null;
}
