import { act, renderHook } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { beginEngineRequest } from '@/shared/api';

import { useEngineBusy } from './use-engine-busy';

describe('useEngineBusy', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it('pergunta rápida não acende o aviso', () => {
    const { result } = renderHook(() => useEngineBusy());

    let end!: () => void;
    act(() => {
      end = beginEngineRequest();
    });
    act(() => vi.advanceTimersByTime(300));
    act(() => end());
    act(() => vi.advanceTimersByTime(1000));

    expect(result.current).toBe(false);
  });

  it('acende depois de meio segundo de espera e apaga um instante depois de acabar', () => {
    const { result } = renderHook(() => useEngineBusy());

    let end!: () => void;
    act(() => {
      end = beginEngineRequest();
    });
    act(() => vi.advanceTimersByTime(600));
    expect(result.current).toBe(true);

    act(() => end());
    expect(result.current).toBe(true);
    act(() => vi.advanceTimersByTime(500));
    expect(result.current).toBe(false);
  });
});
