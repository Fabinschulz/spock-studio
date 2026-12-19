import { pathTo } from '@/shared/routing';
import { RUN_KINDS, RUN_STATES } from '@/shared/schema';
import { runKindLabel, runStateLabel } from '@/shared/utils';

import { EFFECT_LABEL, EFFECT_ORDER, type RunEffect } from './run-effect';
import { KIND_GROUP_LABEL, kindsOfGroup, type RunKindGroup } from './run-kinds';

/** "Sem filtro". */
export const ALL = 'all';
export type All = typeof ALL;

export type RunPeriod = All | 'today' | 'week' | 'month';
export type RunSortColumn = 'state' | 'what' | 'when' | 'duration' | 'effect' | 'tokens';
export type SortDirection = 'asc' | 'desc';
export type RunsLayout = 'list' | 'board';

export const PERIOD_LABEL: Record<Exclude<RunPeriod, All>, string> = {
  today: 'Hoje',
  week: 'Últimos 7 dias',
  month: 'Últimos 30 dias'
};

export interface RunsView {
  layout: RunsLayout;
  period: RunPeriod;
  group: RunKindGroup | All;
  kind: string;
  state: string;
  effect: RunEffect | All;
  query: string;
  onlyProject: boolean;
  sort: RunSortColumn;
  direction: SortDirection;
}

export const DEFAULT_VIEW: RunsView = {
  layout: 'list',
  period: ALL,
  group: ALL,
  kind: ALL,
  state: ALL,
  effect: ALL,
  query: '',
  onlyProject: false,
  sort: 'when',
  direction: 'desc'
};

/** O que "Limpar" desfaz: os filtros. A forma da lista (quadro e ordem) é escolha de quem olha, não filtro. */
export const NO_FILTERS: Partial<RunsView> = {
  period: ALL,
  group: ALL,
  kind: ALL,
  state: ALL,
  effect: ALL,
  query: '',
  onlyProject: false
};

/** Tempo e números primeiro: o que a pessoa quer ver do mais novo/maior para o menor; texto, de A a Z. */
const DESCENDING_FIRST: readonly RunSortColumn[] = ['when', 'duration', 'tokens'];

export const defaultDirection = (column: RunSortColumn): SortDirection =>
  DESCENDING_FIRST.includes(column) ? 'desc' : 'asc';

/** Clicar de novo na coluna ordenada inverte; clicar em outra começa pela direção natural dela. */
export function nextSort(view: Pick<RunsView, 'sort' | 'direction'>, column: RunSortColumn) {
  if (view.sort !== column) return { sort: column, direction: defaultDirection(column) };
  return { sort: column, direction: view.direction === 'asc' ? ('desc' as const) : ('asc' as const) };
}

const oneOf = <T extends string>(value: string | null, options: readonly T[], fallback: T): T =>
  options.includes(value as T) ? (value as T) : fallback;

/** Um tipo fora do grupo escolhido não pode ficar valendo: a lista nunca viria. */
export function withConsistentKind(view: RunsView): RunsView {
  if (view.kind === ALL || view.group === ALL) return view;
  return (kindsOfGroup(view.group) as readonly string[]).includes(view.kind) ? view : { ...view, kind: ALL };
}

/** Nomes curtos na URL: voltar de uma execução devolve a mesma lista, com os mesmos filtros e a mesma ordem. */
const PARAM: Record<keyof RunsView, string> = {
  layout: 'vista',
  period: 'periodo',
  group: 'grupo',
  kind: 'tipo',
  state: 'estado',
  effect: 'efeito',
  query: 'busca',
  onlyProject: 'projeto',
  sort: 'ordem',
  direction: 'sentido'
};

export function readRunsView(params: URLSearchParams): RunsView {
  return withConsistentKind({
    layout: oneOf(params.get(PARAM.layout), ['list', 'board'] as const, DEFAULT_VIEW.layout),
    period: oneOf(params.get(PARAM.period), [ALL, 'today', 'week', 'month'] as const, ALL),
    group: oneOf(params.get(PARAM.group), [ALL, 'requests', 'settings'] as const, ALL),
    kind: oneOf(params.get(PARAM.kind), [ALL, ...RUN_KINDS], ALL),
    state: oneOf(params.get(PARAM.state), [ALL, ...RUN_STATES], ALL),
    effect: oneOf(params.get(PARAM.effect), [ALL, ...EFFECT_ORDER], ALL),
    query: params.get(PARAM.query) ?? '',
    onlyProject: params.get(PARAM.onlyProject) === '1',
    sort: oneOf(
      params.get(PARAM.sort),
      ['state', 'what', 'when', 'duration', 'effect', 'tokens'] as const,
      DEFAULT_VIEW.sort
    ),
    direction: oneOf(params.get(PARAM.direction), ['asc', 'desc'] as const, DEFAULT_VIEW.direction)
  });
}

/** Só o que difere do padrão vai para a URL. */
export function writeRunsView(view: RunsView): URLSearchParams {
  const params = new URLSearchParams();
  for (const key of Object.keys(PARAM) as (keyof RunsView)[]) {
    const value = view[key];
    if (value === DEFAULT_VIEW[key]) continue;
    params.set(PARAM[key], typeof value === 'boolean' ? '1' : value);
  }
  return params;
}

/** O caminho da Central já filtrado no projeto aberto; escrito pelo mesmo `writeRunsView` que `readRunsView` lê. */
export const runsPathForProject = (): string =>
  `${pathTo('runs')}?${writeRunsView({ ...DEFAULT_VIEW, onlyProject: true }).toString()}`;

/** Os tipos que o motor deve devolver: o escolhido, ou os do grupo, ou todos (lista vazia). */
export function kindsToRead(view: Pick<RunsView, 'kind' | 'group'>): string[] {
  if (view.kind !== ALL) return [view.kind];
  if (view.group !== ALL) return [...kindsOfGroup(view.group)];
  return [];
}

export type FilterKey = 'period' | 'group' | 'kind' | 'state' | 'effect' | 'query' | 'project';

export interface ActiveFilter {
  key: FilterKey;
  label: string;
  /** O que desfaz só este filtro. */
  clear: Partial<RunsView>;
}

/** Um chip por filtro em vigor; o grupo some quando um tipo dele já foi escolhido, porque o tipo diz mais. */
export function activeFilters(view: RunsView, projectName: string | null): ActiveFilter[] {
  const filters: ActiveFilter[] = [];
  if (view.period !== ALL) filters.push({ key: 'period', label: PERIOD_LABEL[view.period], clear: { period: ALL } });
  if (view.kind !== ALL) filters.push({ key: 'kind', label: runKindLabel(view.kind), clear: { kind: ALL } });
  else if (view.group !== ALL)
    filters.push({ key: 'group', label: KIND_GROUP_LABEL[view.group], clear: { group: ALL } });
  if (view.state !== ALL) filters.push({ key: 'state', label: runStateLabel(view.state), clear: { state: ALL } });
  if (view.effect !== ALL) filters.push({ key: 'effect', label: EFFECT_LABEL[view.effect], clear: { effect: ALL } });
  if (view.query.trim() !== '')
    filters.push({ key: 'query', label: `Busca: “${view.query.trim()}”`, clear: { query: '' } });
  if (view.onlyProject && projectName !== null)
    filters.push({ key: 'project', label: `Só ${projectName}`, clear: { onlyProject: false } });
  return filters;
}

/** Muda quando um filtro muda, e só então: quem guarda estado por filtro (o teto da lista) recomeça por aqui. */
export const filterSignature = (view: RunsView): string =>
  [view.period, view.group, view.kind, view.state, view.effect, view.query, view.onlyProject].join('|');
