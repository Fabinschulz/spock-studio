import type { RunItem } from '@/shared/schema';

import { groupOfKind } from './run-kinds';
import { runEffect } from './run-effect';
import { matchesRun } from './run-failure';
import { startOfToday } from './run-time';
import { ALL, type RunPeriod, type RunsView } from './runs-view';

const DAY = 86_400_000;

/** Desde quando vale o período; nulo, sem limite. */
export function periodStart(period: RunPeriod, now: number): number | null {
  switch (period) {
    case 'today':
      return startOfToday(now);
    case 'week':
      return now - 7 * DAY;
    case 'month':
      return now - 30 * DAY;
    default:
      return null;
  }
}

type Criteria = Pick<RunsView, 'period' | 'group' | 'kind' | 'state' | 'effect' | 'query'>;

/**
 * Todos os filtros juntos, só sobre o que a tela já leu. O motor já devolve só o tipo e o estado pedidos; refazer aqui
 * mantém a regra num lugar só e não custa nada. `now` existe para o teste fixar o relógio.
 */
export function filterRuns(runs: readonly RunItem[], criteria: Criteria, now: number): RunItem[] {
  const since = periodStart(criteria.period, now);
  return runs.filter((run) => {
    if (criteria.kind !== ALL && run.kind !== criteria.kind) return false;
    if (criteria.group !== ALL && groupOfKind(run.kind) !== criteria.group) return false;
    if (criteria.state !== ALL && run.state !== criteria.state) return false;
    if (criteria.effect !== ALL && runEffect(run) !== criteria.effect) return false;
    if (since !== null) {
      const startedAt = Date.parse(run.startedAt);
      if (Number.isNaN(startedAt) || startedAt < since) return false;
    }
    return matchesRun(run, criteria.query);
  });
}

/** Os filtros que só existem aqui (o motor não os conhece): as execuções ainda não carregadas não passam por eles. */
export const hasLocalFilter = (criteria: Pick<Criteria, 'period' | 'effect' | 'query'>): boolean =>
  criteria.period !== ALL || criteria.effect !== ALL || criteria.query.trim() !== '';
