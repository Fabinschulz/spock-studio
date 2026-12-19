import runListFixture from '@contracts/fixtures/runs/run-list.json';
import { describe, expect, it } from 'vitest';

import type { RunItem } from '@/shared/schema';

import { filterRuns, hasLocalFilter, periodStart } from '../../domain/run-filter';
import { ALL, DEFAULT_VIEW, NO_FILTERS, type RunsView } from '../../domain/runs-view';

const NOW = new Date(2026, 11, 18, 15, 30).getTime();
const HOUR = 3_600_000;
const DAY = 24 * HOUR;

const run = (id: string, overrides: Partial<RunItem>): RunItem => ({
  ...(runListFixture.runs[0] as RunItem),
  runId: id,
  startedAt: new Date(NOW - HOUR).toISOString(),
  ...overrides
});

const runs = [
  run('a', { kind: 'workflow', state: 'failed', error: 'O runtime de IA não respondeu.' }),
  run('b', {
    kind: 'apply',
    state: 'completed',
    changesApplied: true,
    startedAt: new Date(NOW - 3 * DAY).toISOString()
  }),
  run('c', { kind: 'validate', state: 'completed', startedAt: new Date(NOW - 20 * DAY).toISOString() }),
  run('d', {
    kind: 'apply',
    state: 'completed',
    changesApplied: true,
    reverted: true,
    startedAt: new Date(NOW - 40 * DAY).toISOString()
  }),
  run('e', { kind: 'assistant', state: 'running' })
];

const ids = (view: Partial<RunsView>) => filterRuns(runs, { ...DEFAULT_VIEW, ...view }, NOW).map((r) => r.runId);

describe('filtros das execuções', () => {
  it('sem filtro, passa tudo', () => {
    expect(ids({})).toEqual(['a', 'b', 'c', 'd', 'e']);
  });

  it('período: hoje começa à meia-noite; 7 e 30 dias contam para trás a partir de agora', () => {
    expect(ids({ period: 'today' })).toEqual(['a', 'e']);
    expect(ids({ period: 'week' })).toEqual(['a', 'b', 'e']);
    expect(ids({ period: 'month' })).toEqual(['a', 'b', 'c', 'e']);
    expect(periodStart(ALL, NOW)).toBeNull();
  });

  it('período: uma data ilegível não passa por um período que não consegue provar', () => {
    const odd = [run('x', { startedAt: 'ontem' })];
    expect(filterRuns(odd, { ...DEFAULT_VIEW, period: 'week' }, NOW)).toEqual([]);
    expect(filterRuns(odd, DEFAULT_VIEW, NOW)).toHaveLength(1);
  });

  it('tipo, grupo e estado', () => {
    expect(ids({ kind: 'apply' })).toEqual(['b', 'd']);
    expect(ids({ group: 'settings' })).toEqual(['b', 'c', 'd']);
    expect(ids({ group: 'requests' })).toEqual(['a', 'e']);
    expect(ids({ state: 'failed' })).toEqual(['a']);
  });

  it('efeito: aplicada, revertida e nada alterado (quem ainda anda não entra em nenhum)', () => {
    expect(ids({ effect: 'applied' })).toEqual(['b']);
    expect(ids({ effect: 'reverted' })).toEqual(['d']);
    expect(ids({ effect: 'none' })).toEqual(['a', 'c']);
  });

  it('busca: sem acento, por qualquer palavra, em qualquer ordem', () => {
    expect(ids({ query: 'runtime ia' })).toEqual(['a']);
    expect(ids({ query: 'validacao' })).toEqual(['c']);
  });

  it('os filtros se combinam (todos precisam valer)', () => {
    expect(ids({ group: 'settings', period: 'month', effect: 'applied' })).toEqual(['b']);
    expect(ids({ group: 'settings', period: 'today' })).toEqual([]);
    expect(ids({ period: 'week', state: 'failed', query: 'runtime' })).toEqual(['a']);
  });

  it('só período, efeito e busca são locais: tipo e estado o motor já respondeu', () => {
    expect(hasLocalFilter(NO_FILTERS as RunsView)).toBe(false);
    expect(hasLocalFilter({ period: 'today', effect: ALL, query: '' })).toBe(true);
    expect(hasLocalFilter({ period: ALL, effect: 'none', query: '' })).toBe(true);
    expect(hasLocalFilter({ period: ALL, effect: ALL, query: ' x ' })).toBe(true);
  });
});
