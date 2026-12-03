import type { CatalogEntry } from '@/shared/schema';

export function formatCatalogMeta(total: number, applied: boolean | null): string {
  if (total === 0) return 'Nenhuma capacidade';
  if (applied === false) return `${total} no catálogo · Harness não aplicado`;
  if (applied === true) return `${total} capacidades`;
  return `${total} no catálogo`;
}

export function formatDatabasesMeta(count: number): string {
  if (count === 0) return 'Nenhum banco';
  return `${count} ${count === 1 ? 'banco' : 'bancos'}`;
}

/** Busca por título/descrição e filtro opcional por tipo (kind). */
export function filterCatalogEntries(
  entries: readonly CatalogEntry[],
  query: string,
  kind: string | 'all'
): CatalogEntry[] {
  const needle = query.trim().toLocaleLowerCase('pt-BR');
  return entries.filter((entry) => {
    if (kind !== 'all' && entry.sheet.kind !== kind) return false;
    if (!needle) return true;
    const hay = `${entry.sheet.title} ${entry.sheet.whatItDoes}`.toLocaleLowerCase('pt-BR');
    return hay.includes(needle);
  });
}

export function countCatalogByKind(
  entries: readonly CatalogEntry[],
  query: string
): Record<string, number> {
  const filtered = filterCatalogEntries(entries, query, 'all');
  const counts: Record<string, number> = { all: filtered.length };
  for (const entry of filtered) {
    counts[entry.sheet.kind] = (counts[entry.sheet.kind] ?? 0) + 1;
  }
  return counts;
}
