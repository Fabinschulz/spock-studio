import { KIND_LABEL, type HubEntry, type HubKind } from './hub-entry';

export type StatusFilter = 'all' | 'attention' | 'connected' | 'available';

export interface HubFilters {
  query: string;
  status: StatusFilter;
  kind: HubKind | 'all';
}

export const NO_FILTERS: HubFilters = { query: '', status: 'all', kind: 'all' };

export const STATUS_FILTERS: readonly { id: StatusFilter; label: string }[] = [
  { id: 'all', label: 'Todas' },
  { id: 'attention', label: 'Precisam de atenção' },
  { id: 'connected', label: 'Conectadas' },
  { id: 'available', label: 'Disponíveis' }
];

/** Sem acento e sem caixa: quem escreve "nuvem" ou "Nuvem" ou "git hub" nem sempre acerta o acento. */
function normalize(text: string): string {
  return text
    .normalize('NFD')
    .replace(/\p{Diacritic}/gu, '')
    .toLowerCase();
}

export type StatusBucket = Exclude<StatusFilter, 'all'>;

export function bucketOf(entry: HubEntry): StatusBucket {
  if (entry.health === 'available') return 'available';
  if (entry.health === 'attention') return 'attention';
  return 'connected';
}

function matchesQuery(entry: HubEntry, query: string): boolean {
  const needle = normalize(query.trim());
  if (needle === '') return true;
  return normalize(`${entry.name} ${entry.detail} ${KIND_LABEL[entry.kind]} ${entry.statusLabel}`).includes(needle);
}

/** O tipo e a busca valem para os números dos chips de estado: eles dizem quantas haveria se a pessoa os escolhesse. */
export function applyScope(entries: readonly HubEntry[], filters: Pick<HubFilters, 'query' | 'kind'>): HubEntry[] {
  return entries.filter(
    (entry) => (filters.kind === 'all' || entry.kind === filters.kind) && matchesQuery(entry, filters.query)
  );
}

export function applyFilters(entries: readonly HubEntry[], filters: HubFilters): HubEntry[] {
  return applyScope(entries, filters).filter((entry) => filters.status === 'all' || bucketOf(entry) === filters.status);
}

export function countByStatus(entries: readonly HubEntry[]): Record<StatusFilter, number> {
  const counts: Record<StatusFilter, number> = { all: entries.length, attention: 0, connected: 0, available: 0 };
  for (const entry of entries) counts[bucketOf(entry)] += 1;
  return counts;
}

export function countByKind(entries: readonly HubEntry[]): Record<HubKind | 'all', number> {
  const counts: Record<HubKind | 'all', number> = { all: entries.length, service: 0, cloud: 0, model: 0 };
  for (const entry of entries) counts[entry.kind] += 1;
  return counts;
}

export interface HubGroup {
  id: StatusBucket;
  title: string;
  entries: HubEntry[];
}

const GROUP_TITLE: Record<StatusBucket, string> = {
  attention: 'Precisam de atenção',
  connected: 'Conectadas',
  available: 'Disponíveis para conectar'
};

/** Uma frase sob o título do grupo: contexto sem repetir o que o cartão já diz. */
export const GROUP_BLURB: Record<StatusBucket, string> = {
  attention: 'Conexões que falharam ou pedem uma ação sua.',
  connected: 'Prontas para o Spock usar neste computador.',
  available: 'Ferramentas, nuvem e modelos ainda sem credencial.'
};

/** Meta do cabeçalho: total do catálogo + atenção, sem parágrafo. */
export function formatHubMeta(total: number, attention: number): string {
  const base = total === 1 ? '1 disponível' : `${total} disponíveis`;
  if (attention === 0) return base;
  return attention === 1 ? `${base} · 1 precisa de atenção` : `${base} · ${attention} precisam de atenção`;
}

/** A ordem é a da urgência: o que pede uma ação vem antes do que está bem, e o que ainda não foi conectado fica por último. */
export function groupEntries(entries: readonly HubEntry[]): HubGroup[] {
  return (['attention', 'connected', 'available'] as const)
    .map((id) => ({ id, title: GROUP_TITLE[id], entries: entries.filter((entry) => bucketOf(entry) === id) }))
    .filter((group) => group.entries.length > 0);
}
