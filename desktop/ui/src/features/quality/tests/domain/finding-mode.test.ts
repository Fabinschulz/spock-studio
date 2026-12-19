import type { ReviewFinding } from '@/shared/schema';
import { describe, expect, it } from 'vitest';

import { blocksByProjectRule, findingMode } from '../../domain/finding-mode';

type Base = Pick<ReviewFinding, 'mode' | 'severity' | 'confidence'>;
const base = (over: Partial<Base>): Base => ({ mode: null, severity: 'medium', confidence: 'heuristic', ...over });

describe('modo do achado', () => {
  it('vale o que o motor mandou', () => {
    expect(findingMode(base({ mode: 'blocking' }))).toBe('blocking');
    expect(findingMode(base({ mode: 'informative', severity: 'high', confidence: 'confirmed' }))).toBe('informative');
  });

  it('revisão antiga, sem modo, vale pela regra de sempre', () => {
    expect(findingMode(base({ severity: 'high', confidence: 'confirmed' }))).toBe('blocking');
    expect(findingMode(base({ severity: 'critical', confidence: 'confirmed' }))).toBe('blocking');
    expect(findingMode(base({ severity: 'high', confidence: 'heuristic' }))).toBe('warning');
    expect(findingMode(base({ severity: 'medium', confidence: 'confirmed' }))).toBe('warning');
    expect(findingMode(base({ severity: 'informational' }))).toBe('informative');
  });

  it('só bloqueia por regra do projeto o que bloqueia sem ser confirmado e grave', () => {
    expect(blocksByProjectRule(base({ mode: 'blocking' }))).toBe(true);
    expect(blocksByProjectRule(base({ mode: 'blocking', severity: 'medium', confidence: 'confirmed' }))).toBe(true);
    expect(blocksByProjectRule(base({ mode: 'blocking', severity: 'high', confidence: 'confirmed' }))).toBe(false);
    expect(blocksByProjectRule(base({ mode: 'warning' }))).toBe(false);
  });
});
