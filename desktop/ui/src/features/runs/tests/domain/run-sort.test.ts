import runListFixture from '@contracts/fixtures/runs/run-list.json';
import { describe, expect, it } from 'vitest';

import type { RunItem } from '@/shared/schema';

import { sortRuns } from '../../domain/run-sort';
import type { RunSortColumn, SortDirection } from '../../domain/runs-view';

const NOW = Date.parse('2026-12-18T12:00:00.000Z');

const run = (id: string, overrides: Partial<RunItem>): RunItem => ({
  ...(runListFixture.runs[2] as RunItem),
  runId: id,
  ...overrides
});

const a = run('a', {
  startedAt: '2026-12-18T09:00:00.000Z',
  finishedAt: '2026-12-18T09:10:00.000Z',
  tokens: 500,
  kind: 'apply'
});
const b = run('b', {
  startedAt: '2026-12-18T10:00:00.000Z',
  finishedAt: '2026-12-18T10:01:00.000Z',
  tokens: 9_000,
  kind: 'workflow',
  state: 'failed'
});
const c = run('c', { startedAt: '2026-12-17T10:00:00.000Z', finishedAt: null, tokens: null, kind: 'security' });
const live = run('live', { startedAt: '2026-12-18T08:00:00.000Z', finishedAt: null, state: 'running', live: true });

const order = (column: RunSortColumn, direction: SortDirection, list = [a, b, c]) =>
  sortRuns(list, { column, direction }, NOW).map((r) => r.runId);

describe('ordenação das execuções', () => {
  it('quando: da mais nova para a mais antiga, e o inverso', () => {
    expect(order('when', 'desc')).toEqual(['b', 'a', 'c']);
    expect(order('when', 'asc')).toEqual(['c', 'a', 'b']);
  });

  it('duração e tokens: quem não tem o dado fica no fim nas duas direções', () => {
    expect(order('duration', 'desc')).toEqual(['a', 'b', 'c']);
    expect(order('duration', 'asc')).toEqual(['b', 'a', 'c']);
    expect(order('tokens', 'desc')).toEqual(['b', 'a', 'c']);
    expect(order('tokens', 'asc')).toEqual(['a', 'b', 'c']);
  });

  it('texto: ordem alfabética do que se lê na linha', () => {
    expect(order('what', 'asc')).toEqual(['a', 'c', 'b']);
    expect(order('state', 'asc')).toEqual(['a', 'c', 'b']);
  });

  it('em andamento fica fixo no topo, qualquer que seja a ordem', () => {
    expect(order('when', 'asc', [a, live, b])[0]).toBe('live');
    expect(order('tokens', 'desc', [a, b, live])[0]).toBe('live');
  });

  it('empate mantém a ordem do motor', () => {
    const x = run('x', { startedAt: a.startedAt });
    const y = run('y', { startedAt: a.startedAt });
    expect(order('when', 'desc', [x, y])).toEqual(['x', 'y']);
    expect(order('when', 'asc', [x, y])).toEqual(['x', 'y']);
  });

  it('não muda a lista que recebeu', () => {
    const input = [a, b, c];
    sortRuns(input, { column: 'when', direction: 'asc' }, NOW);
    expect(input.map((r) => r.runId)).toEqual(['a', 'b', 'c']);
  });
});
