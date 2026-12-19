import { describe, expect, it } from 'vitest';

import { formatClock, formatDuration, formatInstant, parseInstant } from '../../domain/event-time';

describe('parseInstant', () => {
  it('lê o ISO 8601 do motor e recusa o que não for data', () => {
    expect(parseInstant('2026-12-18T14:03:05.250Z')).toBe(Date.UTC(2026, 11, 18, 14, 3, 5, 250));
    expect(parseInstant('ontem')).toBeNull();
    expect(parseInstant('')).toBeNull();
    expect(parseInstant(undefined)).toBeNull();
    expect(parseInstant(null)).toBeNull();
  });
});

describe('formatClock', () => {
  const instant = Date.UTC(2026, 11, 18, 14, 3, 5);

  it('mostra hh:mm:ss no fuso pedido', () => {
    expect(formatClock(instant, 'UTC')).toBe('14:03:05');
    expect(formatClock(instant, 'America/Sao_Paulo')).toBe('11:03:05');
  });

  it('usa 24 horas, inclusive à meia-noite', () => {
    expect(formatClock(Date.UTC(2026, 11, 18, 0, 0, 7), 'UTC')).toBe('00:00:07');
  });

  it('muda de dia junto com o fuso, e o instante completo traz a data', () => {
    const late = Date.UTC(2026, 11, 18, 1, 30, 0);
    expect(formatClock(late, 'America/Sao_Paulo')).toBe('22:30:00');
    expect(formatInstant(late, 'America/Sao_Paulo')).toContain('17/12/2026');
    expect(formatInstant(late, 'UTC')).toContain('18/12/2026');
  });
});

describe('formatDuration', () => {
  it.each([
    [0, '0,0 s'],
    [400, '0,4 s'],
    [2400, '2,4 s'],
    [59_940, '59,9 s'],
    [59_950, '1 min'],
    [60_000, '1 min'],
    [72_000, '1 min 12 s'],
    [72_400, '1 min 12 s'],
    [119_600, '2 min'],
    [3_600_000, '1 h'],
    [3_900_000, '1 h 5 min']
  ])('%i ms vira "%s"', (ms, expected) => {
    expect(formatDuration(ms)).toBe(expected);
  });
});
