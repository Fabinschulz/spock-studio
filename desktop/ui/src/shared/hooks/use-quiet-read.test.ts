import { renderHook, waitFor } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';

import { useQuietRead } from './use-quiet-read';

describe('useQuietRead', () => {
  it('é nulo até a leitura chegar e depois vale o que veio', async () => {
    const load = () => Promise.resolve('lido');
    const { result } = renderHook(() => useQuietRead(load));

    expect(result.current).toBeNull();
    await waitFor(() => expect(result.current).toBe('lido'));
  });

  it('desligada, não lê nada e continua nula', async () => {
    const load = vi.fn(() => Promise.resolve('lido'));
    const { result } = renderHook(() => useQuietRead(null as (() => Promise<string>) | null));

    await new Promise((resolve) => setTimeout(resolve, 10));
    expect(result.current).toBeNull();
    expect(load).not.toHaveBeenCalled();
  });

  it('uma falha vale o valor de recurso, e nulo quando não há', async () => {
    const failing = () => Promise.reject(new Error('caiu'));
    const withFallback = renderHook(() => useQuietRead<boolean>(failing, false));
    const without = renderHook(() => useQuietRead<boolean>(failing));

    await waitFor(() => expect(withFallback.result.current).toBe(false));
    expect(without.result.current).toBeNull();
  });

  it('ligar depois lê na hora, e trocar a leitura não mostra o valor da anterior', async () => {
    const first = () => Promise.resolve('um');
    const second = () => new Promise<string>((resolve) => setTimeout(() => resolve('dois'), 20));
    const { result, rerender } = renderHook(({ load }) => useQuietRead(load), {
      initialProps: { load: null as (() => Promise<string>) | null }
    });
    expect(result.current).toBeNull();

    rerender({ load: first });
    await waitFor(() => expect(result.current).toBe('um'));

    rerender({ load: second });
    expect(result.current).toBeNull();
    await waitFor(() => expect(result.current).toBe('dois'));
  });
});
