import { describe, expect, it } from 'vitest';

import {
  budgetRatio,
  groupByDay,
  omittedCount,
  piecesUsed,
  summarizeDeliveries,
  timeOfDay
} from '../../domain/delivery-summary';
import { CLAUDE_HOOK, CURSOR, delivery, DELIVERIES, INTERNAL, NOW } from '../support/delivery-data';

describe('summarizeDeliveries', () => {
  it('resume as entregas lidas: total, ferramentas, orçamento e o que ficou de fora', () => {
    const summary = summarizeDeliveries(DELIVERIES);

    expect(summary.total).toBe(3);
    expect(summary.tools).toEqual([
      { label: 'Claude Code', count: 1 },
      { label: 'Cursor', count: 1 },
      { label: 'Fluxo interno', count: 1 }
    ]);
    expect(summary.budgetMedian).toBeCloseTo(1840 / 6000);
    expect(summary.omittedItems).toBe(3);
    expect(summary.topOmission).toEqual({ code: 'budget', count: 3 });
  });

  it('a mediana ignora entrega sem orçamento e é a do meio com número par', () => {
    const list = [
      delivery({ usedTokens: 1000, budgetTokens: 4000 }),
      delivery({ usedTokens: 3000, budgetTokens: 4000 }),
      delivery({ usedTokens: 10, budgetTokens: 0 })
    ];

    expect(summarizeDeliveries(list).budgetMedian).toBe(0.5);
  });

  it('conta por ferramenta, da que mais recebeu para a que menos', () => {
    const list = [CURSOR, delivery({ id: 'b' }), INTERNAL];

    expect(summarizeDeliveries(list).tools).toEqual([
      { label: 'Cursor', count: 2 },
      { label: 'Fluxo interno', count: 1 }
    ]);
  });

  it('sem entregas ou sem motivo listado, não inventa mediana nem motivo', () => {
    expect(summarizeDeliveries([])).toEqual({
      total: 0,
      tools: [],
      budgetMedian: null,
      omittedItems: 0,
      topOmission: null
    });
    const legacy = delivery({ omitted: 2, omittedItems: [] });
    expect(summarizeDeliveries([legacy])).toMatchObject({ omittedItems: 2, topOmission: null });
  });
});

describe('contagens da entrega', () => {
  it('registro antigo só tem a contagem de orçamento', () => {
    expect(omittedCount(delivery({ omitted: 2, omittedItems: [] }))).toBe(2);
    expect(omittedCount(CURSOR)).toBe(1);
  });

  it('razão do orçamento limitada a 1; sem orçamento, nenhuma', () => {
    expect(budgetRatio(CURSOR)).toBeCloseTo(0.3067, 3);
    expect(budgetRatio(delivery({ usedTokens: 9000, budgetTokens: 6000 }))).toBe(1);
    expect(budgetRatio(delivery({ budgetTokens: 0 }))).toBeNull();
  });

  it('conta as peças usadas do total avaliado', () => {
    expect(piecesUsed(CURSOR)).toEqual({ used: 3, total: 4 });
    expect(piecesUsed(delivery({ selection: [] }))).toEqual({ used: 0, total: 0 });
  });
});

describe('groupByDay', () => {
  it('agrupa por dia, da mais nova para a mais antiga, com Hoje e Ontem', () => {
    const yesterday = delivery({ id: 'ontem', deliveredAt: '2026-11-09T12:00:00.000Z' });
    const days = groupByDay([yesterday, CLAUDE_HOOK, INTERNAL, CURSOR], NOW);

    expect(days.map((day) => [day.label, day.items.map((item) => item.id)])).toEqual([
      ['Hoje', [INTERNAL.id, CURSOR.id, CLAUDE_HOOK.id]],
      ['Ontem', ['ontem']]
    ]);
  });

  it('uma data que não se lê vai para o fim, num grupo à parte', () => {
    const days = groupByDay([delivery({ id: 'x', deliveredAt: 'sem data' }), CURSOR], NOW);

    expect(days.map((day) => day.label)).toEqual(['Hoje', 'Sem data']);
  });
});

describe('timeOfDay', () => {
  it('mostra a hora e deixa como veio o que não é data', () => {
    expect(timeOfDay('2026-11-10T12:10:00.000Z')).toMatch(/^\d{2}:\d{2}$/);
    expect(timeOfDay('amanhã')).toBe('amanhã');
  });
});
