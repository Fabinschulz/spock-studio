import usageFixture from '@contracts/fixtures/runs/run-usage.json';
import { describe, expect, it } from 'vitest';

import { fakeUsageEngine } from '@/test/fake-usage-engine';

import { readUsage } from '../../service/usage-api';

describe('serviço do uso de modelos', () => {
  it('sem projeto, pede todos os projetos autorizados, sem mandar o campo', async () => {
    const { client, calls } = fakeUsageEngine();

    await readUsage(client, {
      projectId: null,
      range: { from: '2026-11-01T00:00:00.000Z', to: '2026-12-01T00:00:00.000Z' }
    });

    expect(calls).toEqual([
      { method: 'run.usage', params: { from: '2026-11-01T00:00:00.000Z', to: '2026-12-01T00:00:00.000Z' } }
    ]);
  });

  it('com projeto, manda o id; sem período, não manda data', async () => {
    const { client, calls } = fakeUsageEngine();

    await readUsage(client, { projectId: 'p-000000000001', range: {} });

    expect(calls).toEqual([{ method: 'run.usage', params: { projectId: 'p-000000000001' } }]);
  });

  it('devolve o que o motor respondeu, conferido pelo schema do contrato', async () => {
    const { client } = fakeUsageEngine();

    const usage = await readUsage(client, { projectId: null, range: {} });

    expect(usage.totals.runs).toBe(usageFixture.totals.runs);
    expect(usage.byProject).toHaveLength(2);
    expect(usage.costUsd).toBe(usageFixture.costUsd);
  });

  it('uma resposta fora do contrato é recusada; estimativa em dinheiro válida passa', async () => {
    const broken = fakeUsageEngine({ 'run.usage': () => ({ totals: 'nada' }) });
    await expect(readUsage(broken.client, { projectId: null, range: {} })).rejects.toThrow();

    const withMoney = fakeUsageEngine({ 'run.usage': () => ({ ...usageFixture, costUsd: 1.5 }) });
    await expect(readUsage(withMoney.client, { projectId: null, range: {} })).resolves.toMatchObject({ costUsd: 1.5 });
  });
});
