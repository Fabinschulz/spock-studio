import modernizationFixture from '@contracts/fixtures/engineering/modernization.json';
import operationsFixture from '@contracts/fixtures/iac/operations.json';
import runListFixture from '@contracts/fixtures/runs/run-list.json';
import { describe, expect, it, vi } from 'vitest';

import type { EngineClient } from '@/shared/api';

import { readIacOperations, readModernizationPlan, readWaitingRuns } from '../../service/review-api';

type Call = { method: string; params: Record<string, unknown> };

/** Um motor falso: responde cada método com o fixture do contrato, validado pelo schema que o serviço passa. */
function engine(responses: Record<string, unknown>) {
  const calls: Call[] = [];
  const client = {
    request: vi.fn(
      async (method: string, params: Record<string, unknown>, schema: { parse(value: unknown): unknown }) => {
        calls.push({ method, params });
        if (!(method in responses)) throw new Error(`Método inesperado: ${method}`);
        return schema.parse(responses[method]);
      }
    ),
    onEvent: vi.fn()
  } as unknown as EngineClient;
  return { client, calls };
}

describe('serviço da Central "Para revisar"', () => {
  it('pede as execuções só nos dois estados que esperam a pessoa, de todos os projetos', async () => {
    const { client, calls } = engine({ 'run.list': runListFixture });

    const runs = await readWaitingRuns(client);

    expect(calls).toEqual([
      { method: 'run.list', params: { states: ['awaiting_approval', 'requires_intervention'], limit: 100 } }
    ]);
    expect(runs).toHaveLength(runListFixture.runs.length);
  });

  it('lê o plano de modernização do projeto e devolve o que o motor conferiu', async () => {
    const { client, calls } = engine({ 'modernization.plan': modernizationFixture });

    const plan = await readModernizationPlan(client, 'p-1');

    expect(calls).toEqual([{ method: 'modernization.plan', params: { projectId: 'p-1' } }]);
    expect(plan.steps.map((step) => step.stepId)).toEqual(['S1', 'S2']);
  });

  it('lê as operações de infraestrutura do projeto, com o que cada plano exige para ser aplicado', async () => {
    const { client, calls } = engine({ 'iac.operations': operationsFixture });

    const operations = await readIacOperations(client, 'p-1');

    expect(calls).toEqual([{ method: 'iac.operations', params: { projectId: 'p-1' } }]);
    expect(operations.filter((operation) => operation.applyRequirements !== null)).toHaveLength(1);
  });

  it('uma resposta fora do contrato é recusada em vez de virar item na tela', async () => {
    const { client } = engine({ 'run.list': { runs: 'nada' } });

    await expect(readWaitingRuns(client)).rejects.toThrow();
  });
});
