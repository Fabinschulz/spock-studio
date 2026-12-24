import architectureFixture from '@contracts/fixtures/engineering/architecture.json';
import modernizationFixture from '@contracts/fixtures/engineering/modernization.json';
import { describe, expect, it } from 'vitest';

import { projectArchitectureSchema, projectModernizationSchema } from '@/shared/schema';

import {
  architectureAreaGroups,
  describeAnalysis,
  describeAssessment,
  describePlan
} from '../../domain/architecture-areas';

const architecture = projectArchitectureSchema.parse(architectureFixture).architecture;
const modernization = projectModernizationSchema.parse(modernizationFixture).modernization;

describe('describeAssessment', () => {
  it('sem leitura não diz nada: nunca um número que ela não confirmou', () => {
    expect(describeAssessment(null)).toBeUndefined();
  });

  it('diz quando não há avaliação gravada, quando ela falha e quando foi conferida', () => {
    expect(describeAssessment({ ...architecture, assessment: null })).toBe('Ainda não gravada');
    const failing = {
      ...architecture,
      assessment: {
        ...architecture.assessment!,
        valid: false,
        checks: architecture.assessment!.checks.map((check, index) => ({ ...check, passed: index !== 0 }))
      }
    };
    expect(describeAssessment(failing)).toBe('1 verificação falhando');
    expect(describeAssessment(architecture)).toBe('Conferida · 1 divergência');
  });
});

describe('describeAnalysis', () => {
  it('conta só as violações de direção, não os achados de tamanho e testes', () => {
    expect(describeAnalysis(architecture)).toBe('1 violação de direção');
    const clean = { ...architecture, report: { ...architecture.report, findings: [] } };
    expect(describeAnalysis(clean)).toBe('Sem violações de direção');
  });
});

describe('describePlan', () => {
  it('diz quando não há plano e quando ele não passou nas verificações', () => {
    expect(describePlan(null)).toBeUndefined();
    expect(describePlan({ ...modernization, plan: null })).toBe('Ainda não gravado');
    expect(describePlan({ ...modernization, plan: { ...modernization.plan!, valid: false } })).toBe(
      'Não passou nas verificações'
    );
  });

  it('conta o que aguarda a pessoa: passo pendente ou que mudou depois da decisão', () => {
    expect(describePlan(modernization)).toBe('2 passos · 1 aguarda você');
    const changed = {
      ...modernization,
      steps: modernization.steps.map((step) => ({ ...step, status: 'changed' as const }))
    };
    expect(describePlan(changed)).toBe('2 passos · 2 aguardam você');
    const decided = {
      ...modernization,
      steps: modernization.steps.map((step) => ({ ...step, status: 'approved' as const }))
    };
    expect(describePlan(decided)).toBe('2 passos');
  });
});

describe('architectureAreaGroups', () => {
  it('traz as quatro áreas, agrupadas em diagnóstico e evolução', () => {
    expect(architectureAreaGroups(null, null).map((group) => group.items.map((item) => item.id))).toEqual([
      ['assessment', 'analysis'],
      ['modernization', 'parity']
    ]);
  });

  it('a paridade fica ao lado do plano e não traz resumo: só é lida quando a pessoa abre', () => {
    const [, evolution] = architectureAreaGroups(null, modernization);
    expect(evolution!.items.map((item) => item.label)).toEqual(['Plano de modernização', 'Paridade']);
    expect(evolution!.items[1]!.detail).toBeUndefined();
  });
});
