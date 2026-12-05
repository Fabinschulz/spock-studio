import { readPreference, writePreference } from '@/shared/utils';

export interface SavedQuery {
  name: string;
  sql: string;
}

const MAX_SAVED = 30;
const key = (projectId: string) => `spock.savedQueries.${projectId}`;

export function readSavedQueries(projectId: string): SavedQuery[] {
  try {
    const parsed = JSON.parse(readPreference(key(projectId)) ?? '[]') as unknown;
    if (!Array.isArray(parsed)) return [];
    return parsed.filter(
      (entry): entry is SavedQuery =>
        typeof entry === 'object' &&
        entry !== null &&
        typeof (entry as SavedQuery).name === 'string' &&
        typeof (entry as SavedQuery).sql === 'string'
    );
  } catch {
    return [];
  }
}

export function writeSavedQueries(projectId: string, queries: readonly SavedQuery[]): void {
  writePreference(key(projectId), JSON.stringify(queries));
}

/** Mesmo nome substitui a consulta antiga; a mais nova fica no topo. Nome ou SQL vazios não entram. */
export function saveQuery(queries: readonly SavedQuery[], name: string, sql: string): SavedQuery[] {
  const entry = { name: name.trim(), sql: sql.trim() };
  if (!entry.name || !entry.sql) return [...queries];
  return [entry, ...queries.filter((saved) => saved.name !== entry.name)].slice(0, MAX_SAVED);
}

export function removeQuery(queries: readonly SavedQuery[], name: string): SavedQuery[] {
  return queries.filter((saved) => saved.name !== name);
}
