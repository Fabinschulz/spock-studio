import type { WorkspaceListGroup } from '@/shared/components';
import type { ProjectIntegration, ProjectMetrics, ProjectRisks } from '@/shared/schema';
import { plural } from '@/shared/utils';

import { summarizeActivity } from './activity-summary';
import { summarizeAttention, type Attention } from './attention';

/** As áreas da tela Andamento: cada uma é um painel na área central. */
export type ManagementAreaId = 'overview' | 'deliveries' | 'risks' | 'decisions' | 'sources';

export const DEFAULT_MANAGEMENT_AREA: ManagementAreaId = 'overview';

/** O que a leitura das fontes trouxe; a lista lateral só descreve as áreas depois que ela chega. */
export interface ManagementReading {
  integrations: ProjectIntegration[];
  risks: ProjectRisks;
  attention: Attention;
  oldestReadAt: string | null;
}

/** Junta o que o motor já calculou no que a lista lateral e a faixa de atenção precisam; nada é derivado de novo. */
export function readingOf({
  integrations,
  metrics,
  risks
}: {
  integrations: ProjectIntegration[];
  metrics: ProjectMetrics;
  risks: ProjectRisks;
}): ManagementReading {
  const { oldestReadAt } = summarizeActivity(integrations);
  return { integrations, risks, oldestReadAt, attention: summarizeAttention({ risks, metrics, oldestReadAt }) };
}

export function describeOverview(reading: ManagementReading | null): string | undefined {
  if (!reading) return undefined;
  const { attention } = reading;
  if (!attention.hasData) return 'Sem dados sincronizados';
  if (attention.items.length === 0) return 'Nada pede atenção';
  return plural(attention.items.length, 'ponto de atenção', 'pontos de atenção');
}

export function describeRisks(reading: ManagementReading | null): string | undefined {
  if (!reading) return undefined;
  const { risks } = reading;
  if (!risks.hasData) return 'Sem dados sincronizados';
  return risks.risks.length === 0 ? 'Sem riscos ativos' : plural(risks.risks.length, 'risco ativo', 'riscos ativos');
}

export function describeSources(reading: ManagementReading | null): string | undefined {
  if (!reading) return undefined;
  return plural(reading.integrations.length, 'fonte vinculada', 'fontes vinculadas');
}

/** Sem ferramenta vinculada só há o que dizer sobre a falta dela e o que se decidiu à mão: as outras áreas não têm o que mostrar. */
const WITHOUT_SOURCES: readonly ManagementAreaId[] = ['overview', 'decisions'];

export function availableAreas(reading: ManagementReading | null): readonly ManagementAreaId[] | null {
  return reading && reading.integrations.length === 0 ? WITHOUT_SOURCES : null;
}

/** A área escolhida, ou a primeira quando ela deixou de existir (as fontes foram lidas e não há nenhuma). */
export function effectiveArea(area: ManagementAreaId, reading: ManagementReading | null): ManagementAreaId {
  return availableAreas(reading)?.includes(area) === false ? DEFAULT_MANAGEMENT_AREA : area;
}

/**
 * A lista lateral. Cada detalhe só aparece quando a leitura chegou: sem leitura o item fica só com o nome, nunca com um número
 * inventado.
 */
export function managementAreaGroups(reading: ManagementReading | null): WorkspaceListGroup[] {
  const allowed = availableAreas(reading);
  const groups: WorkspaceListGroup[] = [
    {
      id: 'progress',
      label: 'Andamento',
      items: [
        { id: 'overview', label: 'Visão geral', detail: describeOverview(reading) },
        { id: 'deliveries', label: 'Entregas' },
        { id: 'risks', label: 'Riscos', detail: describeRisks(reading) }
      ]
    },
    {
      id: 'record',
      label: 'Registro e dados',
      items: [
        { id: 'decisions', label: 'Decisões' },
        { id: 'sources', label: 'Fontes', detail: describeSources(reading) }
      ]
    }
  ];
  if (!allowed) return groups;
  return groups
    .map((group) => ({ ...group, items: group.items.filter((item) => allowed.includes(item.id as ManagementAreaId)) }))
    .filter((group) => group.items.length > 0);
}
