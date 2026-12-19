import runListFixture from '@contracts/fixtures/runs/run-list.json';
import { describe, expect, it } from 'vitest';

import type { RunItem } from '@/shared/schema';

import { MIN_OUTCOME_RUNS } from '../../domain/run-outcomes';
import { readVerdictSeries } from '../../domain/run-verdict-series';

const base = runListFixture.runs[2] as RunItem;

const run = (id: string, minute: number, verdict: RunItem['verdict'], kind = 'apply'): RunItem => ({
  ...base,
  runId: id,
  kind,
  startedAt: `2026-12-18T09:${String(minute).padStart(2, '0')}:00.000Z`,
  verdict
});

const reviews = (count: number, status = 'approved'): RunItem[] =>
  Array.from({ length: count }, (_, index) => run(`r${index}`, index, { source: 'code_review', status }));

describe('readVerdictSeries', () => {
  it('sem nenhum veredito da fonte não há série, mas tudo é contado', () => {
    const reading = readVerdictSeries(
      [
        run('a', 1, { source: 'code_review', status: 'none' }),
        run('b', 2, { source: 'code_review', status: 'not_run' }),
        run('c', 3, null, 'revert'),
        run('d', 4, { source: 'judge', status: 'passed' }, 'workflow'),
        run('e', 5, undefined)
      ],
      'code_review'
    );
    expect(reading.kind).toBe('none');
    expect(reading.counts).toEqual({ withVerdict: 0, notRun: 1, none: 1, otherSource: 1, notApplicable: 1, noData: 1 });
    expect(reading.read).toBe(5);
  });

  it('o mínimo conta só execuções com veredito daquela fonte, e não as sem veredito nem as da outra fonte', () => {
    const noise = [
      ...Array.from({ length: 20 }, (_, index) =>
        run(`n${index}`, 30 + index, { source: 'code_review', status: 'none' })
      ),
      ...Array.from({ length: 20 }, (_, index) =>
        run(`w${index}`, index, { source: 'judge', status: 'passed' }, 'workflow')
      )
    ];
    const few = readVerdictSeries([...reviews(MIN_OUTCOME_RUNS - 1), ...noise], 'code_review');
    expect(few).toMatchObject({ kind: 'few', missing: 1 });
    const chart = readVerdictSeries([...reviews(MIN_OUTCOME_RUNS), ...noise], 'code_review');
    expect(chart.kind).toBe('chart');
    expect(chart.kind === 'chart' && chart.points).toHaveLength(MIN_OUTCOME_RUNS);
  });

  it('a régua da revisão ordena reprovada, inconclusiva, com ressalvas e aprovada', () => {
    const statuses = ['approved', 'rejected', 'approved_with_warnings', 'inconclusive'];
    const runs = statuses.map((status, index) => run(`r${index}`, index, { source: 'code_review', status }));
    const reading = readVerdictSeries(runs, 'code_review');
    expect(reading.kind === 'few' && reading.points.map((point) => [point.label, point.level])).toEqual([
      ['Aprovada', 4],
      ['Reprovada', 1],
      ['Aprovada com ressalvas', 3],
      ['Inconclusiva', 2]
    ]);
  });

  it('o juiz tem só dois níveis e "não rodou" fica fora da linha, contado à parte', () => {
    const runs = [
      run('a', 1, { source: 'judge', status: 'below_minimum' }, 'workflow'),
      run('b', 2, { source: 'judge', status: 'passed' }, 'workflow'),
      run('c', 3, { source: 'judge', status: 'not_run' }, 'workflow')
    ];
    const reading = readVerdictSeries(runs, 'judge');
    expect(reading.counts).toMatchObject({ withVerdict: 2, notRun: 1 });
    expect(reading.kind === 'few' && reading.points.map((point) => point.level)).toEqual([1, 2]);
  });

  it('os pontos saem da mais antiga para a mais nova, qualquer que seja a ordem da lista', () => {
    const reading = readVerdictSeries(
      [
        run('b', 9, { source: 'code_review', status: 'approved' }),
        run('a', 1, { source: 'code_review', status: 'rejected' })
      ],
      'code_review'
    );
    expect(reading.kind === 'few' && reading.points.map((point) => point.runId)).toEqual(['a', 'b']);
  });

  it('um status novo do motor conta como sem veredito, nunca como um nível inventado', () => {
    const reading = readVerdictSeries([run('a', 1, { source: 'code_review', status: 'estranho' })], 'code_review');
    expect(reading.kind).toBe('none');
    expect(reading.counts.none).toBe(1);
  });
});
