import deliveryFixture from '@contracts/fixtures/golden/quality-delivery-evaluation.json';
import { describe, expect, it } from 'vitest';

import { deliveryEvaluationResultSchema } from './quality-delivery';

// A resposta vem do motor de verdade (teste de contrato no motor): o desenho do cliente não é escrito à mão.
describe('contrato do motor · avaliação final da entrega (fixture golden)', () => {
  const { evaluation } = deliveryEvaluationResultSchema.parse(deliveryFixture);

  it('traz os sete indicadores separados, sem nota única', () => {
    expect(Object.keys(evaluation.indicators).sort()).toEqual([
      'code',
      'confidence',
      'coverage',
      'plan',
      'risk',
      'similarity',
      'tests'
    ]);
    expect(Object.keys(evaluation).some((key) => /score|nota/i.test(key))).toBe(false);
  });

  it('cada indicador diz o método com versão, as fontes e os limites', () => {
    for (const indicator of Object.values(evaluation.indicators)) {
      expect(indicator.method).toMatch(/^[a-z-]+\/\d+:/);
      expect(Array.isArray(indicator.sources)).toBe(true);
      expect(indicator.limitations.length).toBeGreaterThan(0);
    }
  });

  it('a similaridade semântica não está implementada e diz o motivo; sem teste observado a execução diz isso', () => {
    expect(evaluation.indicators.similarity).toMatchObject({ state: 'not_implemented', reason: expect.any(String) });
    expect(evaluation.indicators.tests.execution).toBe('tests_not_observed');
  });

  it('cada gate traz o porquê, o modo e se faz parte do piso', () => {
    expect(evaluation.gates.results.map((gate) => gate.id)).toEqual([
      'DG-001',
      'DG-002',
      'DG-003',
      'DG-004',
      'DG-005',
      'DG-006',
      'DG-007'
    ]);
    for (const gate of evaluation.gates.results) expect(gate.why.length).toBeGreaterThan(0);
    expect(evaluation.gates.results.filter((gate) => gate.mandatory).map((gate) => gate.id)).toEqual([
      'DG-002',
      'DG-003',
      'DG-004',
      'DG-007'
    ]);
  });
});

// Achado na prova real: revisão de ramo ou de commit (a que o ambiente da tarefa roda) não tem árvore de trabalho, o motor manda
// `hash: null` na fonte da revisão e a UI recusava a avaliação inteira, deixando Cobertura e Confiança "Sem dado".
describe('contrato do motor · fonte sem hash (revisão de ramo ou de commit)', () => {
  const withoutHash = structuredClone(deliveryFixture) as typeof deliveryFixture;
  const sources = Object.values(withoutHash.evaluation.indicators).flatMap((indicator) =>
    'sources' in indicator ? (indicator.sources as { hash: string | null }[]) : []
  );
  for (const source of sources.slice(0, 2)) source.hash = null;

  it('aceita a avaliação e mantém o hash nulo como veio', () => {
    const { evaluation } = deliveryEvaluationResultSchema.parse(withoutHash);
    const parsed = Object.values(evaluation.indicators).flatMap((indicator) => indicator.sources);

    expect(parsed.filter((source) => source.hash === null).length).toBe(Math.min(2, sources.length));
  });
});
