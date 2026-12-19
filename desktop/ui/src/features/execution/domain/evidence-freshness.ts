import type { EvidenceFreshness } from '@/shared/schema';

export type { EvidenceFreshness };

/**
 * O hash da evidência é o do arquivo quando o índice o leu, que pode ser anterior à execução. Por isso os textos falam do índice, nunca
 * de "depois da execução".
 */
const LABEL: Record<EvidenceFreshness, string> = {
  current: 'Ainda igual ao que o índice leu',
  changed: 'Mudou depois de indexado',
  missing: 'O arquivo não existe mais',
  unknown: 'Não deu para conferir'
};

/** Documento do motor (`@reference/...`, decisão) não é arquivo do projeto: "não conferido" ali é esperado e não vira aviso. */
function isEngineDocument(filePath: string): boolean {
  return filePath.startsWith('@');
}

/** Sem rótulo para evidência antiga (sem o campo) e para documento do motor que a v1 não confere. */
export function freshnessLabel(freshness: EvidenceFreshness | null, filePath: string): string | null {
  if (freshness === null) return null;
  if (freshness === 'unknown' && isEngineDocument(filePath)) return null;
  return LABEL[freshness];
}

export type ReviewEntry = { filePath: string; freshness: 'changed' | 'missing'; label: string };

/** Um arquivo por linha, mesmo com vários trechos dele na execução. */
export function entriesToReview(
  items: readonly { filePath: string; freshness: EvidenceFreshness | null }[]
): ReviewEntry[] {
  const byPath = new Map<string, ReviewEntry>();
  for (const item of items) {
    if (item.freshness !== 'changed' && item.freshness !== 'missing') continue;
    if (!byPath.has(item.filePath))
      byPath.set(item.filePath, { filePath: item.filePath, freshness: item.freshness, label: LABEL[item.freshness] });
  }
  return [...byPath.values()];
}
