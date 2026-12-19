import { act, renderHook, waitFor } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { CREDENTIAL_REJECTED, githubConnection, HEALTHY } from '@/test/fake-integration-engine';

import { useSetupStatus } from '../../setup-checklist/use-setup-status';

function client(connections: unknown[]): EngineClient {
  return {
    request: vi.fn(
      async (method: string, _params: Record<string, unknown>, schema: { parse: (value: unknown) => unknown }) => {
        if (method === 'model.status') return schema.parse({ configured: true, provider: 'anthropic' });
        if (method === 'connection.list') return schema.parse({ connections });
        throw new Error(`inesperado: ${method}`);
      }
    )
  } as unknown as EngineClient;
}

describe('começo da Home · passo de preparar', () => {
  it('refresh lê o estado do ambiente de novo: depois de gravar, o passo vira feito', async () => {
    let applied = false;
    const engine = {
      request: vi.fn(
        async (method: string, _params: Record<string, unknown>, schema: { parse: (value: unknown) => unknown }) => {
          if (method === 'model.status') return schema.parse({ configured: true, provider: 'anthropic' });
          if (method === 'connection.list') return schema.parse({ connections: [] });
          if (method === 'engineering.harness') return { applied };
          throw new Error(`inesperado: ${method}`);
        }
      )
    } as unknown as EngineClient;
    const { result } = renderHook(() => useSetupStatus(engine, 'p-1', true));

    await waitFor(() => expect(result.current.prepare).toBe(false));
    applied = true;
    act(() => result.current.refresh());

    await waitFor(() => expect(result.current.prepare).toBe(true));
  });
});

// O passo "ferramentas" segue a mesma regra do Boot: só conta a conexão que responde.
describe('começo da Home · passo de ferramentas', () => {
  it('conexão com a credencial recusada não conta como ferramenta pronta', async () => {
    const broken = { ...githubConnection, status: 'error', health: CREDENTIAL_REJECTED };
    const engine = client([broken]);
    const { result } = renderHook(() => useSetupStatus(engine, null, true));

    await waitFor(() => expect(result.current.tools).not.toBeNull());
    expect(result.current.tools).toBe(false);
  });

  it('basta uma conexão que responde', async () => {
    const broken = { ...githubConnection, id: 'conn-x', status: 'error', health: CREDENTIAL_REJECTED };
    const engine = client([broken, { ...githubConnection, health: HEALTHY }]);
    const { result } = renderHook(() => useSetupStatus(engine, null, true));

    await waitFor(() => expect(result.current.tools).toBe(true));
  });
});
