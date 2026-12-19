import { renderHook } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import type { EngineClient } from '@/shared/api';

import { useAutoCleanupOnOpen } from '../../hooks/use-auto-cleanup-on-open';

function fakeClient(fail = false) {
  const calls: unknown[] = [];
  const client = {
    async request(method: string, params: unknown) {
      calls.push({ method, params });
      if (fail) throw new Error('motor caiu');
      return { autoCleanup: { settings: { enabled: false, minIdleDays: 30 }, lastRun: null, ran: false } };
    }
  } as unknown as EngineClient;
  return { client, calls };
}

describe('useAutoCleanupOnOpen', () => {
  it('pede a limpeza uma vez quando o motor está pronto', () => {
    const { client, calls } = fakeClient();

    const { rerender } = renderHook(({ active }) => useAutoCleanupOnOpen(client, active), {
      initialProps: { active: false }
    });
    expect(calls).toEqual([]);

    rerender({ active: true });
    rerender({ active: true });

    expect(calls).toEqual([{ method: 'repo.autocleanup', params: { run: true } }]);
  });

  it('falha do motor não vira erro na tela', async () => {
    const { client } = fakeClient(true);

    expect(() => renderHook(() => useAutoCleanupOnOpen(client, true))).not.toThrow();
    await Promise.resolve();
  });
});
