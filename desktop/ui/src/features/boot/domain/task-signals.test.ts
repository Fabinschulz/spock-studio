import type { LinkedItem, OpenWorkItem, WorkspaceEntry } from '@/shared/schema';
import { describe, expect, it } from 'vitest';

import { mentionsKey, NO_SIGNAL_SOURCES, signalsOf } from './task-signals';

const item = (over: Partial<OpenWorkItem> = {}): OpenWorkItem => ({
  source: 'jira',
  key: 'APP-12',
  title: 'Algo',
  type: 'Task',
  status: 'A fazer',
  statusCategory: 'todo',
  priority: null,
  url: '',
  updatedAt: '2026-12-09T12:00:00Z',
  assignees: [],
  ...over
});

const workspace = (branch: string, state: WorkspaceEntry['state'] = 'ready'): WorkspaceEntry => ({
  workspaceId: branch,
  projectId: 'p-1',
  branch,
  baseBranch: null,
  baseCommit: null,
  kind: 'local',
  repositoryUrl: null,
  preparedAt: null,
  state,
  assessment: { safe: true, reasons: [] },
  lastActivityAt: null
});

const linked = (externalId: string, ...states: string[]): LinkedItem => ({
  integrationId: 'i-1',
  provider: 'jira',
  kind: 'issues',
  externalId,
  available: true,
  title: null,
  status: null,
  statusCategory: null,
  runs: states.map((state, index) => ({ runId: `r-${index}`, kind: 'agent', state, startedAt: '2026-12-09T12:00:00Z' }))
});

describe('mentionsKey', () => {
  it('não confunde APP-12 com APP-123 nem com XAPP-12', () => {
    expect(mentionsKey('spock/feat/APP-12-frete', 'APP-12')).toBe(true);
    expect(mentionsKey('spock/feat/app-12-frete', 'APP-12')).toBe(true);
    expect(mentionsKey('spock/feat/APP-123-frete', 'APP-12')).toBe(false);
    expect(mentionsKey('spock/feat/XAPP-12-frete', 'APP-12')).toBe(false);
  });

  it('número solto de issue do GitHub não vira critério', () => {
    expect(mentionsKey('spock/fix/45-total', '45')).toBe(false);
  });
});

describe('signalsOf', () => {
  it('sem nenhuma fonte de dado não há selo: ausência de registro não diz que nada foi feito', () => {
    expect(signalsOf(item(), NO_SIGNAL_SOURCES)).toEqual([]);
    expect(signalsOf(item({ blockedBy: [], pullRequest: null }), { workspaces: [], runs: [] })).toEqual([]);
  });

  it('o pull request, o bloqueio e o ambiente saem do que o Spock já guarda', () => {
    const signals = signalsOf(
      item({
        blockedBy: ['APP-3', 'APP-4'],
        pullRequest: { source: 'github', number: '7', title: 'APP-12', state: 'draft', url: '' }
      }),
      { workspaces: [workspace('spock/feat/APP-12-frete')], runs: [] }
    );

    expect(signals.map((signal) => signal.label)).toEqual([
      'Bloqueada por APP-3, APP-4',
      'PR #7 rascunho',
      'Ambiente de tarefa criado'
    ]);
  });

  it('ambiente já descartado ou de outra tarefa não conta', () => {
    expect(signalsOf(item(), { workspaces: [workspace('spock/feat/APP-12-x', 'gone')], runs: [] })).toEqual([]);
    expect(signalsOf(item(), { workspaces: [workspace('spock/feat/APP-123-x')], runs: [] })).toEqual([]);
  });

  it('a execução vale pelo estado mais relevante e só para a mesma fonte e chave', () => {
    const label = (...states: string[]) =>
      signalsOf(item(), { workspaces: null, runs: [linked('APP-12', ...states)] })[0]?.label;

    expect(label('failed', 'running')).toBe('Execução em andamento');
    expect(label('failed', 'completed')).toBe('Já executada no Spock');
    expect(label('failed')).toBe('Execução sem conclusão');
    expect(signalsOf(item(), { workspaces: null, runs: [linked('APP-99', 'completed')] })).toEqual([]);
    expect(signalsOf(item({ source: 'github' }), { workspaces: null, runs: [linked('APP-12', 'completed')] })).toEqual(
      []
    );
  });
});
