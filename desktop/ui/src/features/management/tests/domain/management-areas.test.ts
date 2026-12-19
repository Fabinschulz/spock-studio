import { describe, expect, it } from 'vitest';

import type { ProjectIntegration, ProjectRisks } from '@/shared/schema';
import { syncedIntegration } from '@/test/fake-integration-engine';

import {
  availableAreas,
  describeOverview,
  describeRisks,
  describeSources,
  effectiveArea,
  managementAreaGroups,
  type ManagementReading
} from '../../domain/management-areas';

const risks = (count: number): ProjectRisks =>
  ({
    hasData: true,
    risks: Array.from({ length: count }, (_, index) => ({ id: `r${index}` }))
  }) as unknown as ProjectRisks;

const reading = (overrides: Partial<ManagementReading> = {}): ManagementReading => ({
  integrations: [syncedIntegration as ProjectIntegration],
  risks: risks(2),
  attention: { hasData: true, items: [{ id: 'risks', text: '2 riscos ativos.' }] },
  oldestReadAt: null,
  ...overrides
});

describe('descrições da lista lateral', () => {
  it('sem leitura não dizem nada: nunca um número que ela não confirmou', () => {
    expect(describeOverview(null)).toBeUndefined();
    expect(describeRisks(null)).toBeUndefined();
    expect(describeSources(null)).toBeUndefined();
  });

  it('a visão geral conta os pontos de atenção e diz quando não há nenhum ou não há dado', () => {
    expect(describeOverview(reading())).toBe('1 ponto de atenção');
    expect(describeOverview(reading({ attention: { hasData: true, items: [] } }))).toBe('Nada pede atenção');
    expect(describeOverview(reading({ attention: { hasData: false, items: [] } }))).toBe('Sem dados sincronizados');
  });

  it('os riscos contam os ativos; sem dado sincronizado, a ausência é dita e não vira zero', () => {
    expect(describeRisks(reading())).toBe('2 riscos ativos');
    expect(describeRisks(reading({ risks: risks(1) }))).toBe('1 risco ativo');
    expect(describeRisks(reading({ risks: risks(0) }))).toBe('Sem riscos ativos');
    expect(describeRisks(reading({ risks: { hasData: false, risks: [] } as unknown as ProjectRisks }))).toBe(
      'Sem dados sincronizados'
    );
  });

  it('as fontes contam as ferramentas vinculadas', () => {
    expect(describeSources(reading())).toBe('1 fonte vinculada');
    expect(describeSources(reading({ integrations: [] }))).toBe('0 fontes vinculadas');
  });
});

describe('managementAreaGroups', () => {
  const ids = (groups: ReturnType<typeof managementAreaGroups>) =>
    groups.map((group) => group.items.map((item) => item.id));

  it('traz as cinco áreas, agrupadas em andamento e registro e dados', () => {
    expect(ids(managementAreaGroups(null))).toEqual([
      ['overview', 'deliveries', 'risks'],
      ['decisions', 'sources']
    ]);
    expect(ids(managementAreaGroups(reading()))).toEqual([
      ['overview', 'deliveries', 'risks'],
      ['decisions', 'sources']
    ]);
  });

  it('sem ferramenta vinculada só ficam a visão geral e as decisões', () => {
    const none = reading({ integrations: [] });
    expect(ids(managementAreaGroups(none))).toEqual([['overview'], ['decisions']]);
    expect(availableAreas(none)).toEqual(['overview', 'decisions']);
    expect(availableAreas(reading())).toBeNull();
  });
});

describe('effectiveArea', () => {
  it('mantém a área escolhida e volta para a visão geral quando ela deixou de existir', () => {
    expect(effectiveArea('risks', null)).toBe('risks');
    expect(effectiveArea('risks', reading())).toBe('risks');
    expect(effectiveArea('risks', reading({ integrations: [] }))).toBe('overview');
    expect(effectiveArea('decisions', reading({ integrations: [] }))).toBe('decisions');
  });
});
