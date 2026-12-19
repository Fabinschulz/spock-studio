import { describe, expect, it } from 'vitest';

import type { RunItem } from '@/shared/schema';

import { computeRunStats } from '../../domain/run-stats';

function run(partial: Partial<RunItem> & Pick<RunItem, 'runId' | 'state'>): RunItem {
  return {
    projectId: 'p-1',
    projectName: 'Loja',
    kind: 'routine',
    startedAt: '2026-12-01T00:00:00Z',
    finishedAt: null,
    live: false,
    interrupted: false,
    changesApplied: false,
    reverted: false,
    canRevert: false,
    revertsRunId: null,
    error: null,
    operations: 0,
    pending: 0,
    notApplied: 0,
    tokens: null,
    trigger: 'manual',
    triggerDetail: null,
    routineId: 'rtn-1',
    routineName: 'Resumo',
    ...partial
  };
}

describe('computeRunStats', () => {
  it('conta totais, concluídas, falhas e origens', () => {
    const stats = computeRunStats([
      run({ runId: '1', state: 'completed', trigger: 'manual' }),
      run({ runId: '2', state: 'completed_with_limitations', trigger: 'interval' }),
      run({ runId: '3', state: 'failed', trigger: 'event', triggerDetail: 'sync.finished' }),
      run({ runId: '4', state: 'running', trigger: 'manual' })
    ]);
    expect(stats).toEqual({
      total: 4,
      completed: 2,
      failed: 1,
      origins: { manual: 2, interval: 1, 'sync.finished': 1 }
    });
  });
});
