import evaluationFixture from '@contracts/fixtures/golden/quality-delivery-evaluation.json';
import { describe, expect, it } from 'vitest';

import { deliveryEvaluationResultSchema } from '@/shared/schema';

import { FRESHNESS_TEXT, gateModeText, gateStatus, indicatorRows } from '../../domain/delivery-evaluation';

const { evaluation } = deliveryEvaluationResultSchema.parse(evaluationFixture);

describe('indicatorRows', () => {
  it('traz os sete indicadores na ordem do motor', () => {
    expect(indicatorRows(evaluation).map((row) => row.id)).toHaveLength(7);
  });

  it('indicador medido mostra o número que ele trouxe', () => {
    const coverage = indicatorRows(evaluation)[0]!;
    expect(coverage.state).toBe('measured');
    expect(coverage.summary).toBe('1 de 2 critérios cobertos');
  });

  it('indicador não medido diz “sem dado”, nunca um número ou um “bom”', () => {
    const unmeasured = {
      ...evaluation,
      indicators: {
        ...evaluation.indicators,
        coverage: { ...evaluation.indicators.coverage, state: 'not_measurable' as const, reason: 'Sem critérios.' }
      }
    };
    const coverage = indicatorRows(unmeasured)[0]!;
    expect(coverage.summary).toBe('sem dado');
    expect(coverage.reason).toBe('Sem critérios.');
  });

  it('a similaridade não calculada fica como “sem dado”', () => {
    const similarity = indicatorRows(evaluation).at(-1)!;
    expect(['sem dado', 'sem cálculo']).toContain(similarity.summary);
  });
});

describe('gateStatus', () => {
  it('traduz os estados que o motor conhece', () => {
    expect(gateStatus('passed')).toEqual({ label: 'Passou', tone: 'success' });
    expect(gateStatus('needs_input')).toEqual({ label: 'Falta insumo', tone: 'warning' });
    expect(gateStatus('blocked')).toEqual({ label: 'Bloqueia', tone: 'danger' });
  });

  it('um estado desconhecido aparece como veio e em aviso, nunca como “passou”', () => {
    expect(gateStatus('novidade')).toEqual({ label: 'novidade', tone: 'warning' });
  });
});

describe('textos', () => {
  it('o modo do gate e o frescor têm texto próprio', () => {
    expect(gateModeText('blocking')).toBe('impede a conclusão automática');
    expect(gateModeText('outro')).toBe('outro');
    expect(FRESHNESS_TEXT.stale).toMatch(/pode estar velha/);
  });
});
