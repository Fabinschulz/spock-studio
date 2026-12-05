import type * as SharedUtils from '@/shared/utils';
import { readPreference, writePreference } from '@/shared/utils';
import { act, renderHook } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { DEFAULT_PINNED_SCREENS } from './pinned-screens';
import { usePinnedScreens } from './use-pinned-screens';

vi.mock('@/shared/utils', async (importOriginal) => {
  const actual = await importOriginal<typeof SharedUtils>();
  return { ...actual, readPreference: vi.fn(), writePreference: vi.fn() };
});

const readPreferenceMock = vi.mocked(readPreference);
const writePreferenceMock = vi.mocked(writePreference);

beforeEach(() => {
  readPreferenceMock.mockReturnValue(null);
  writePreferenceMock.mockClear();
});

describe('usePinnedScreens', () => {
  it('usa os atalhos padrão quando não há preferência salva', () => {
    const { result } = renderHook(() => usePinnedScreens());
    expect(result.current.pinnedIds).toEqual([...DEFAULT_PINNED_SCREENS]);
  });

  it('alterna um atalho e persiste a lista', () => {
    const { result } = renderHook(() => usePinnedScreens());

    act(() => result.current.toggle('usage'));

    expect(result.current.isPinned('usage')).toBe(true);
    expect(writePreferenceMock).toHaveBeenCalledWith('spock.pinnedScreens', expect.stringContaining('usage'));
  });
});
