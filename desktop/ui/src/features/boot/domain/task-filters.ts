import type { OpenWorkItem } from '@/shared/schema';
import { matchesText } from '@/shared/utils';

import { taskGroupOf, type TaskGroupId } from './open-items';
import { isStale, isUnassigned, priorityLevelOf, taskKindOf, type PriorityLevel, type TaskKind } from './task-insights';

/** Valor de "sem filtro" nos campos de seleção; nenhum nome de pessoa ou chave do provedor chega a ser só um asterisco. */
export const ALL = '*';
export const NO_ASSIGNEE = '@unassigned';

export type PriorityBand = 'high' | 'medium' | 'low' | 'other' | 'none';

export const PRIORITY_BANDS: readonly PriorityBand[] = ['high', 'medium', 'low', 'other', 'none'];

export const PRIORITY_BAND_LABEL: Record<PriorityBand, string> = {
  high: 'Alta',
  medium: 'Média',
  low: 'Baixa',
  other: 'Outra',
  none: 'Sem prioridade'
};

const BAND_OF_LEVEL: Record<PriorityLevel, PriorityBand> = {
  critical: 'high',
  high: 'high',
  medium: 'medium',
  low: 'low',
  unknown: 'other',
  none: 'none'
};

export const priorityBandOf = (item: Pick<OpenWorkItem, 'priority'>): PriorityBand =>
  BAND_OF_LEVEL[priorityLevelOf(item)];

export interface TaskFilters {
  query: string;
  status: TaskGroupId | null;
  kind: TaskKind | null;
  priority: PriorityBand | null;
  assignee: string | null;
  stale: boolean;
  /** Só as tarefas em nome da pessoa conectada; só se oferece quando a fonte diz quem ela é. */
  mine: boolean;
}

export const DEFAULT_FILTERS: TaskFilters = {
  query: '',
  status: null,
  kind: null,
  priority: null,
  assignee: null,
  stale: false,
  mine: false
};

const matchesAssignee = (item: OpenWorkItem, assignee: string) =>
  assignee === NO_ASSIGNEE ? isUnassigned(item) : item.assignees.includes(assignee);

/** `viewers`: como a pessoa conectada aparece como responsável nas fontes (vazio quando não se sabe). */
export const isMine = (item: Pick<OpenWorkItem, 'assignees'>, viewers: readonly string[]): boolean =>
  item.assignees.some((name) => viewers.includes(name));

export function matchesFilters(
  item: OpenWorkItem,
  filters: TaskFilters,
  now: Date,
  viewers: readonly string[] = []
): boolean {
  return (
    matchesText(`${item.key} ${item.title}`, filters.query) &&
    (filters.status === null || taskGroupOf(item) === filters.status) &&
    (filters.kind === null || taskKindOf(item) === filters.kind) &&
    (filters.priority === null || priorityBandOf(item) === filters.priority) &&
    (filters.assignee === null || matchesAssignee(item, filters.assignee)) &&
    (!filters.stale || isStale(item, now)) &&
    (!filters.mine || isMine(item, viewers))
  );
}

/** Um indicador do resumo é um atalho para um filtro: está ligado quando todos os campos dele já valem. */
export const isFilterOn = (filters: TaskFilters, patch: Partial<TaskFilters>): boolean =>
  (Object.keys(patch) as (keyof TaskFilters)[]).every((key) => filters[key] === patch[key]);

export const clearing = (patch: Partial<TaskFilters>): Partial<TaskFilters> =>
  Object.fromEntries(Object.keys(patch).map((key) => [key, DEFAULT_FILTERS[key as keyof TaskFilters]]));

export interface TaskFacets {
  priorities: PriorityBand[];
  assignees: string[];
  hasUnassigned: boolean;
}

/** O que os filtros avançados oferecem: só o que existe na lista, para nenhuma escolha dar resultado vazio de saída. */
export function facetsOf(items: readonly OpenWorkItem[]): TaskFacets {
  const bands = new Set(items.map(priorityBandOf));
  return {
    priorities: PRIORITY_BANDS.filter((band) => bands.has(band)),
    assignees: [...new Set(items.flatMap((item) => item.assignees))].sort((a, b) => a.localeCompare(b)),
    hasUnassigned: items.some(isUnassigned)
  };
}
