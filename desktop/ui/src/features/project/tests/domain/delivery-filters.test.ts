import { describe, expect, it } from 'vitest';

import { facetOptions, filterDeliveries, hasFilters, NO_FILTERS, periodCounts } from '../../domain/delivery-filters';
import { CLAUDE_HOOK, CURSOR, delivery, DELIVERIES, INTERNAL, NOW } from '../support/delivery-data';

const ids = (list: { id: string }[]) => list.map((item) => item.id);

describe('filterDeliveries', () => {
  it('sem filtro, devolve tudo', () => {
    expect(filterDeliveries(DELIVERIES, NO_FILTERS, NOW)).toHaveLength(3);
    expect(hasFilters(NO_FILTERS)).toBe(false);
  });

  it('filtra por ferramenta, pelo nome que a lista mostra', () => {
    expect(ids(filterDeliveries(DELIVERIES, { ...NO_FILTERS, tool: 'Cursor' }, NOW))).toEqual([CURSOR.id]);
    expect(ids(filterDeliveries(DELIVERIES, { ...NO_FILTERS, tool: 'Fluxo interno' }, NOW))).toEqual([INTERNAL.id]);
  });

  it('filtra por intenção e combina os filtros', () => {
    const development = filterDeliveries(DELIVERIES, { ...NO_FILTERS, intent: 'development' }, NOW);
    expect(ids(development)).toEqual([INTERNAL.id, CURSOR.id]);

    const both = filterDeliveries(DELIVERIES, { tool: 'Cursor', intent: 'bootstrap', period: 'all' }, NOW);
    expect(both).toEqual([]);
    expect(hasFilters({ ...NO_FILTERS, intent: 'bootstrap' })).toBe(true);
  });

  it('filtra por período a partir do instante dado, nunca do relógio', () => {
    const old = delivery({ id: 'antiga', deliveredAt: '2026-11-01T12:00:00.000Z' });
    const semData = delivery({ id: 'sem-data', deliveredAt: 'ontem?' });
    const all = [...DELIVERIES, old, semData];

    expect(ids(filterDeliveries(all, { ...NO_FILTERS, period: 'all' }, NOW))).toContain('sem-data');
    expect(ids(filterDeliveries(all, { ...NO_FILTERS, period: 'day' }, NOW))).toEqual(ids(DELIVERIES));
    expect(ids(filterDeliveries(all, { ...NO_FILTERS, period: 'week' }, NOW))).toEqual(ids(DELIVERIES));
    const later = Date.parse('2026-11-12T12:00:00.000Z');
    expect(filterDeliveries(all, { ...NO_FILTERS, period: 'day' }, later)).toEqual([]);
    expect(ids(filterDeliveries(all, { ...NO_FILTERS, period: 'week' }, later))).toEqual(ids(DELIVERIES));
  });
});

describe('facetOptions', () => {
  it('lista as ferramentas com a contagem sob os outros filtros', () => {
    const options = facetOptions(DELIVERIES, NO_FILTERS, NOW, 'tool');
    expect(options.map((option) => [option.value, option.count]).sort()).toEqual([
      ['Claude Code', 1],
      ['Cursor', 1],
      ['Fluxo interno', 1]
    ]);

    const underIntent = facetOptions(DELIVERIES, { ...NO_FILTERS, intent: 'development' }, NOW, 'tool');
    expect(underIntent.find((option) => option.value === 'Claude Code')?.count).toBe(0);
  });

  it('a opção escolhida não some da lista, mesmo com zero, e a própria faceta não se filtra a si mesma', () => {
    const filters = { ...NO_FILTERS, tool: 'Cursor' };
    const intents = facetOptions(DELIVERIES, filters, NOW, 'intent', (value) => value.toUpperCase());
    expect(intents).toEqual([
      { value: 'development', label: 'DEVELOPMENT', count: 1 },
      { value: 'bootstrap', label: 'BOOTSTRAP', count: 0 }
    ]);
    // A ferramenta continua oferecendo as outras, porque o filtro dela não conta contra ela mesma.
    expect(facetOptions(DELIVERIES, filters, NOW, 'tool')).toHaveLength(3);
  });

  it('ordena do que tem mais entregas para o que tem menos', () => {
    const more = [...DELIVERIES, delivery({ id: 'x' }), delivery({ id: 'y' })];
    expect(facetOptions(more, NO_FILTERS, NOW, 'tool')[0]).toMatchObject({ value: 'Cursor', count: 3 });
  });
});

describe('periodCounts', () => {
  it('conta cada período sob os demais filtros', () => {
    const old = delivery({ id: 'antiga', deliveredAt: '2026-11-01T12:00:00.000Z' });
    expect(periodCounts([...DELIVERIES, old, CLAUDE_HOOK], NO_FILTERS, NOW)).toEqual({ all: 5, day: 4, week: 4 });
  });
});
