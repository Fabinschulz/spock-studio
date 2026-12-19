import { describe, expect, it } from 'vitest';

import { splitLimitations } from '../../domain/limitations';

describe('splitLimitations', () => {
  it('põe primeiro as que afetam o resultado e deixa as informativas à parte, na ordem do motor', () => {
    const limitations = [
      { code: 'JUDGE_NOT_RUN', message: 'sem juiz' },
      { code: 'TESTS_MISSING', message: 'sem teste' },
      { code: 'EMBEDDINGS_NOT_READY', message: 'busca híbrida' }
    ];

    const { affecting, informative } = splitLimitations(limitations);

    expect(affecting.map((item) => item.code)).toEqual(['TESTS_MISSING']);
    expect(informative.map((item) => item.code)).toEqual(['JUDGE_NOT_RUN', 'EMBEDDINGS_NOT_READY']);
  });

  it('sem limitações não há nada nos dois lados', () => {
    expect(splitLimitations([])).toEqual({ affecting: [], informative: [] });
  });
});
