import { describe, expect, it } from 'vitest';

import planFixture from '@contracts/fixtures/golden/plan.json';
import { planSchema } from '@/shared/schema';

import { fileCount, hasHeldItems, summarizePlan } from '../../prepare-environment/prepare-summary';

const plan = planSchema.parse(planFixture);

describe('summarizePlan', () => {
  it('grava só criar e atualizar, o mesmo ponto de partida marcado em Configurar', () => {
    const summary = summarizePlan(plan);

    expect(summary.creates.every((change) => change.action === 'create')).toBe(true);
    expect(summary.updates.every((change) => change.action === 'update')).toBe(true);
    expect(fileCount(summary)).toBe(summary.creates.length + summary.updates.length);
    expect([...summary.input.approvedChangeIds].sort()).toEqual(
      [...summary.creates, ...summary.updates].map((change) => change.id).sort()
    );
    expect(fileCount(summary)).toBe(plan.changes.filter((c) => c.action === 'create' || c.action === 'update').length);
  });

  it('nunca aprova comando: instalar a estrutura de especificação é decisão da pessoa', () => {
    const summary = summarizePlan(plan);

    expect(plan.commands.length).toBeGreaterThan(0);
    expect(summary.input.approvedCommandIds).toEqual([]);
    expect(summary.held.commands).toBe(plan.commands.length);
  });

  it('conflito com arquivo da pessoa fica fora e é mantido, nunca substituído', () => {
    const summary = summarizePlan(plan);
    const conflicts = plan.changes.filter((change) => change.action === 'conflict');

    expect(summary.held.conflicts).toBe(conflicts.length);
    expect(summary.input.approvedChangeIds).not.toContain(conflicts[0]!.id);
    expect(Object.values(summary.input.resolutions).every((resolution) => resolution === 'keep')).toBe(true);
    expect(hasHeldItems(summary)).toBe(true);
  });

  it('remoção fica fora do que é gravado', () => {
    const withRemoval = {
      ...plan,
      changes: [...plan.changes, { ...plan.changes[1]!, id: 'chg-remove', action: 'remove' as const }]
    };
    const summary = summarizePlan(withRemoval);

    expect(summary.held.removals).toBe(1);
    expect(summary.input.approvedChangeIds).not.toContain('chg-remove');
  });

  it('um plano sem nada a criar ou atualizar não tem o que gravar', () => {
    const summary = summarizePlan({
      ...plan,
      changes: plan.changes.filter((c) => c.action === 'preserve'),
      commands: []
    });

    expect(fileCount(summary)).toBe(0);
    expect(hasHeldItems(summary)).toBe(false);
  });
});
