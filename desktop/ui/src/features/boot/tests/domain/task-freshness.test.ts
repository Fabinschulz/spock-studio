import { describe, expect, it } from 'vitest';

import type { ProjectIntegration } from '@/shared/schema';

import { needsSync, oldestSyncedAt, TASK_MAX_AGE_MS, taskSources } from '../../domain/task-freshness';

const NOW = Date.parse('2026-12-11T12:00:00Z');
const minutesAgo = (minutes: number) => new Date(NOW - minutes * 60_000).toISOString();

const source = (over: Partial<ProjectIntegration> & { syncedAt?: string | null } = {}): ProjectIntegration => {
  const { syncedAt = minutesAgo(1), ...rest } = over;
  return {
    id: 'i-1',
    projectId: 'p-1',
    connectionId: 'c-1',
    provider: 'jira',
    scope: { resource: 'ESM0036', resourceName: 'ESM0036', dataKinds: ['issues'] },
    policy: { feedsKnowledge: false, ide: 'none' },
    linkedAt: minutesAgo(10_000),
    connectionName: 'Jira',
    connectionStatus: 'connected',
    checkpoint: null,
    syncing: false,
    lastSync: null,
    items: { total: 1, byKind: {}, byStatusCategory: {}, lastSyncedAt: syncedAt },
    ...rest
  } as ProjectIntegration;
};

describe('taskSources', () => {
  it('só as fontes que trazem issues: pull request sozinho não alimenta a lista', () => {
    const jira = source();
    const prs = source({
      id: 'i-2',
      provider: 'github',
      scope: { resource: 'a/b', resourceName: 'a/b', dataKinds: ['pullRequests'] }
    });

    expect(taskSources([jira, prs])).toEqual([jira]);
  });
});

describe('oldestSyncedAt', () => {
  it('é a leitura da fonte mais velha: a lista só é tão nova quanto ela', () => {
    const old = minutesAgo(90);

    expect(oldestSyncedAt([source({ syncedAt: minutesAgo(2) }), source({ id: 'i-2', syncedAt: old })])).toBe(old);
  });

  it('é nula sem fonte e quando alguma nunca sincronizou: sem data confiável, não se diz "atualizado"', () => {
    expect(oldestSyncedAt([])).toBeNull();
    expect(oldestSyncedAt([source(), source({ id: 'i-2', syncedAt: null })])).toBeNull();
  });
});

describe('needsSync', () => {
  it('leitura dentro do prazo não sincroniza de novo', () => {
    expect(needsSync([source({ syncedAt: minutesAgo(3) })], NOW)).toBe(false);
  });

  it('leitura além do prazo sincroniza: foi o que deixou a lista com o status de semanas atrás', () => {
    expect(needsSync([source({ syncedAt: new Date(NOW - TASK_MAX_AGE_MS - 1).toISOString() })], NOW)).toBe(true);
    expect(needsSync([source({ syncedAt: minutesAgo(60 * 24 * 8) })], NOW)).toBe(true);
  });

  it('fonte que nunca sincronizou sincroniza', () => {
    expect(needsSync([source({ syncedAt: null })], NOW)).toBe(true);
  });

  it('uma fonte velha basta, mesmo com outra recente', () => {
    expect(needsSync([source(), source({ id: 'i-2', syncedAt: minutesAgo(120) })], NOW)).toBe(true);
  });

  it('não repete o que já está em curso, não insiste em fonte desconectada e nada faz sem fonte', () => {
    expect(needsSync([source({ syncedAt: minutesAgo(120), syncing: true })], NOW)).toBe(false);
    expect(needsSync([source({ syncedAt: minutesAgo(120), connectionStatus: 'error' })], NOW)).toBe(false);
    expect(needsSync([], NOW)).toBe(false);
  });
});
