import { describe, expect, it } from 'vitest';

import { evidenceHint, modelHint, stagesHint, timelineHint } from '../../domain/execution-readings';

describe('execution-readings', () => {
  it('mantem hints honestos para zero e sem dados', () => {
    expect(stagesHint(0)).toBe('Nenhuma ainda');
    expect(timelineHint(0)).toBe('Sem eventos');
    expect(evidenceHint(0)).toBe('Nenhuma');
    expect(modelHint(null, null)).toBe('Sem uso contado');
    expect(modelHint(2, 900)).toBe('900 tokens');
  });
});
