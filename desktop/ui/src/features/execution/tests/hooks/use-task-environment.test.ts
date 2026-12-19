import taskEnvironmentFixture from '@contracts/fixtures/taskenv/status.json';
import { act, renderHook, waitFor } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import type { EngineClient } from '@/shared/api';

import { useTaskEnvironment } from '../../hooks/use-task-environment';

describe('useTaskEnvironment', () => {
  it('reload relê o ambiente que outro caminho criou, sem preparar nada', async () => {
    const methods: string[] = [];
    let created = false;
    const client = {
      async request(method: string, _params: unknown, schema: { parse: (value: unknown) => unknown }) {
        methods.push(method);
        const environment = created
          ? taskEnvironmentFixture.environment
          : {
              ...taskEnvironmentFixture.environment,
              state: 'absent',
              worktreePath: null,
              briefPath: null,
              base: null,
              created: false,
              preparedAt: null
            };
        return schema.parse({ environment });
      }
    } as unknown as EngineClient;

    const { result } = renderHook(() => useTaskEnvironment(client, 'p-1', 'spock/app-123-corrigir-timeout', true));
    await waitFor(() => expect(result.current.state.status).toBe('absent'));

    created = true;
    act(() => result.current.reload());

    await waitFor(() => expect(result.current.state.status).toBe('ready'));
    expect(methods).toEqual(['taskenv.status', 'taskenv.status']);
  });
});
