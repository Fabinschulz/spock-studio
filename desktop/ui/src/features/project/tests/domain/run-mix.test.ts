import { describe, expect, it } from 'vitest';

import type { RunSummary } from '@/shared/schema';

import { countByState, newestRuns, runsInWindow } from '../../domain/run-mix';

const NOW = Date.parse('2026-12-19T12:00:00Z');
const run = (runId: string, startedAt: string, state = 'completed'): RunSummary => ({
  runId,
  kind: 'apply',
  state,
  startedAt,
  changesApplied: false,
  reverted: false
});

describe('execuções na janela', () => {
  it('conta só as dos últimos 30 dias, até o instante de agora', () => {
    const runs = [
      run('hoje', '2026-12-19T08:00:00Z'),
      run('no-limite', '2026-11-19T12:00:00Z'),
      run('antiga', '2026-11-19T11:59:00Z')
    ];
    expect(runsInWindow(runs, NOW).map((r) => r.runId)).toEqual(['hoje', 'no-limite']);
  });

  it('uma data que não lê fica fora da conta', () => {
    expect(runsInWindow([run('x', 'ontem')], NOW)).toEqual([]);
  });
});

describe('execuções por estado', () => {
  it('só os estados que aparecem, na ordem do ciclo, com um estado novo no fim', () => {
    const runs = [
      run('1', '2026-12-01T00:00:00Z', 'failed'),
      run('2', '2026-12-01T00:00:00Z', 'completed'),
      run('3', '2026-12-01T00:00:00Z', 'completed'),
      run('4', '2026-12-01T00:00:00Z', 'estado_novo')
    ];
    expect(countByState(runs)).toEqual([
      { state: 'completed', count: 2 },
      { state: 'failed', count: 1 },
      { state: 'estado_novo', count: 1 }
    ]);
  });

  it('sem execuções, não há estados', () => {
    expect(countByState([])).toEqual([]);
  });
});

describe('execuções mais novas', () => {
  it('as mais novas primeiro, com teto, e as sem data legível por último', () => {
    const runs = [
      run('velha', '2026-10-01T00:00:00Z'),
      run('sem-data', 'ontem'),
      run('nova', '2026-12-18T00:00:00Z'),
      run('meio', '2026-11-01T00:00:00Z')
    ];
    expect(newestRuns(runs).map((r) => r.runId)).toEqual(['nova', 'meio', 'velha', 'sem-data']);
    expect(newestRuns(runs, 2).map((r) => r.runId)).toEqual(['nova', 'meio']);
  });

  it('não muda a lista que recebeu', () => {
    const runs = [run('a', '2026-10-01T00:00:00Z'), run('b', '2026-12-01T00:00:00Z')];
    newestRuns(runs);
    expect(runs.map((r) => r.runId)).toEqual(['a', 'b']);
  });
});
