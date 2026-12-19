import { describe, expect, it } from 'vitest';

import {
  evidenceHint,
  executionGlanceSummary,
  modelHint,
  stagesHint,
  timelineHint
} from '../../domain/execution-readings';

describe('execution-readings', () => {
  it('resume contagens reais sem inventar saude', () => {
    expect(executionGlanceSummary({ stages: 2, timeline: 5, evidence: 1, modelCalls: 3, tokens: 1200 })).toBe(
      '2 etapas no acompanhamento; 5 eventos na linha do tempo; 1 evidencia; 3 chamadas ao modelo (1200 tokens).'
    );
  });

  it('diz quando o modelo ainda nao tem contagem', () => {
    expect(executionGlanceSummary({ stages: 0, timeline: 0, evidence: 0, modelCalls: null, tokens: null })).toBe(
      '0 etapas no acompanhamento; 0 eventos na linha do tempo; 0 evidencias; uso do modelo ainda sem contagem.'
    );
  });

  it('mantem hints honestos para zero e sem dados', () => {
    expect(stagesHint(0)).toBe('Nenhuma ainda');
    expect(timelineHint(0)).toBe('Sem eventos');
    expect(evidenceHint(0)).toBe('Nenhuma');
    expect(modelHint(null, null)).toBe('Sem uso contado');
    expect(modelHint(2, 900)).toBe('900 tokens');
  });
});
