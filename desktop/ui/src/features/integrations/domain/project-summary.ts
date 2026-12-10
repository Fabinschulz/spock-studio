import type { Tone } from '@/shared/components';
import type { Connector, ProjectIntegration } from '@/shared/schema';

export interface ProjectSummary {
  state: { label: string; tone: Tone };
  /** Nomes das fontes que o projeto lê, sem repetir. */
  sources: string[];
  /** A leitura mais recente entre as fontes; nulo se nada foi lido ainda. */
  lastSyncAt: string | null;
}

/**
 * A situação do projeto lida dos vínculos que o motor já devolve: o pior estado vence, para o que pede ação não ficar
 * escondido atrás de um «em dia» das outras fontes.
 */
export function summarizeProject(
  integrations: readonly ProjectIntegration[],
  connectors: readonly Connector[]
): ProjectSummary {
  const nameOf = (provider: string) =>
    connectors.find((connector) => connector.provider === provider)?.name ?? provider;
  const sources = [...new Set(integrations.map((integration) => nameOf(integration.provider)))];
  const dates = integrations.map((integration) => integration.items.lastSyncedAt).filter((date) => date !== null);
  // As datas do motor são ISO 8601 no mesmo fuso: a ordem do texto é a ordem do tempo.
  const lastSyncAt = dates.length === 0 ? null : dates.reduce((latest, date) => (date > latest ? date : latest));

  if (integrations.length === 0) return { state: { label: 'Sem vínculos', tone: 'neutral' }, sources, lastSyncAt };
  if (integrations.some((integration) => integration.syncing))
    return { state: { label: 'Sincronizando', tone: 'info' }, sources, lastSyncAt };
  const needsAttention = integrations.some(
    (integration) =>
      integration.connectionStatus !== 'connected' ||
      integration.lastSync?.status === 'failed' ||
      integration.lastSync?.status === 'partial'
  );
  return needsAttention
    ? { state: { label: 'Requer atenção', tone: 'warning' }, sources, lastSyncAt }
    : { state: { label: 'Em dia', tone: 'success' }, sources, lastSyncAt };
}
