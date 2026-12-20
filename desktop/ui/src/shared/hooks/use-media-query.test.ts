import { act, renderHook } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

import { useMediaQuery } from './use-media-query';

const original = window.matchMedia;

afterEach(() => {
  window.matchMedia = original;
});

describe('useMediaQuery', () => {
  it('sem matchMedia responde que não casa', () => {
    const { result } = renderHook(() => useMediaQuery('(max-width: 800px)'));

    expect(result.current).toBe(false);
  });

  it('acompanha a janela ao ser redimensionada', () => {
    let narrow = false;
    window.matchMedia = vi.fn(() => ({ matches: narrow })) as unknown as typeof window.matchMedia;
    const { result } = renderHook(() => useMediaQuery('(max-width: 800px)'));
    expect(result.current).toBe(false);

    narrow = true;
    act(() => {
      window.dispatchEvent(new Event('resize'));
    });

    expect(result.current).toBe(true);
  });

  it('acompanha uma preferência do sistema que muda sem redimensionar a janela', () => {
    let reduced = false;
    let notify: () => void = () => {};
    const list = {
      get matches() {
        return reduced;
      },
      addEventListener: vi.fn((_type: string, listener: () => void) => {
        notify = listener;
      }),
      removeEventListener: vi.fn()
    };
    window.matchMedia = vi.fn(() => list) as unknown as typeof window.matchMedia;
    const { result, unmount } = renderHook(() => useMediaQuery('(prefers-reduced-motion: reduce)'));
    expect(result.current).toBe(false);

    reduced = true;
    act(() => notify());

    expect(result.current).toBe(true);
    unmount();
    expect(list.removeEventListener).toHaveBeenCalledWith('change', notify);
  });
});
