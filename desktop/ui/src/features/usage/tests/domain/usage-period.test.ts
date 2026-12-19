import { describe, expect, it } from 'vitest';

import { DEFAULT_PERIOD, PERIODS, periodPhrase, periodRange } from '../../domain/usage-period';

const NOW = new Date('2026-12-01T12:00:00.000Z');

describe('períodos do uso de modelos', () => {
  it('o padrão é 30 dias e a lista oferece 7, 30, 90 dias e tudo', () => {
    expect(DEFAULT_PERIOD).toBe('30d');
    expect(PERIODS.map((period) => period.value)).toEqual(['7d', '30d', '90d', 'all']);
    expect(PERIODS.map((period) => period.label)).toEqual([
      'Últimos 7 dias',
      'Últimos 30 dias',
      'Últimos 90 dias',
      'Tudo'
    ]);
  });

  it.each([
    ['7d', '2026-11-24T12:00:00.000Z'],
    ['30d', '2026-11-01T12:00:00.000Z'],
    ['90d', '2026-09-02T12:00:00.000Z']
  ] as const)('%s vai de %s até agora, em ISO 8601', (period, from) => {
    expect(periodRange(period, NOW)).toEqual({ from, to: '2026-12-01T12:00:00.000Z' });
  });

  it('"tudo" não limita a data: o motor lê o que existir em disco', () => {
    expect(periodRange('all', NOW)).toEqual({});
  });

  it('cada período tem a frase que a descrição da tela usa', () => {
    expect(PERIODS.map((period) => periodPhrase(period.value))).toEqual([
      'nos últimos 7 dias',
      'nos últimos 30 dias',
      'nos últimos 90 dias',
      'em todo o histórico'
    ]);
  });
});
