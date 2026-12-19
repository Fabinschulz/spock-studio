import { describe, expect, it } from 'vitest';

import type { TaskEnvironment } from '@/shared/schema';

import type { TaskEnvironmentState } from '../../hooks/use-task-environment';
import { defaultPullRequestBase } from '../../domain/pull-request-base';

const ready = (base: string | null): TaskEnvironmentState => ({
  status: 'ready',
  environment: {
    projectId: 'p-000000000001',
    branch: 'spock/app-1-tarefa',
    state: 'ready',
    base,
    worktreePath: '/dados/tasks/x/worktree',
    briefPath: null,
    created: false,
    preparedAt: null
  } satisfies TaskEnvironment
});

describe('defaultPullRequestBase', () => {
  it('usa a base de onde o ambiente da tarefa partiu', () => {
    expect(defaultPullRequestBase(ready('develop'))).toBe('develop');
  });

  it('tira o prefixo do remoto, porque o provedor conhece a branch, não a referência local', () => {
    expect(defaultPullRequestBase(ready('origin/main'))).toBe('main');
  });

  it('tira a referência completa que o motor guarda, inclusive de uma tarefa empilhada', () => {
    expect(defaultPullRequestBase(ready('refs/remotes/origin/develop'))).toBe('develop');
    expect(defaultPullRequestBase(ready('refs/remotes/origin/spock/feat/APP-1-anterior'))).toBe(
      'spock/feat/APP-1-anterior'
    );
    expect(defaultPullRequestBase(ready('refs/heads/develop'))).toBe('develop');
  });

  it('sem ambiente ou sem base conhecida, não inventa: o motor usa a branch padrão do repositório', () => {
    expect(defaultPullRequestBase({ status: 'unknown' })).toBeUndefined();
    expect(defaultPullRequestBase({ status: 'absent' })).toBeUndefined();
    expect(defaultPullRequestBase(ready(null))).toBeUndefined();
    expect(defaultPullRequestBase(ready('  '))).toBeUndefined();
  });
});
