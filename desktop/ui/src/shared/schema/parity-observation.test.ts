import observationFixture from '@contracts/fixtures/engineering/modernization-parity-observation.json';
import scenariosFixture from '@contracts/fixtures/engineering/modernization-parity-scenarios.json';
import { describe, expect, it } from 'vitest';

import { modernizationParityObservationSchema, modernizationParityScenariosSchema } from './parity-observation';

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

// A resposta vem do motor de verdade (teste de protocolo no motor), com os ids da fixture dos estados de paridade.
describe('contrato do motor · cenários de um par como a pessoa os lê (fixture)', () => {
  it('traz os passos de cada lado, com o caminho próprio contado, e os avisos de cada par', () => {
    const review = modernizationParityScenariosSchema.parse(scenariosFixture).scenarios;

    expect(review?.valid).toBe(true);
    expect(review?.contract).toBe('parity.scenarios.v2');
    expect(review?.capabilities).toBe('checked');
    expect(review?.scenarios.map((item) => [item.id, item.legacy.ownSteps, item.modern.ownSteps])).toEqual([
      ['entrar', 2, 1],
      ['cliente-novo', 0, 0],
      ['pedidos-na-ajuda', 0, 0],
      ['tela-antiga', 0, 0]
    ]);
    const [own, written, unproposed, unknown] = review!.scenarios;
    expect(own!.legacy.steps.map((step) => step.kind)).toEqual(['open', 'click', 'wait_visible']);
    expect(own!.modern.steps.map((step) => step.kind)).toEqual(['open', 'wait_visible']);
    expect(written!.writes).toEqual([{ method: 'POST', path: '/api/clientes' }]);
    expect(review!.scenarios.map((item) => item.notes.map((note) => note.code))).toEqual([
      [],
      ['PAIR_NOT_SUSTAINING'],
      ['PAIR_NOT_PROPOSED'],
      ['LEGACY_CAPABILITY_UNKNOWN']
    ]);
    expect(unproposed!.modernCapability?.path).toBe('/ajuda');
    expect(unknown!.legacyCapability).toBeNull();
  });

  it('sem arquivo vem nulo, e uma conferência fora do vocabulário não passa', () => {
    const withResult = structuredClone(scenariosFixture) as { scenarios: { capabilities: string } };
    withResult.scenarios.capabilities = 'validated';

    expect(modernizationParityScenariosSchema.parse({ scenarios: null })).toEqual({ scenarios: null });
    expect(modernizationParityScenariosSchema.safeParse(withResult).success).toBe(false);
  });
});
