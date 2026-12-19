import { describe, expect, it } from 'vitest';

import { deriveGuide } from '../../domain/run-guide';
import { base, completed, ev, started, states } from '../support/run-guide-fixtures';

describe('deriveGuide · enquanto roda', () => {
  it('sem eventos, diz que está lendo o projeto e que nada foi alterado', () => {
    const guide = deriveGuide(base());
    expect(guide.live).toBe('working');
    expect(guide.headline).toBe('O Spock está lendo o seu projeto');
    expect(states(guide)).toMatchObject({ request: 'done', context: 'current', result: 'upcoming' });
    expect(guide.changes).toMatch(/só lê o projeto/);
  });

  it('acompanha a etapa do plano e a do impacto', () => {
    const planning = deriveGuide(base({ events: [ev(1, 'context.retrieved'), started('planning')] }));
    expect(planning.headline).toBe('O Spock está montando o plano');
    expect(states(planning)).toMatchObject({ context: 'done', plan: 'current' });

    const impact = deriveGuide(base({ events: [started('planning'), completed('planning'), started('architecture')] }));
    expect(impact.headline).toBe('O Spock está avaliando o impacto técnico');
    expect(states(impact)).toMatchObject({ plan: 'done', impact: 'current' });
  });

  it('nunca inventa o plano como etapa em curso quando o motor não emitiu agente de plano', () => {
    const guide = deriveGuide(base({ events: [ev(1, 'context.retrieved'), started('architecture')] }));
    expect(states(guide)).toMatchObject({ context: 'done', plan: 'done', impact: 'current' });
  });

  it('não promete a etapa de aprovação sem que ela exista nem tenha sido pedida', () => {
    expect(deriveGuide(base()).journey.map((s) => s.id)).not.toContain('approval');
    const asked = deriveGuide(base({ request: { goal: 'x', impact: true, requiresApproval: true, useModel: false } }));
    expect(asked.journey.map((s) => s.id)).toContain('approval');
  });

  it('tira o impacto da trilha quando a pessoa não pediu', () => {
    const guide = deriveGuide(
      base({ request: { goal: 'x', impact: false, requiresApproval: false, useModel: false } })
    );
    expect(guide.journey.map((s) => s.id)).not.toContain('impact');
  });
});
