import type { RunItem } from '@/shared/schema';
import { runKindLabel } from '@/shared/utils';

import { EFFECT_LABEL, runEffect } from './run-effect';
import { displayState } from './run-labels';
import { isRunningRun, runDurationMs } from './run-time';
import type { RunSortColumn, SortDirection } from './runs-view';

type Key = string | number | null;

function keyOf(run: RunItem, column: RunSortColumn, now: number): Key {
  switch (column) {
    case 'state':
      return displayState(run);
    case 'what':
      return `${runKindLabel(run.kind)} ${run.projectName}`;
    case 'when': {
      const ms = Date.parse(run.startedAt);
      return Number.isNaN(ms) ? null : ms;
    }
    case 'duration':
      return runDurationMs(run, now);
    case 'effect': {
      const effect = runEffect(run);
      return effect === null ? null : EFFECT_LABEL[effect];
    }
    case 'tokens':
      return run.tokens;
  }
}

/** Quem não tem o dado vai para o fim nas duas direções: "sem duração" não é a menor duração. */
function compare(a: Key, b: Key, direction: SortDirection): number {
  if (a === null || b === null) return a === b ? 0 : a === null ? 1 : -1;
  const order = typeof a === 'number' && typeof b === 'number' ? a - b : String(a).localeCompare(String(b), 'pt-BR');
  return direction === 'asc' ? order : -order;
}

/**
 * As que estão andando ficam no topo, qualquer que seja a ordem; dentro de cada bloco vale a coluna escolhida. Empates
 * mantêm a ordem em que o motor devolveu (a ordenação do navegador é estável).
 */
export function sortRuns(
  runs: readonly RunItem[],
  sort: { column: RunSortColumn; direction: SortDirection },
  now: number
): RunItem[] {
  const byColumn = (a: RunItem, b: RunItem) =>
    compare(keyOf(a, sort.column, now), keyOf(b, sort.column, now), sort.direction);
  const running = runs.filter(isRunningRun).sort(byColumn);
  const others = runs.filter((run) => !isRunningRun(run)).sort(byColumn);
  return [...running, ...others];
}
