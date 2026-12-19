import { describe, expect, it } from 'vitest';

import { baseIterations, baseReadiness, baseTask, done, noDecisions } from '@/test/cycle-engine';

import { deriveCycle } from '../../domain/cycle-stages';
import { deriveDeliveryEnd } from '../../domain/delivery-end';

const derive = (task = baseTask, iterations: typeof noDecisions | null = noDecisions) =>
  deriveDeliveryEnd(deriveCycle({ task, readiness: baseReadiness, iterations }));

const evaluated = done(baseTask, 'evidence_consolidation');

describe('deriveDeliveryEnd', () => {
  it('antes da avaliação da entrega não há fim de entrega', () => {
    expect(derive(baseTask)).toBeNull();
  });

  it('sem a leitura das decisões não afirma nada, nem com a avaliação feita', () => {
    expect(derive(evaluated, null)).toBeNull();
  });

  it('com a avaliação feita e nenhuma decisão, espera a pessoa e oferece as ações', () => {
    const end = derive(evaluated);
    expect(end).toMatchObject({ phase: 'awaiting_decision', label: 'Espera sua decisão', canAct: true });
    expect(end?.statement).toBe('Espera a sua decisão sobre a avaliação.');
  });

  it('aprovada a avaliação, diz só isso e que o pull request segue no provedor, sem ações', () => {
    const iterations = {
      ...baseIterations,
      decisions: [{ ...baseIterations.decisions[0]!, kind: 'approve_evaluation' as const }]
    };
    const end = derive(baseTask, iterations);
    expect(end).toMatchObject({ phase: 'approved', canAct: false });
    expect(end?.statement).toContain('O pull request e o merge seguem no provedor.');
  });

  it('alterações pedidas reabrem a entrega: o cartão diz isso e não oferece pedir de novo', () => {
    const end = derive(baseTask, baseIterations);
    expect(end).toMatchObject({ phase: 'changes_requested', canAct: false });
    expect(end?.statement).toContain('os passos afetados foram reabertos');
  });

  it('limite de iterações atingido trava e mantém as ações, que exigem subir o limite de propósito', () => {
    const end = derive(baseTask, { ...baseIterations, exhausted: true });
    expect(end).toMatchObject({ phase: 'exhausted', canAct: true });
  });
});
