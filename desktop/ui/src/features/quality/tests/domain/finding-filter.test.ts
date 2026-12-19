import reviewFixture from '@contracts/fixtures/golden/quality-review.json';
import { describe, expect, it } from 'vitest';

import { reviewResponseSchema } from '@/shared/schema';

import { applyFilter, hasFilter, NO_FILTER } from '../../domain/finding-filter';

const { findings } = reviewResponseSchema.parse(reviewFixture).review;

describe('filtro dos achados', () => {
  it('sem filtro deixa tudo passar', () => {
    expect(hasFilter(NO_FILTER)).toBe(false);
    expect(applyFilter(findings, NO_FILTER)).toHaveLength(findings.length);
  });

  it('filtra por gravidade e por categoria, e os dois juntos fecham o conjunto', () => {
    expect(applyFilter(findings, { ...NO_FILTER, severity: 'critical' }).map((item) => item.ruleId)).toEqual([
      'QR-SEC-001'
    ]);
    expect(applyFilter(findings, { ...NO_FILTER, category: 'reliability' })).toHaveLength(2);
    expect(applyFilter(findings, { ...NO_FILTER, severity: 'critical', category: 'reliability' })).toEqual([]);
  });

  it('filtra pelos achados que o juiz citou', () => {
    const dimension = { id: 'regression', name: 'Regressão', findingIds: [findings[2]!.id] };

    expect(hasFilter({ ...NO_FILTER, dimension })).toBe(true);
    expect(applyFilter(findings, { ...NO_FILTER, dimension }).map((item) => item.ruleId)).toEqual(['QR-REG-001']);
  });
});
