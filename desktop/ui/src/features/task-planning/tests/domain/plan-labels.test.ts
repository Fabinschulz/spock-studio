import type { PlanContent, PlanItem } from '@/shared/schema';
import { describe, expect, it } from 'vitest';

import { approvalState, isGuessOnly, itemReadings, selectionDrift } from '../../domain/plan-labels';

const content = (over: Partial<PlanContent> = {}) =>
  ({ selection: ['A-1', 'A-2'], cycles: [], ...over }) as PlanContent;

describe('isGuessOnly', () => {
  it('só palpite não prova nada; qualquer fato ou observação tira a marca', () => {
    expect(isGuessOnly([])).toBe(false);
    expect(isGuessOnly([{ basis: 'inferred' }, { basis: 'inferred' }])).toBe(true);
    expect(isGuessOnly([{ basis: 'inferred' }, { basis: 'observed' }])).toBe(false);
    expect(isGuessOnly([{ basis: 'declared' }])).toBe(false);
  });
});

describe('approvalState', () => {
  it('aprova só versão proposta e sem ciclo', () => {
    expect(approvalState({ status: 'proposed', content: content() }).canApprove).toBe(true);
    expect(approvalState({ status: 'approved', content: content() }).canApprove).toBe(false);
    expect(approvalState({ status: 'superseded', content: content() })).toMatchObject({ canApprove: false });
    const cyclic = content({ cycles: [{ keys: ['A-1', 'A-2'], evidence: [] }] });
    expect(approvalState({ status: 'proposed', content: cyclic }).reason).toMatch(/circular/);
  });
});

describe('selectionDrift', () => {
  it('diz quem entrou e quem saiu desde a análise', () => {
    expect(selectionDrift(content(), ['A-2', 'A-3'])).toEqual({ added: ['A-3'], removed: ['A-1'] });
    expect(selectionDrift(content(), ['A-1', 'A-2'])).toEqual({ added: [], removed: [] });
  });
});

describe('itemReadings', () => {
  const noCriteria = 'Sem critérios de aceite mínimos.';
  const item = (over: Partial<PlanItem>) =>
    ({
      classification: 'blocked',
      reason: noCriteria,
      blockers: [{ kind: 'no_criteria', reason: noCriteria, evidence: [] }],
      risks: [
        { kind: 'no_criteria', level: 'high', detail: noCriteria, evidence: [] },
        { kind: 'no_files', level: 'low', detail: 'Nenhum arquivo identificado.', evidence: [] }
      ],
      ...over
    }) as PlanItem;

  it('tarefa bloqueada mostra cada bloqueio uma vez: no lugar do motivo e sem o risco que só o repete', () => {
    const readings = itemReadings(item({}));
    expect(readings.blockersAsReason).toBe(true);
    expect(readings.risks.map((risk) => risk.detail)).toEqual(['Nenhum arquivo identificado.']);
  });

  it('tarefa sem bloqueio segue com o motivo e todos os riscos', () => {
    const readings = itemReadings(item({ classification: 'independent', reason: 'Livre.', blockers: [] }));
    expect(readings.blockersAsReason).toBe(false);
    expect(readings.risks).toHaveLength(2);
  });
});
