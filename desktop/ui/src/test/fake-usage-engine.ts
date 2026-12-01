import usageFixture from '@contracts/fixtures/runs/run-usage.json';

import type { EngineClient } from '@/shared/api';

import type { Handlers } from './fake-hub-engine';

export const emptyUsage = {
  totals: { runs: 0, calls: 0, inputTokens: 0, outputTokens: 0, runsWithoutBreakdown: 0 },
  byProject: [],
  byModel: [],
  costUsd: null
};

/** O que o motor responde a `run.usage`: a fixture do contrato, com dois projetos, três modelos e uma execução sem modelo gravado. */
export const usageHandlers: Handlers = {
  'run.usage': () => usageFixture
};

export function fakeUsageEngine(overrides: Handlers = {}) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const handlers: Handlers = { ...usageHandlers, ...overrides };
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params });
      const handler = handlers[method];
      if (!handler) throw new Error(`Método sem resposta no dublê: ${method}`);
      return schema.parse(handler(params));
    },
    async onEvent() {
      return () => {};
    }
  };
  return { client, calls };
}
