import { describe, expect, it } from 'vitest';

import { deriveGuide } from '../../domain/run-guide';
import { base, completed, result, started } from '../support/run-guide-fixtures';

describe('deriveGuide · o pedido e o que foi feito', () => {
  const asked = { goal: 'Adicionar timeout', impact: true, requiresApproval: false, useModel: true };
  const finished = base({ state: 'completed', events: [started('architecture'), completed('architecture')] });

  it('avisa quando pediu o modelo e a execução não o usou', () => {
    const guide = deriveGuide({
      ...finished,
      request: asked,
      result: result({ impact: { schema: 'engineering.impact.v1', areas: ['projeto'], risks: [], evidence: [] } })
    });
    expect(guide.checks).toEqual([
      expect.objectContaining({ id: 'model', state: 'warning' }),
      expect.objectContaining({ id: 'impact', state: 'ok' })
    ]);
  });

  it('confirma o modelo quando ele rodou', () => {
    const guide = deriveGuide({
      ...finished,
      request: asked,
      result: result({ usage: { modelCalls: 2, inputTokens: 10, outputTokens: 5 } })
    });
    expect(guide.checks.find((c) => c.id === 'model')).toMatchObject({ state: 'ok' });
    expect(guide.checks.find((c) => c.id === 'impact')).toMatchObject({ state: 'warning' });
  });

  it('sem modelo, diz como pedir uma análise com modelo', () => {
    const guide = deriveGuide({ ...finished, request: { ...asked, useModel: false } });
    expect(guide.checks[0]?.text).toMatch(/marque “Usar modelo”/);
  });

  it('avisa quando exigiu aprovação e a execução terminou sem pausar', () => {
    const guide = deriveGuide({ ...finished, request: { ...asked, useModel: false, requiresApproval: true } });
    expect(guide.checks.find((c) => c.id === 'approval')).toMatchObject({ state: 'warning' });
  });

  it('sem o pedido lembrado, ainda diz que rodou sem modelo e não compara nada', () => {
    const guide = deriveGuide(finished);
    expect(guide.checks).toEqual([expect.objectContaining({ id: 'model', state: 'info' })]);
  });

  it('enquanto roda, não cobra o que ainda não aconteceu', () => {
    const guide = deriveGuide(base({ request: asked }));
    expect(guide.checks).toEqual([]);
  });
});
