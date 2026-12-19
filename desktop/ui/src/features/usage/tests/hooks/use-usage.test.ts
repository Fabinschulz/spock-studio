import { act, renderHook, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { EngineError } from '@/shared/api';
import { emptyUsage, fakeUsageEngine } from '@/test/fake-usage-engine';

import { useUsage } from '../../hooks/use-usage';

const NOW = new Date('2026-12-01T12:00:00.000Z');

beforeEach(() => vi.useFakeTimers({ shouldAdvanceTime: true, now: NOW }));
afterEach(() => vi.useRealTimers());

describe('useUsage', () => {
  it('lê o uso dos últimos 30 dias de todos os projetos e entrega o resultado', async () => {
    const { client, calls } = fakeUsageEngine();
    const { result } = renderHook(() => useUsage(client, { period: '30d', projectId: null }));

    expect(result.current.status).toBe('loading');
    await waitFor(() => expect(result.current.status).toBe('ready'));

    expect(calls).toEqual([
      {
        method: 'run.usage',
        params: { from: '2026-11-01T12:00:00.000Z', to: '2026-12-01T12:00:00.000Z' }
      }
    ]);
    expect(result.current.status === 'ready' && result.current.value.totals.runs).toBe(3);
  });

  it('trocar o período ou o projeto lê de novo e passa por "lendo"', async () => {
    const { client, calls } = fakeUsageEngine();
    const { result, rerender } = renderHook(
      (props: { period: '7d' | 'all'; projectId: string | null }) => useUsage(client, props),
      { initialProps: { period: '7d', projectId: null } }
    );
    await waitFor(() => expect(result.current.status).toBe('ready'));

    rerender({ period: 'all', projectId: 'p-000000000001' });

    expect(result.current.status).toBe('loading');
    await waitFor(() => expect(result.current.status).toBe('ready'));
    expect(calls.map((call) => call.params)).toEqual([
      { from: '2026-11-24T12:00:00.000Z', to: '2026-12-01T12:00:00.000Z' },
      { projectId: 'p-000000000001' }
    ]);
  });

  it('tentar de novo refaz a leitura, contando o período a partir de agora', async () => {
    let fail = true;
    const { client, calls } = fakeUsageEngine({
      'run.usage': () => {
        if (fail) throw new EngineError('USAGE_UNREADABLE', 'O diário está ilegível.');
        return emptyUsage;
      }
    });
    const { result } = renderHook(() => useUsage(client, { period: '7d', projectId: null }));
    await waitFor(() => expect(result.current.status).toBe('error'));

    fail = false;
    vi.setSystemTime(new Date('2026-12-02T12:00:00.000Z'));
    act(() => result.current.reload());

    await waitFor(() => expect(result.current.status).toBe('ready'));
    expect(calls[1]!.params).toEqual({ from: '2026-11-25T12:00:00.000Z', to: '2026-12-02T12:00:00.000Z' });
  });
});
