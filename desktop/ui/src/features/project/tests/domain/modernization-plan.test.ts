import modernizationFixture from '@contracts/fixtures/engineering/modernization.json';
import upgradeFixture from '@contracts/fixtures/engineering/modernization-upgrade.json';
import { describe, expect, it } from 'vitest';

import { projectModernizationSchema } from '@/shared/schema';

import { planLifecycle, scopeLabel, supportTone, upgradePath, versionSummary } from '../../domain/modernization-plan';

const withPlan = projectModernizationSchema.parse(modernizationFixture).modernization;
const withUpgrades = projectModernizationSchema.parse(upgradeFixture).modernization;

describe('planLifecycle', () => {
  it('sem plano: não criado', () => {
    expect(planLifecycle({ ...withPlan, plan: null })).toBe('not-created');
  });

  it('plano inválido: em preparação', () => {
    expect(planLifecycle({ ...withPlan, plan: { ...withPlan.plan!, valid: false } })).toBe('preparing');
  });

  it('plano válido com passos pendentes: aguardando aprovação', () => {
    expect(planLifecycle(withPlan)).toBe('awaiting-approval');
  });

  it('todos os passos decididos: aprovado', () => {
    expect(
      planLifecycle({
        ...withPlan,
        steps: withPlan.steps.map((step) => ({ ...step, status: 'approved' as const }))
      })
    ).toBe('approved');
  });
});

describe('versionSummary', () => {
  it('conta total, sem suporte, legado suportado e parcialmente validado', () => {
    expect(versionSummary(withUpgrades.versions)).toEqual({
      total: 3,
      unsupported: 3,
      legacySupported: 0,
      partial: 0
    });
    expect(
      versionSummary([
        { ...withUpgrades.versions[0]!, status: 'maintenance', statusLabel: 'Legado suportado' },
        { ...withUpgrades.versions[1]!, status: 'partial', statusLabel: 'Parcialmente validado' },
        { ...withUpgrades.versions[2]!, status: 'end-of-life', statusLabel: 'Legado sem suporte' }
      ])
    ).toEqual({ total: 3, unsupported: 1, legacySupported: 1, partial: 1 });
  });
});

describe('support helpers', () => {
  it('mapeia o tom e o escopo sem inventar rótulos', () => {
    expect(supportTone('end-of-life')).toBe('danger');
    expect(supportTone('maintenance')).toBe('warning');
    expect(supportTone('partial')).toBe('warning');
    expect(scopeLabel('.')).toBe('raiz');
    expect(scopeLabel('api')).toBe('api');
    expect(upgradePath(withUpgrades.versions[0]!)).toBe('6.0 → 8.0 → 10.0');
  });
});
