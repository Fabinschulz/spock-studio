import type { CatalogEntry } from '@/shared/schema';

import { matchesStack, type StackChoice } from './catalog-stacks';

export function formatCatalogMeta(total: number, applied: boolean | null): string {
  if (total === 0) return 'Nenhuma capacidade';
  if (applied === false) return `${total} no catálogo · Harness não aplicado`;
  if (applied === true) return `${total} capacidades`;
  return `${total} no catálogo`;
}

/** Busca por título/descrição e filtros opcionais por tipo (kind) e por stack. */
export function filterCatalogEntries(
  entries: readonly CatalogEntry[],
  query: string,
  kind: string | 'all',
  stack: StackChoice = 'all'
): CatalogEntry[] {
  const needle = query.trim().toLocaleLowerCase('pt-BR');
  return entries.filter((entry) => {
    if (kind !== 'all' && entry.sheet.kind !== kind) return false;
    if (!matchesStack(entry, stack)) return false;
    if (!needle) return true;
    const hay = `${entry.sheet.title} ${entry.sheet.whatItDoes}`.toLocaleLowerCase('pt-BR');
    return hay.includes(needle);
  });
}

export interface CatalogSummary {
  total: number;
  applied: number;
  /** Aplicados cujos arquivos foram editados à mão. */
  modified: number;
  notApplied: number;
  excluded: number;
}

/** As contagens do cabeçalho, só a partir de presença e estado que o motor devolve. */
export function summarizeCatalog(entries: readonly CatalogEntry[]): CatalogSummary {
  const count = (test: (entry: CatalogEntry) => boolean) => entries.filter(test).length;
  return {
    total: entries.length,
    applied: count((entry) => entry.presence === 'applied'),
    modified: count((entry) => entry.presence === 'applied' && entry.state === 'modified'),
    notApplied: count((entry) => entry.presence === 'not_applied'),
    excluded: count((entry) => entry.presence === 'excluded')
  };
}

export function countCatalogByKind(
  entries: readonly CatalogEntry[],
  query: string,
  stack: StackChoice = 'all'
): Record<string, number> {
  const filtered = filterCatalogEntries(entries, query, 'all', stack);
  const counts: Record<string, number> = { all: filtered.length };
  for (const entry of filtered) {
    counts[entry.sheet.kind] = (counts[entry.sheet.kind] ?? 0) + 1;
  }
  return counts;
}
