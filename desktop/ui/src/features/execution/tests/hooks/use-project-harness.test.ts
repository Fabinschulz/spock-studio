import harnessFixture from '@contracts/fixtures/taskenv/harness.json';
import { act, renderHook, waitFor } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import type { EngineClient } from '@/shared/api';

import { useProjectHarness } from '../../hooks/use-project-harness';

const missing = {
  state: 'missing',
  missingFiles: ['spock.yaml'],
  message: 'O Harness do Spock ainda não está versionado em main: spock.yaml.'
};

function fakeClient(versioning: () => unknown) {
  const methods: string[] = [];
  const client = {
    async request(method: string, _params: unknown, schema: { parse: (value: unknown) => unknown }) {
      methods.push(method);
      return schema.parse({ harness: { ...harnessFixture.harness, versioning: versioning() } });
    }
  } as unknown as EngineClient;
  return { client, methods };
}

describe('useProjectHarness', () => {
  it('reload relê a conferência de que o harness está na base, depois de a pessoa commitá-lo', async () => {
    let committed = false;
    const { client, methods } = fakeClient(() =>
      committed ? { state: 'versioned', missingFiles: [], message: 'ok' } : missing
    );

    const { result } = renderHook(() => useProjectHarness(client, 'p-1', true));
    await waitFor(() => expect(result.current.harness?.versioning?.state).toBe('missing'));

    committed = true;
    act(() => result.current.reload());

    await waitFor(() => expect(result.current.harness?.versioning?.state).toBe('versioned'));
    expect(methods).toEqual(['taskenv.harness', 'taskenv.harness']);
  });

  it('ao voltar à janela relê sozinho, porque o commit foi feito fora do Spock', async () => {
    let committed = false;
    const { client } = fakeClient(() =>
      committed ? { state: 'versioned', missingFiles: [], message: 'ok' } : missing
    );
    const { result } = renderHook(() => useProjectHarness(client, 'p-1', true));
    await waitFor(() => expect(result.current.harness?.versioning?.state).toBe('missing'));

    committed = true;
    act(() => {
      window.dispatchEvent(new Event('focus'));
    });

    await waitFor(() => expect(result.current.harness?.versioning?.state).toBe('versioned'));
  });

  it('desligado, não pergunta nada ao motor', async () => {
    const { client, methods } = fakeClient(() => missing);

    const { result } = renderHook(() => useProjectHarness(client, 'p-1', false));
    act(() => {
      window.dispatchEvent(new Event('focus'));
    });

    expect(result.current.harness).toBeNull();
    expect(methods).toEqual([]);
  });
});
