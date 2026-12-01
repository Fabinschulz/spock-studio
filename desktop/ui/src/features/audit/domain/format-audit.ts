import type { ProjectAuditCategory, ProjectAuditEntry } from '@/shared/schema';

const labelOf = (categories: readonly ProjectAuditCategory[], id: string) =>
  categories.find((category) => category.id === id)?.label ?? id;

function referenceOf(entry: ProjectAuditEntry): string | null {
  if (entry.source === 'journal' && entry.runId) return `diário da execução ${entry.runId}`;
  if (entry.source === 'audit' && entry.auditLine !== null) return `arquivo de auditoria, linha ${entry.auditLine}`;
  return null;
}

/**
 * A trilha em texto, para guardar ou mandar a quem audita. É o que a tela já mostra: a trilha nunca traz credencial,
 * texto de pedido, título de item nem o texto de uma decisão, então o texto também não.
 */
export function formatAuditTrail(
  entries: readonly ProjectAuditEntry[],
  categories: readonly ProjectAuditCategory[]
): string {
  const lines = entries.map((entry) => {
    const reference = referenceOf(entry);
    return [
      `- ${entry.at} · ${labelOf(categories, entry.category)} · ${entry.title}`,
      entry.detail ? `  ${entry.detail}` : null,
      reference ? `  Origem: ${reference}` : null
    ]
      .filter((line): line is string => line !== null)
      .join('\n');
  });
  return [
    `Trilha de auditoria: ${entries.length} ${entries.length === 1 ? 'entrada' : 'entradas'}, da mais recente à mais antiga.`,
    '',
    ...lines
  ].join('\n');
}
