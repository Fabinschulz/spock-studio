import cloudConnectionsFixture from '@contracts/fixtures/cloud/connections.json';
import { act, renderHook, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { EngineError } from '@/shared/api';
import { fakeHubEngine, hubHandlers } from '@/test/fake-hub-engine';

import { ATTENTION_REFRESH_MS, useConnectionsAttention } from '../../hooks/use-connections-attention';

// Só a data: o relógio de verdade segue, e as esperas do waitFor não travam.
beforeEach(() => vi.useFakeTimers({ toFake: ['Date'] }));
afterEach(() => vi.useRealTimers());

const reads = (calls: { method: string }[]) => calls.filter((call) => call.method === 'model.connection').length;
const focusWindow = () =>
  act(() => {
    window.dispatchEvent(new Event('focus'));
  });
const skip = (ms: number) => vi.setSystemTime(Date.now() + ms);

describe('useConnectionsAttention', () => {
  it('lê quando o motor fica pronto e devolve quantas conexões pedem atenção', async () => {
    const { client, calls } = fakeHubEngine();
    const { result } = renderHook(() => useConnectionsAttention(client, true));

    await waitFor(() => expect(result.current).toBe(2));
    expect(reads(calls)).toBe(1);
  });

  it('sem motor pronto não pergunta nada e devolve 0', async () => {
    const { client, calls } = fakeHubEngine();
    const { result, rerender } = renderHook(({ on }) => useConnectionsAttention(client, on), {
      initialProps: { on: false }
    });

    focusWindow();
    expect(result.current).toBe(0);
    expect(calls).toHaveLength(0);

    rerender({ on: true });
    await waitFor(() => expect(result.current).toBe(2));
    rerender({ on: false });
    expect(result.current).toBe(0);
  });

  it('ao voltar à janela, relê só depois do intervalo e mostra o que mudou', async () => {
    let cloud: unknown = { connections: [] };
    const { client, calls } = fakeHubEngine({ 'cloud.list': () => cloud });
    const { result } = renderHook(() => useConnectionsAttention(client, true));
    await waitFor(() => expect(reads(calls)).toBe(1));
    await waitFor(() => expect(result.current).toBe(0));
    cloud = cloudConnectionsFixture;

    focusWindow();
    expect(reads(calls)).toBe(1);

    skip(ATTENTION_REFRESH_MS - 1000);
    focusWindow();
    expect(reads(calls)).toBe(1);

    skip(1000);
    focusWindow();
    await waitFor(() => expect(reads(calls)).toBe(2));
    await waitFor(() => expect(result.current).toBe(2));
  });

  it('não relê por intervalo fixo: sem voltar à janela, nada é pedido de novo', async () => {
    vi.useRealTimers();
    vi.useFakeTimers({ shouldAdvanceTime: true });
    const { client, calls } = fakeHubEngine();
    renderHook(() => useConnectionsAttention(client, true));
    await waitFor(() => expect(reads(calls)).toBe(1));

    await act(async () => {
      await vi.advanceTimersByTimeAsync(ATTENTION_REFRESH_MS * 3);
    });

    expect(reads(calls)).toBe(1);
  });

  it('uma leitura que falha não derruba e tira o aviso, em vez de deixar um número que já não se sabe', async () => {
    let down = false;
    const unlessDown = (method: string) => (params: Record<string, unknown>) => {
      if (down) throw new EngineError('ENGINE_STOPPED', 'O motor parou.');
      return hubHandlers[method]!(params);
    };
    const { client, calls } = fakeHubEngine({
      'integration.catalog': unlessDown('integration.catalog'),
      'cloud.catalog': unlessDown('cloud.catalog'),
      'model.connection': unlessDown('model.connection')
    });
    const { result } = renderHook(() => useConnectionsAttention(client, true));
    await waitFor(() => expect(result.current).toBe(2));
    down = true;

    skip(ATTENTION_REFRESH_MS);
    focusWindow();

    await waitFor(() => expect(reads(calls)).toBe(2));
    await waitFor(() => expect(result.current).toBe(0));
  });

  it('para de ouvir a janela quando sai de cena', async () => {
    const { client, calls } = fakeHubEngine();
    const { unmount } = renderHook(() => useConnectionsAttention(client, true));
    await waitFor(() => expect(reads(calls)).toBe(1));
    unmount();

    skip(ATTENTION_REFRESH_MS * 2);
    focusWindow();

    expect(reads(calls)).toBe(1);
  });
});
