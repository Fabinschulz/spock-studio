import { describe, expect, it } from 'vitest';

import type { ReviewItem, SourceState } from '../../domain/review-item';
import { ageLabel, awaitingRunsLabel, reviewTotalLabel, summarize } from '../../domain/review-summary';

const entry = { id: 'x' } as ReviewItem;
const ready = (count: number): SourceState => ({ status: 'ready', items: Array.from({ length: count }, () => entry) });

describe('resumo das origens', () => {
  it('soma o que cada origem lida trouxe', () => {
    expect(summarize([ready(2), ready(0), ready(1)])).toEqual({
      total: 3,
      loading: false,
      failed: false,
      clear: false
    });
  });

  it('só está em dia com tudo lido, sem falha e sem nada esperando', () => {
    expect(summarize([ready(0), ready(0)]).clear).toBe(true);
    expect(summarize([ready(0), { status: 'loading' }]).clear).toBe(false);
    expect(summarize([ready(0), { status: 'error', message: 'x' }]).clear).toBe(false);
  });

  it('uma origem que falhou não apaga o que as outras trouxeram', () => {
    expect(summarize([ready(2), { status: 'error', message: 'x' }])).toEqual({
      total: 2,
      loading: false,
      failed: true,
      clear: false
    });
  });
});

describe('textos', () => {
  it('concordam em número', () => {
    expect(reviewTotalLabel(1)).toBe('1 coisa espera você.');
    expect(reviewTotalLabel(4)).toBe('4 coisas esperam você.');
    expect(awaitingRunsLabel(1)).toBe('1 execução espera você');
    expect(awaitingRunsLabel(3)).toBe('3 execuções esperam você');
  });
});

describe('há quanto tempo', () => {
  const now = Date.parse('2026-11-20T12:00:00Z');
  const ago = (ms: number) => new Date(now - ms).toISOString();

  it.each([
    [30_000, 'agora há pouco'],
    [5 * 60_000, 'há 5 min'],
    [59 * 60_000, 'há 59 min'],
    [3 * 3_600_000, 'há 3 h'],
    [24 * 3_600_000, 'há 1 dia'],
    [5 * 24 * 3_600_000, 'há 5 dias']
  ])('%i ms atrás: %s', (elapsed, label) => {
    expect(ageLabel(ago(elapsed), now)).toBe(label);
  });

  it('sem data, ou com algo que não é data, não inventa um tempo', () => {
    expect(ageLabel(null, now)).toBeNull();
    expect(ageLabel('ontem', now)).toBeNull();
  });

  it('uma data no futuro, por diferença de relógio, não vira tempo negativo', () => {
    expect(ageLabel(ago(-60_000), now)).toBe('agora há pouco');
  });
});
