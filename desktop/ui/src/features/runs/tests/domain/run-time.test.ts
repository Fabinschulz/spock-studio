import { describe, expect, it } from 'vitest';

import { formatDuration, formatRelativeWhen, formatTokens, runDurationMs } from '../../domain/run-time';

const NOW = Date.parse('2026-12-18T12:00:00.000Z');
const base = { state: 'completed', interrupted: false, startedAt: '2026-12-18T11:00:00.000Z', finishedAt: null };

describe('duração', () => {
  it('terminada: do início ao fim', () => {
    expect(runDurationMs({ ...base, finishedAt: '2026-12-18T11:03:05.000Z' }, NOW)).toBe(185_000);
  });

  it('em andamento: o tempo decorrido até agora', () => {
    expect(runDurationMs({ ...base, state: 'running' }, NOW)).toBe(3_600_000);
    expect(runDurationMs({ ...base, state: 'validating' }, NOW)).toBe(3_600_000);
  });

  it('sem os dois marcos não inventa: interrompida, esperando aprovação ou com data ilegível dão nulo', () => {
    expect(runDurationMs({ ...base, state: 'running', interrupted: true }, NOW)).toBeNull();
    expect(runDurationMs({ ...base, state: 'awaiting_approval' }, NOW)).toBeNull();
    expect(runDurationMs({ ...base, startedAt: 'ontem' }, NOW)).toBeNull();
    expect(runDurationMs({ ...base, finishedAt: 'x' }, NOW)).toBeNull();
  });

  it('um fim anterior ao início (relógios diferentes) não fica negativo', () => {
    expect(runDurationMs({ ...base, finishedAt: '2026-12-18T10:00:00.000Z' }, NOW)).toBe(0);
  });

  it('escreve em segundos, minutos ou horas', () => {
    expect(formatDuration(400)).toBe('menos de 1 s');
    expect(formatDuration(42_000)).toBe('42 s');
    expect(formatDuration(185_000)).toBe('3 min 05 s');
    expect(formatDuration(4_320_000)).toBe('1 h 12 min');
  });
});

describe('quando', () => {
  const at = (offsetMs: number) => new Date(NOW - offsetMs).toISOString();

  it('é relativo até uma semana e data depois disso', () => {
    expect(formatRelativeWhen(at(10_000), NOW)).toBe('agora');
    expect(formatRelativeWhen(at(5 * 60_000), NOW)).toBe('há 5 minutos');
    expect(formatRelativeWhen(at(3 * 3_600_000), NOW)).toBe('há 3 horas');
    expect(formatRelativeWhen(at(86_400_000), NOW)).toBe('ontem');
    expect(formatRelativeWhen(at(3 * 86_400_000), NOW)).toBe('há 3 dias');
    expect(formatRelativeWhen('2026-11-12T09:00:00.000Z', NOW)).toBe('12/11/2026');
  });

  it('o futuro vira "agora" e o que não é data aparece como veio', () => {
    expect(formatRelativeWhen(at(-60_000), NOW)).toBe('agora');
    expect(formatRelativeWhen('sem data', NOW)).toBe('sem data');
  });
});

describe('tokens', () => {
  it('sem o dado, um traço; com ele, separador de milhar', () => {
    expect(formatTokens(null)).toBe('Sem dado');
    expect(formatTokens(12_345)).toBe((12_345).toLocaleString('pt-BR'));
  });
});
