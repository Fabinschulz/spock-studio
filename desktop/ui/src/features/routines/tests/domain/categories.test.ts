import { describe, expect, it } from 'vitest';

import type { RoutineStepOption, RoutineTemplate } from '@/shared/schema';

import {
  categoryIdOf,
  groupTemplates,
  routineIconName,
  routineTone,
  stepNames,
  templateCategory
} from '../../domain/categories';

const steps: RoutineStepOption[] = [
  {
    capabilityId: 'engineering.project_overview',
    name: 'Resumo do projeto',
    description: '',
    domain: 'engineering',
    method: 'engineering.profile',
    operation: 'read'
  },
  {
    capabilityId: 'management.report',
    name: 'Relatório do projeto',
    description: '',
    domain: 'management',
    method: 'management.report',
    operation: 'read'
  },
  {
    capabilityId: 'platform.timeline',
    name: 'Linha do tempo',
    description: '',
    domain: 'platform',
    method: 'timeline.read',
    operation: 'read'
  }
];

const templates: RoutineTemplate[] = [
  {
    id: 'tpl-project-overview',
    name: 'Resumo do projeto',
    description: 'Perfil e Harness',
    steps: [{ id: 's1', capabilityId: 'engineering.project_overview', input: {}, onFailure: 'stop', retryLimit: 0 }]
  },
  {
    id: 'tpl-project-report',
    name: 'Relatório do projeto',
    description: 'Relatório',
    steps: [{ id: 's1', capabilityId: 'management.report', input: {}, onFailure: 'stop', retryLimit: 0 }]
  },
  {
    id: 'tpl-recent-activity',
    name: 'Atividade recente',
    description: 'Timeline',
    steps: [{ id: 's1', capabilityId: 'platform.timeline', input: {}, onFailure: 'stop', retryLimit: 0 }]
  }
];

describe('categories', () => {
  it('usa o domínio do catálogo e cai no prefixo do id', () => {
    expect(categoryIdOf('engineering.project_overview', 'engineering')).toBe('engineering');
    expect(categoryIdOf('management.report')).toBe('management');
    expect(categoryIdOf('algo.novo', 'desconhecido')).toBe('other');
  });

  it('agrupa modelos pela categoria real do primeiro passo', () => {
    const groups = groupTemplates(templates, steps);
    expect(groups.map((group) => group.category.id)).toEqual(['engineering', 'management', 'platform']);
    expect(groups[0]!.templates).toHaveLength(1);
    expect(templateCategory(templates[1]!, new Map(steps.map((s) => [s.capabilityId, s]))).id).toBe('management');
  });

  it('resolve os nomes dos passos pelo catálogo', () => {
    const byId = new Map(steps.map((step) => [step.capabilityId, step]));
    expect(stepNames(templates[0]!, byId)).toEqual(['Resumo do projeto']);
    expect(stepNames(templates[2]!, byId)).toEqual(['Linha do tempo']);
  });

  it('escolhe ícone e tinta da rotina salva pelo domínio do primeiro passo', () => {
    const byId = new Map(steps.map((step) => [step.capabilityId, step]));
    expect(routineIconName('management.report', byId)).toBe('management');
    expect(routineTone('management.report', byId)).toBe('warning');
    expect(routineIconName(undefined, byId)).toBe('database');
    expect(routineTone(undefined, byId)).toBe('neutral');
  });
});
