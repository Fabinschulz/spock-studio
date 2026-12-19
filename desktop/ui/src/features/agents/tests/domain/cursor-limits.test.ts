import { describe, expect, it } from 'vitest';

import { CURSOR_LIMITS, cursorHonestyLimits, honestyLimits } from '../../domain/cursor-limits';

describe('honestyLimits', () => {
  it('no Cursor usa o fallback quando o motor ainda não mandou surfaces', () => {
    expect(honestyLimits('cursor', undefined)).toEqual(CURSOR_LIMITS);
    expect(honestyLimits('cursor', [])).toEqual(CURSOR_LIMITS);
    expect(cursorHonestyLimits(undefined)).toEqual(CURSOR_LIMITS);
  });

  it('em outras IDEs fica vazio sem surface (sem inventar cartões)', () => {
    expect(honestyLimits('codex', undefined)).toEqual([]);
    expect(honestyLimits('codex', [])).toEqual([]);
    expect(
      honestyLimits('claude-code', [
        {
          capability: 'hook_stop',
          support: 'partially_supported',
          evidence: 'spock_projection',
          note: 'Stop com decision/reason'
        }
      ])
    ).toEqual([]);
  });

  it('prefere as linhas com Surface do motor e ordena as superfícies', () => {
    const limits = honestyLimits('cursor', [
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

  it('no Codex mostra o fim de turno com decision/reason quando há surface', () => {
    const limits = honestyLimits('codex', [
      {
        capability: 'hook_stop',
        support: 'partially_supported',
        evidence: 'spock_projection',
        note: 'O Spock projeta Stop com decision/reason (mesmo formato Claude). Ainda sem prova RealSession.',
        surface: 'end_of_turn',
        title: 'Fim do turno'
      }
    ]);
    expect(limits).toEqual([
      {
        id: 'end_of_turn',
        title: 'Fim do turno',
        body: 'O Spock projeta Stop com decision/reason (mesmo formato Claude). Ainda sem prova RealSession.'
      }
    ]);
  });

  it('no Claude Code mostra o fim de turno com decision/reason quando há surface', () => {
    const limits = honestyLimits('claude-code', [
      {
        capability: 'hook_stop',
        support: 'partially_supported',
        evidence: 'spock_projection',
        note: 'O Spock projeta Stop com decision/reason. Ainda sem prova RealSession.',
        surface: 'end_of_turn',
        title: 'Fim do turno'
      }
    ]);
    expect(limits).toEqual([
      {
        id: 'end_of_turn',
        title: 'Fim do turno',
        body: 'O Spock projeta Stop com decision/reason. Ainda sem prova RealSession.'
      }
    ]);
  });
});
