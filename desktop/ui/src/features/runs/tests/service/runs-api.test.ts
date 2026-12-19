import runOutcomesFixture from '@contracts/fixtures/runs/run-outcomes.json';
import { describe, expect, it, vi } from 'vitest';

import type { EngineClient } from '@/shared/api';

import { localUtcOffsetMinutes, readRunOutcomes } from '../../service/runs-api';

function engine(response: unknown = runOutcomesFixture) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const client = {
    request: vi.fn(
      async (method: string, params: Record<string, unknown>, schema: { parse(value: unknown): unknown }) => {
        calls.push({ method, params });
        return schema.parse(response);
      }
    ),
    onEvent: vi.fn()
  } as unknown as EngineClient;
  return { client, calls };
}

describe('readRunOutcomes', () => {
  it('sem projeto, tipo nem período manda só o fuso', async () => {
    const { client, calls } = engine();

    await readRunOutcomes(client, { projectId: null, kinds: [], from: null }, -180);

    expect(calls).toEqual([{ method: 'run.outcomes', params: { utcOffsetMinutes: -180 } }]);
  });

  it('manda o projeto, os tipos e o início do período quando há', async () => {
    const { client, calls } = engine();

    await readRunOutcomes(
      client,
      { projectId: 'p-000000000001', kinds: ['apply', 'workflow'], from: '2026-12-12T03:00:00.000Z' },
      0
    );

    expect(calls[0]?.params).toEqual({
      projectId: 'p-000000000001',
      kinds: ['apply', 'workflow'],
      from: '2026-12-12T03:00:00.000Z',
      utcOffsetMinutes: 0
    });
  });

  it('devolve a contagem do motor conferida pelo contrato', async () => {
    const { client } = engine();

    const series = await readRunOutcomes(client, { projectId: null, kinds: [], from: null }, -180);

    expect(series.totals.finished).toBe(runOutcomesFixture.totals.finished);
    expect(series.buckets).toHaveLength(runOutcomesFixture.buckets.length);
  });

  it('uma resposta fora do contrato é recusada, e não vira um gráfico torto', async () => {
    const { client } = engine({ granularity: 'day', totals: 'nada' });

    await expect(readRunOutcomes(client, { projectId: null, kinds: [], from: null }, 0)).rejects.toThrow();
  });
});

describe('localUtcOffsetMinutes', () => {
  it('é o fuso em minutos a leste de UTC, com o sinal que o motor espera', () => {
    const now = new Date('2026-12-19T12:00:00Z');

    expect(localUtcOffsetMinutes(now)).toBe(-now.getTimezoneOffset());
  });
});
