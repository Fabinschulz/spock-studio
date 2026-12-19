import { describe, expect, it } from 'vitest';

import { deriveGuide } from '../../domain/run-guide';
import { base, finishedWithEvidence, result } from '../support/run-guide-fixtures';

describe('deriveGuide · ações e resultado de relance', () => {
  it('enquanto roda não oferece nada; esperando aprovação, leva até ela', () => {
    expect(deriveGuide(base()).actions).toEqual([]);
    expect(deriveGuide(base({ state: 'awaiting_approval' })).actions).toEqual(['jump-approval']);
  });

  it('sem modelo e com modelo configurado, oferece refazer com ele; sem configurar, oferece configurar', () => {
    expect(deriveGuide(finishedWithEvidence({ modelConfigured: true })).actions).toEqual([
      'implement',
      'see-result',
      'retry-with-model',
      'new-request'
    ]);
    expect(deriveGuide(finishedWithEvidence({ modelConfigured: false })).actions).toEqual([
      'implement',
      'see-result',
      'configure-model',
      'new-request'
    ]);
  });

  it('não adivinha enquanto o motor não disse se há modelo', () => {
    expect(deriveGuide(finishedWithEvidence({ modelConfigured: null })).actions).toEqual([
      'implement',
      'see-result',
      'new-request'
    ]);
  });

  it('com modelo já usado não oferece configurar nem refazer', () => {
    const used = finishedWithEvidence({
      modelConfigured: true,
      result: result({
        usage: { modelCalls: 1, inputTokens: 1, outputTokens: 1 },
        impact: { schema: 'engineering.impact.v1', areas: ['servico'], risks: [], evidence: [] }
      })
    });
    expect(deriveGuide(used).actions).toEqual(['implement', 'see-result', 'new-request']);
  });

  it('falha e cancelamento oferecem tentar de novo', () => {
    expect(deriveGuide(base({ state: 'failed' })).actions).toEqual(['retry', 'new-request']);
    expect(deriveGuide(base({ state: 'cancelled' })).actions).toEqual(['retry', 'new-request']);
  });
});
