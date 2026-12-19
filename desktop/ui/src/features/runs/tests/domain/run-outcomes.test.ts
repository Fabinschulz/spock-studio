import runOutcomesFixture from '@contracts/fixtures/runs/run-outcomes.json';
import { describe, expect, it } from 'vitest';

import { runOutcomesSchema, type RunOutcomeSeries } from '@/shared/schema';

import {
  addDays,
  axisStep,
  bucketEnd,
  formatDay,
  MIN_OUTCOME_RUNS,
  readOutcomes,
  shortDay,
  unitOf
} from '../../domain/run-outcomes';

type Bucket = RunOutcomeSeries['buckets'][number];

const bucket = (start: string, completed = 0, completedWithLimitations = 0, failed = 0): Bucket => ({
  start,
  completed,
  completedWithLimitations,
  failed
});

/** O que o motor devolveria: os totais saem dos baldes, mais o que o teto deixou de fora. */
function series(buckets: Bucket[], extra: Partial<RunOutcomeSeries> = {}): RunOutcomeSeries {
  const sum = (key: 'completed' | 'completedWithLimitations' | 'failed') =>
    buckets.reduce((total, item) => total + item[key], 0);
  const outside = extra.outsideBuckets ?? 0;
  return {
    granularity: 'day',
    utcOffsetMinutes: -180,
    totals: {
      finished: sum('completed') + sum('completedWithLimitations') + sum('failed') + outside,
      completed: sum('completed'),
      completedWithLimitations: sum('completedWithLimitations'),
      failed: sum('failed')
    },
    buckets,
    outsideBuckets: outside,
    ...extra
  };
}

describe('readOutcomes', () => {
  it('sem execução terminada no recorte não há o que mostrar', () => {
    expect(readOutcomes(series([]))).toEqual({ kind: 'none' });
  });

  it('abaixo do mínimo diz quantas faltam e entrega as barras para a tabela', () => {
    const reading = readOutcomes(series([bucket('2026-12-01', 4), bucket('2026-12-02', 0, 1, 1)]));

    expect(reading).toMatchObject({ kind: 'few', closed: 6, missing: MIN_OUTCOME_RUNS - 6, unit: 'day' });
    expect(reading.kind === 'few' && reading.bars).toHaveLength(2);
  });

  it('nove terminadas ainda não viram gráfico e dez viram, desde que haja dois dias', () => {
    expect(readOutcomes(series([bucket('2026-12-01', 5), bucket('2026-12-02', 4)])).kind).toBe('few');
    expect(readOutcomes(series([bucket('2026-12-01', 5), bucket('2026-12-02', 5)])).kind).toBe('chart');
  });

  it('com dez ou mais mas um dia só não há evolução: é um aviso, não um gráfico de uma barra', () => {
    const reading = readOutcomes(series([bucket('2026-12-01', 12, 0, 3)]));

    expect(reading).toMatchObject({ kind: 'single', closed: 15, unit: 'day' });
  });

  it('o gráfico soma as barras, diz de quando a quando elas vão e não calcula taxa nenhuma', () => {
    const reading = readOutcomes(
      series([bucket('2026-12-01', 3, 1), bucket('2026-12-02'), bucket('2026-12-03', 5, 0, 3)])
    );

    expect(reading).toMatchObject({
      kind: 'chart',
      closed: 12,
      unit: 'day',
      counts: { completed: 8, limited: 1, failed: 3 },
      outside: 0,
      from: '01/12/2026',
      to: '03/12/2026'
    });
    expect(reading.kind === 'chart' && Object.keys(reading).sort()).toEqual(
      ['bars', 'closed', 'counts', 'from', 'kind', 'outside', 'to', 'unit'].sort()
    );
    // O dia sem execução segue como uma barra de zeros: o eixo do tempo não encolhe.
    expect(reading.kind === 'chart' && reading.bars[1]).toMatchObject({ completed: 0, limited: 0, failed: 0 });
  });

  it('semana: a barra vai de segunda a domingo e o gráfico termina no domingo da última', () => {
    const reading = readOutcomes(
      series([bucket('2026-11-30', 6, 0, 2), bucket('2026-12-07', 4)], { granularity: 'week' })
    );

    expect(reading).toMatchObject({ kind: 'chart', unit: 'week', from: '30/11/2026', to: '13/12/2026' });
    expect(reading.kind === 'chart' && reading.bars[0]).toMatchObject({
      short: '30/11',
      full: 'Semana de 30/11/2026 a 06/12/2026'
    });
  });

  it('o que o teto deixou fora das barras segue contado à parte e não entra na soma desenhada', () => {
    const reading = readOutcomes(
      series([bucket('2026-01-05', 5), bucket('2026-01-12', 5)], { granularity: 'week', outsideBuckets: 7 })
    );

    expect(reading).toMatchObject({ kind: 'chart', closed: 10, outside: 7, counts: { completed: 10 } });
  });

  it('o contrato do motor passa direto pela leitura', () => {
    const reading = readOutcomes(runOutcomesSchema.parse(runOutcomesFixture));

    expect(reading).toMatchObject({ kind: 'few', closed: 5, missing: 5, unit: 'day' });
  });
});

describe('datas de calendário', () => {
  it('formata sem passar por fuso e devolve o que não é data como veio', () => {
    expect(formatDay('2026-12-09')).toBe('09/12/2026');
    expect(shortDay('2026-12-09')).toBe('09/12');
    expect(formatDay('ontem')).toBe('ontem');
    expect(shortDay('ontem')).toBe('ontem');
  });

  it('soma dias atravessando mês e ano', () => {
    expect(addDays('2026-12-30', 6)).toBe('2027-01-05');
    expect(addDays('2026-03-01', -1)).toBe('2026-02-28');
    expect(bucketEnd('2026-12-07', 'week')).toBe('2026-12-13');
    expect(bucketEnd('2026-12-07', 'day')).toBe('2026-12-07');
  });

  it('uma granularidade nova do motor cai em dia, e o eixo mostra no máximo oito marcas', () => {
    expect(unitOf('week')).toBe('week');
    expect(unitOf('hour')).toBe('day');
    expect(axisStep(5)).toBe(1);
    expect(axisStep(8)).toBe(1);
    expect(axisStep(60)).toBe(8);
  });
});
