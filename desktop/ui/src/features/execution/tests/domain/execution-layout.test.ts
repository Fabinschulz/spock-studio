import { describe, expect, it } from 'vitest';

import type { WorkflowSnapshot } from '@/shared/schema';

import { deriveExecutionLayout, deriveGlanceCounts } from '../../domain/execution-layout';

type Result = NonNullable<WorkflowSnapshot['result']>;

const result = (extra: Partial<Result> = {}): Result => ({
  kind: 'workflow',
  summary: 'Pronto.',
  evidence: [],
  limitations: [],
  ...extra
});

const none = { stages: 0, timeline: 0, evidence: 0 };

describe('deriveExecutionLayout', () => {
  it('sem resultado nem registro, so o Resumo existe e nada de observabilidade aparece', () => {
    const layout = deriveExecutionLayout('running', null, none);

    expect(layout.tabs.map((tab) => tab.id)).toEqual(['summary']);
    expect(layout.showObservability).toBe(false);
    expect(layout.ledgerPhase).toBe('working');
  });

  it('com resultado ganha a aba de Evidencias, e a contagem de evidencias vira o selo dela', () => {
    const layout = deriveExecutionLayout('completed', result(), { ...none, evidence: 3 });

    expect(layout.tabs).toEqual([
      { id: 'summary', label: 'Resumo' },
      { id: 'evidence', label: 'Evidências e avaliação', badge: 3 }
    ]);
  });

  it('as etapas ficam no Resumo enquanto a execucao anda e viram detalhe tecnico depois de pronta', () => {
    const counts = { ...none, stages: 4 };

    const live = deriveExecutionLayout('awaiting_approval', null, counts);
    expect(live.liveLedger).toBe(true);
    expect(live.ledgerPhase).toBe('waiting');
    expect(live.hasDetailsTab).toBe(false);

    const done = deriveExecutionLayout('completed', result(), counts);
    expect(done.liveLedger).toBe(false);
    expect(done.ledgerPhase).toBe('done');
    expect(done.hasDetailsTab).toBe(true);
  });

  it('conta so as limitacoes que afetam o resultado', () => {
    const layout = deriveExecutionLayout(
      'completed_with_limitations',
      result({
        limitations: [
          { code: 'EMBEDDINGS_NOT_READY', message: 'Informativa.' },
          { code: 'SOMETHING_WEAK', message: 'Afeta.' }
        ]
      }),
      none
    );

    expect(layout.showLimitations).toBe(true);
    expect(layout.affectingLimitations).toBe(1);
  });
});

describe('deriveGlanceCounts', () => {
  it('soma os tokens e deixa o modelo sem contagem quando o motor nao a registrou', () => {
    const withUsage = result({ usage: { modelCalls: 2, inputTokens: 100, outputTokens: 20 } });
    const counts = { stages: 1, timeline: 2, evidence: 0 };

    expect(deriveGlanceCounts(deriveExecutionLayout('completed', withUsage, counts), withUsage, counts)).toEqual({
      ...counts,
      modelCalls: 2,
      tokens: 120
    });
    expect(deriveGlanceCounts(deriveExecutionLayout('completed', result(), counts), result(), counts)).toEqual({
      ...counts,
      modelCalls: null,
      tokens: null
    });
  });

  it('e nulo quando nada foi registrado', () => {
    expect(deriveGlanceCounts(deriveExecutionLayout('running', null, none), null, none)).toBeNull();
  });
});
