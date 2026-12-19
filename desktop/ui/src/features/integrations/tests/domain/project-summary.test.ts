import type { Connector, ProjectIntegration } from '@/shared/schema';
import { describe, expect, it } from 'vitest';

import { summarizeProject } from '../../domain/project-summary';

const connectors = [
  { provider: 'github', name: 'GitHub' },
  { provider: 'jira', name: 'Jira Cloud' }
] as Connector[];
const integration = (patch: Partial<ProjectIntegration> & { lastSyncedAt?: string | null }) => {
  const { lastSyncedAt = null, ...rest } = patch;
  return {
    provider: 'github',
    connectionStatus: 'connected',
    syncing: false,
    lastSync: null,
    items: { total: 0, byKind: {}, byStatusCategory: {}, lastSyncedAt },
    ...rest
  } as ProjectIntegration;
};

describe('summarizeProject', () => {
  it('sem vínculos, a situação é «Sem vínculos» e nada foi lido', () => {
    expect(summarizeProject([], connectors)).toEqual({
      state: { label: 'Sem vínculos', tone: 'neutral' },
      sources: [],
      lastSyncAt: null
    });
  });

  it('o pior estado vence e a última leitura é a mais recente entre as fontes', () => {
    const summary = summarizeProject(
      [
        integration({ lastSyncedAt: '2026-12-01T10:00:00Z' }),
        integration({ provider: 'jira', connectionStatus: 'error', lastSyncedAt: '2026-12-03T10:00:00Z' })
      ],
      connectors
    );
    expect(summary.state).toEqual({ label: 'Requer atenção', tone: 'warning' });
    expect(summary.sources).toEqual(['GitHub', 'Jira Cloud']);
    expect(summary.lastSyncAt).toBe('2026-12-03T10:00:00Z');
  });

  it('sincronizando tem prioridade, e uma fonte saudável diz «Em dia»', () => {
    expect(summarizeProject([integration({ syncing: true })], connectors).state.label).toBe('Sincronizando');
    expect(summarizeProject([integration({})], connectors).state).toEqual({ label: 'Em dia', tone: 'success' });
  });

  it('uma sincronização parcial ou com falha pede atenção', () => {
    const lastSync = { status: 'partial' } as ProjectIntegration['lastSync'];
    expect(summarizeProject([integration({ lastSync })], connectors).state.tone).toBe('warning');
  });
});
