import discoveryFixture from '@contracts/fixtures/golden/discovery.json';
import { describe, expect, it } from 'vitest';

import { discoverySchema, type ConfigurationPlan } from '@/shared/schema';

import { initialJourneyState } from '../../constants/initial-journey-state';
import { configureGlanceSummary, glanceFromJourney, planFileCount } from '../../domain/configure-readings';

const discovery = discoverySchema.parse(discoveryFixture);

describe('configure-readings', () => {
  it('sem discovery deixa inventario e avisos como Sem dado', () => {
    const counts = glanceFromJourney(initialJourneyState, 0, null);
    expect(counts.inventory).toBeNull();
    expect(counts.warnings).toBeNull();
    expect(configureGlanceSummary(counts)).toBe('Ainda sem analise do projeto.');
  });

  it('com discovery pronta conta inventario, avisos e git', () => {
    const counts = glanceFromJourney(
      { ...initialJourneyState, discovery: { status: 'ready', data: discovery } },
      0,
      null
    );
    expect(counts.inventory).toBe(Object.values(discovery.inventory).reduce((sum, items) => sum + items.length, 0));
    expect(counts.warnings).toBe(discovery.warnings.length);
    expect(counts.gitChanges).toBe(discovery.git.isRepository ? discovery.git.changedPaths.length : 0);
  });

  it('na revisao conta arquivos do plano e aprovacoes', () => {
    const plan = {
      changes: [{ action: 'create' }, { action: 'preserve' }, { action: 'update' }],
      commands: [{}, {}]
    } as unknown as ConfigurationPlan;

    expect(planFileCount(plan)).toBe(2);

    const counts = glanceFromJourney(
      {
        ...initialJourneyState,
        step: 'review',
        plan: { status: 'ready', data: plan }
      },
      3,
      null
    );
    expect(counts.planFiles).toBe(2);
    expect(counts.planCommands).toBe(2);
    expect(counts.approvals).toBe(3);
    expect(configureGlanceSummary(counts)).toContain('3 aprovados');
  });
});
