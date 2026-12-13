import { describe, expect, it } from 'vitest';

import { CURSOR_LIMITS, cursorHonestyLimits } from './cursor-limits';

describe('cursorHonestyLimits', () => {
  it('usa o fallback quando o motor ainda não mandou capabilities', () => {
    expect(cursorHonestyLimits(undefined)).toEqual(CURSOR_LIMITS);
    expect(cursorHonestyLimits([])).toEqual(CURSOR_LIMITS);
  });

  it('prefere as linhas com Surface do motor', () => {
    const limits = cursorHonestyLimits([
      {
        capability: 'hook_stop',
        support: 'partially_supported',
        evidence: 'docs',
        note: 'só sugerida',
        surface: 'end_of_turn',
        title: 'Fim do turno'
      },
      {
        capability: 'initial_context',
        support: 'partially_supported',
        evidence: 'docs',
        note: 'mdc na janela',
        surface: 'window',
        title: 'Janela de agentes'
      }
    ]);
    expect(limits.map((item) => item.id)).toEqual(['window', 'end_of_turn']);
    expect(limits[0]?.body).toBe('mdc na janela');
  });
});
