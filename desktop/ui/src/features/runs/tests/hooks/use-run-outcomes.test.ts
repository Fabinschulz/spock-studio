import runOutcomesFixture from '@contracts/fixtures/runs/run-outcomes.json';
import { renderHook, waitFor } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';

import type { EngineClient } from '@/shared/api';

import { useRunOutcomes } from '../../hooks/use-run-outcomes';

function engine() {
  const request = vi.fn(async (_method: string, _params: unknown, schema: { parse(value: unknown): unknown }) =>
    schema.parse(runOutcomesFixture)
  );
  return { client: { request, onEvent: vi.fn() } as unknown as EngineClient, request };
}

const scope = { projectId: null, kinds: [] as string[], period: 'all' as const, enabled: true };

describe('useRunOutcomes', () => {
  it('lê ao ligar e devolve a contagem do motor', async () => {
    const { client, request } = engine();
    const { result } = renderHook(() => useRunOutcomes(client, scope));

    expect(result.current.status).toBe('loading');
    await waitFor(() => expect(result.current.status).toBe('ready'));
    expect(request).toHaveBeenCalledWith(
      'run.outcomes',
      expect.objectContaining({ utcOffsetMinutes: expect.any(Number) }),
      expect.anything()
    );
    expect(result.current.status === 'ready' && result.current.value?.totals.finished).toBe(5);
  });

  it('com a leitura desligada não pede nada e entrega nulo', async () => {
    const { client, request } = engine();
    const { result } = renderHook(() => useRunOutcomes(client, { ...scope, enabled: false }));

    await waitFor(() => expect(result.current.status).toBe('ready'));
    expect(request).not.toHaveBeenCalled();
    expect(result.current.status === 'ready' && result.current.value).toBeNull();
  });

  it('trocar o período lê de novo e conta a partir do início de "hoje"', async () => {
    const { client, request } = engine();
    const { result, rerender } = renderHook(({ period }) => useRunOutcomes(client, { ...scope, period }), {
      initialProps: { period: 'all' as 'all' | 'today' }
    });
    await waitFor(() => expect(result.current.status).toBe('ready'));
    expect(request.mock.calls[0]?.[1]).not.toHaveProperty('from');

    rerender({ period: 'today' });

    await waitFor(() => expect(request).toHaveBeenCalledTimes(2));
    const from = Date.parse(String((request.mock.calls[1]?.[1] as { from: string }).from));
    const midnight = new Date();
    midnight.setHours(0, 0, 0, 0);
    expect(from).toBe(midnight.getTime());
  });

  it('a mesma lista de tipos num render novo não lê de novo', async () => {
    const { client, request } = engine();
    const { result, rerender } = renderHook(() => useRunOutcomes(client, { ...scope, kinds: ['apply', 'workflow'] }));
    await waitFor(() => expect(result.current.status).toBe('ready'));

    rerender();

    expect(request).toHaveBeenCalledTimes(1);
    expect(request.mock.calls[0]?.[1]).toMatchObject({ kinds: ['apply', 'workflow'] });
  });
});
