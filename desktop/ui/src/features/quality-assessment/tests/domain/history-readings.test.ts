import historyFixture from '@contracts/fixtures/golden/quality-assessment-history.json';
import { describe, expect, it } from 'vitest';

import { historySchema } from '@/shared/schema';

import {
  aggregatePassRate,
  coverageReading,
  historyGlanceSummary,
  passRateReading,
  scenariosReading,
  trendReading
} from '../../domain/history-readings';

const history = historySchema.parse(historyFixture.history);

describe('leitura do painel de avaliações', () => {
  it('a taxa agregada segue a fórmula do motor e ignora bloqueados e não rodados', () => {
    expect(aggregatePassRate(history.counts.scenarios)).toBe(1);
    expect(aggregatePassRate({ passed: 1, failed: 1, blocked: 5, inconclusive: 0, notRun: 3 })).toBeCloseTo(0.5);
    expect(aggregatePassRate({ passed: 0, failed: 0, blocked: 2, inconclusive: 0, notRun: 1 })).toBeNull();
  });

  it('o resumo de um olhar junta abertas, cenários e cobertura sem inventar nota', () => {
    const text = historyGlanceSummary(history);
    expect(text).toMatch(/1 avaliação aberta/);
    expect(text).toMatch(/1 passaram e 0 falharam/);
    expect(text).toMatch(/ainda sem mapa/);
    expect(text).not.toMatch(/\bbom\b|\bruim\b|nota única/i);
  });

  it('as leituras explicam o que é e o que não prova', () => {
    expect(passRateReading(history).limits).toMatch(/não é uma nota única/i);
    expect(scenariosReading(history).reading).toMatch(/passaram/);
    expect(coverageReading(history).reading).toMatch(/ainda não há mapa/i);
    expect(trendReading(history).reading).toMatch(/10/);
  });
});
