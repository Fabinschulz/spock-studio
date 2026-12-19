import { describe, expect, it } from 'vitest';

import {
  decisionPeriodCounts,
  filterDecisions,
  hasDecisionFilters,
  NO_DECISION_FILTERS,
  originKey,
  originLabel,
  originOptions
} from '../../domain/decision-filters';
import type { DecisionSummary } from '@/shared/schema';

const NOW = Date.parse('2026-12-19T12:00:00Z');
const DAY = 24 * 60 * 60 * 1000;

const decision = (id: string, ageDays: number, origin: string | null): DecisionSummary => ({
  id,
  recordedAt: new Date(NOW - ageDays * DAY).toISOString(),
  title: `Decisão ${id}`,
  decision: 'Decidido.',
  rationale: null,
  runs: [],
  origin,
  factCount: 0
});

const all = [
  decision('a', 1, 'manual'),
  decision('b', 10, 'manual'),
  decision('c', 40, 'modernization'),
  decision('d', 3, null)
];

describe('filtros da lista de decisões', () => {
  it('registro sem origem fica como "Sem dado" e nunca vira manual', () => {
    expect(originKey(all[3]!)).toBe('unknown');
    expect(originLabel('unknown')).toBe('Sem dado');
    expect(originLabel('manual')).toBe('Registrada por uma pessoa');
    expect(originLabel('modernization')).toBe('Plano de modernização');
    expect(originLabel('futura')).toBe('futura');
  });

  it('filtra por origem e por período sem alterar a ordem recebida', () => {
    expect(filterDecisions(all, NO_DECISION_FILTERS, NOW).map((item) => item.id)).toEqual(['a', 'b', 'c', 'd']);
    expect(filterDecisions(all, { origin: 'manual', period: 'all' }, NOW).map((item) => item.id)).toEqual(['a', 'b']);
    expect(filterDecisions(all, { origin: null, period: 'week' }, NOW).map((item) => item.id)).toEqual(['a', 'd']);
    expect(filterDecisions(all, { origin: null, period: 'month' }, NOW).map((item) => item.id)).toEqual([
      'a',
      'b',
      'd'
    ]);
    expect(filterDecisions(all, { origin: 'unknown', period: 'month' }, NOW).map((item) => item.id)).toEqual(['d']);
  });

  it('data que não se lê não conta como recente', () => {
    const broken = { ...decision('x', 0, 'manual'), recordedAt: 'ontem' };
    expect(filterDecisions([broken], { origin: null, period: 'week' }, NOW)).toEqual([]);
    expect(filterDecisions([broken], NO_DECISION_FILTERS, NOW)).toHaveLength(1);
  });

  it('conta cada origem e cada período sob o outro filtro, e mantém a origem escolhida mesmo com zero', () => {
    expect(originOptions(all, { origin: null, period: 'week' }, NOW).map((o) => [o.value, o.count])).toEqual([
      ['manual', 1],
      ['unknown', 1],
      ['modernization', 0]
    ]);
    expect(decisionPeriodCounts(all, { origin: 'manual', period: 'all' }, NOW)).toEqual({ all: 2, week: 1, month: 2 });
  });

  it('só há filtro quando algo foi escolhido', () => {
    expect(hasDecisionFilters(NO_DECISION_FILTERS)).toBe(false);
    expect(hasDecisionFilters({ origin: 'manual', period: 'all' })).toBe(true);
    expect(hasDecisionFilters({ origin: null, period: 'week' })).toBe(true);
  });
});
