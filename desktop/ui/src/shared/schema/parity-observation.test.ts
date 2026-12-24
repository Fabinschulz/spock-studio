import observationFixture from '@contracts/fixtures/engineering/modernization-parity-observation.json';
import { describe, expect, it } from 'vitest';

import { modernizationParityObservationSchema } from './parity-observation';

// A resposta vem do motor de verdade (teste de protocolo no motor, com os cenários executados nos dois lados).
describe('contrato do motor · comportamento observado de um par (fixture)', () => {
  it('traz os cenários conferidos e o desfecho de cada um, lido das duas execuções', () => {
    const { scenarios, observation, current } = modernizationParityObservationSchema.parse(observationFixture);

    expect(scenarios?.valid).toBe(true);
    expect(scenarios?.hash).toMatch(/^[0-9a-f]{64}$/);
    expect(observation?.scenarios.map((item) => [item.id, item.legacy.state, item.modern.state, item.outcome])).toEqual(
      [
        ['entrar', 'passed', 'passed', 'agree'],
        ['painel', 'passed', 'failed', 'diverge']
      ]
    );
    expect(observation?.totals).toEqual({ agree: 1, diverge: 1, noData: 0 });
    expect(observation?.facts).toEqual([
      { legacy: 'page /entrar', modern: 'page /entrar', passed: 1, failed: 0 },
      { legacy: 'page /painel', modern: 'page /painel', passed: 0, failed: 1 }
    ]);
    expect(observation?.author).toBe('person');
    expect(observation?.blindSpots.map((spot) => spot.kind)).toContain('observed_scope');
    expect(current).toBe(true);
  });

  it('não aceita desfecho fora do vocabulário nem observação sem ponto cego', () => {
    const validated = structuredClone(observationFixture) as { observation: { scenarios: { outcome: string }[] } };
    validated.observation.scenarios[0]!.outcome = 'validated';
    const silent = structuredClone(observationFixture) as { observation: { blindSpots: unknown[] } };
    silent.observation.blindSpots = [];

    expect(modernizationParityObservationSchema.safeParse(validated).success).toBe(false);
    expect(modernizationParityObservationSchema.safeParse(silent).success).toBe(false);
  });

  it('sem arquivo e sem observação os três campos vêm nulos', () => {
    const empty = modernizationParityObservationSchema.parse({ scenarios: null, observation: null, current: null });

    expect(empty).toEqual({ scenarios: null, observation: null, current: null });
  });
});
