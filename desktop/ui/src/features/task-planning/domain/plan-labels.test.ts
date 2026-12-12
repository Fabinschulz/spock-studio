import type { PlanContent } from '@/shared/schema';
import { describe, expect, it } from 'vitest';

import { approvalState, isGuessOnly, selectionDrift } from './plan-labels';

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
