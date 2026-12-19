import runListFixture from '@contracts/fixtures/runs/run-list.json';
import { describe, expect, it } from 'vitest';

import type { RunItem } from '@/shared/schema';

import { MAX_OUTCOME_POINTS, MIN_OUTCOME_RUNS, readOutcomes } from '../../domain/run-outcomes';

const base = runListFixture.runs[0] as RunItem;

const run = (index: number, state: string, extra: Partial<RunItem> = {}): RunItem => ({
  ...base,
  runId: `run-${String(index).padStart(3, '0')}`,
  state,
  interrupted: false,
  startedAt: new Date(Date.UTC(2026, 11, 1, 0, index)).toISOString(),
  ...extra
});

const many = (count: number, state = 'completed') => Array.from({ length: count }, (_, index) => run(index, state));

describe('readOutcomes', () => {
  it('sem execução terminada não há o que mostrar', () => {
    expect(readOutcomes([])).toEqual({ kind: 'none' });
    expect(
      readOutcomes([
        run(1, 'running'),
        run(2, 'awaiting_approval'),
        run(3, 'cancelled'),
        run(4, 'requires_intervention')
      ])
    ).toEqual({ kind: 'none' });
  });

  it('abaixo do mínimo diz quantas faltam e não vira gráfico', () => {
    const reading = readOutcomes(many(MIN_OUTCOME_RUNS - 3));

    expect(reading).toMatchObject({ kind: 'few', closed: MIN_OUTCOME_RUNS - 3, missing: 3 });
  });

  it('com o mínimo vira gráfico, da mais antiga à mais nova, contando cada resultado', () => {
    const runs = [
      ...many(7),
      run(7, 'completed_with_limitations'),
      run(8, 'failed'),
      run(9, 'failed'),
      run(10, 'running')
    ].reverse();

    const reading = readOutcomes(runs);

    expect(reading.kind).toBe('chart');
    if (reading.kind !== 'chart') return;
    expect(reading.closed).toBe(10);
    expect(reading.counts).toEqual({ completed: 7, limited: 1, failed: 2 });
    expect(reading.points[0]?.runId).toBe('run-000');
    expect(reading.points.at(-1)?.runId).toBe('run-009');
  });

  it('uma execução interrompida ou sem data legível não é resultado', () => {
    const runs = [
      ...many(MIN_OUTCOME_RUNS - 1),
      run(50, 'failed', { interrupted: true }),
      run(51, 'failed', { startedAt: 'ontem' })
    ];

    expect(readOutcomes(runs)).toMatchObject({ kind: 'few', closed: MIN_OUTCOME_RUNS - 1 });
  });

  it('mostra só as mais recentes e diz quantas ficaram de fora', () => {
    const reading = readOutcomes(many(MAX_OUTCOME_POINTS + 5));

    expect(reading).toMatchObject({ kind: 'chart', closed: MAX_OUTCOME_POINTS, cut: 5 });
    if (reading.kind === 'chart') expect(reading.points[0]?.runId).toBe('run-005');
  });
});
