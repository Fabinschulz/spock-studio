import { readPreference, writePreference } from '@/shared/utils';
import { useCallback, useMemo, useState } from 'react';

import {
  DEFAULT_PINNED_SCREENS,
  MAX_PINNED_SCREENS,
  PINNABLE_BY_ID,
  type PinnedScreenId,
  type PinnableScreen
} from './pinned-screens';

const STORAGE_KEY = 'spock.pinnedScreens';

function parseStored(raw: string | null): PinnedScreenId[] {
  if (!raw) return [...DEFAULT_PINNED_SCREENS];
  try {
    const parsed = JSON.parse(raw) as unknown;
    if (!Array.isArray(parsed)) return [...DEFAULT_PINNED_SCREENS];
    return parsed.filter((id): id is PinnedScreenId => typeof id === 'string' && id in PINNABLE_BY_ID);
  } catch {
    return [...DEFAULT_PINNED_SCREENS];
  }
}

function readPinned(): PinnedScreenId[] {
  return parseStored(readPreference(STORAGE_KEY));
}

function writePinned(ids: readonly PinnedScreenId[]) {
  writePreference(STORAGE_KEY, JSON.stringify(ids));
}

export function usePinnedScreens() {
  const [pinnedIds, setPinnedIds] = useState<PinnedScreenId[]>(readPinned);

  const pinned = useMemo(
    () => pinnedIds.map((id) => PINNABLE_BY_ID[id]).filter((screen): screen is PinnableScreen => Boolean(screen)),
    [pinnedIds]
  );

  const isPinned = useCallback((id: PinnedScreenId) => pinnedIds.includes(id), [pinnedIds]);

  const toggle = useCallback((id: PinnedScreenId) => {
    setPinnedIds((current) => {
      const next = current.includes(id)
        ? current.filter((entry) => entry !== id)
        : current.length >= MAX_PINNED_SCREENS
          ? current
          : [...current, id];
      writePinned(next);
      return next;
    });
  }, []);

  return { pinned, pinnedIds, isPinned, toggle };
}
