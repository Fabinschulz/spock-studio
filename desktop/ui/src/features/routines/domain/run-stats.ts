import type { RunItem } from '@/shared/schema';

export type RoutineRunStats = {
  total: number;
  completed: number;
  failed: number;
  origins: Record<string, number>;
};

export function computeRunStats(runs: readonly RunItem[]): RoutineRunStats {
  const origins: Record<string, number> = {};
  let completed = 0;
  let failed = 0;
  for (const run of runs) {
    const origin = run.triggerDetail || run.trigger || 'manual';
    origins[origin] = (origins[origin] ?? 0) + 1;
    if (run.state.startsWith('completed')) completed += 1;
    if (run.state === 'failed') failed += 1;
  }
  return { total: runs.length, completed, failed, origins };
}
