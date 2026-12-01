import modernizationFixture from '@contracts/fixtures/engineering/modernization.json';
import operationsFixture from '@contracts/fixtures/iac/operations.json';
import runListFixture from '@contracts/fixtures/runs/run-list.json';

import type { EngineClient } from '@/shared/api';

import type { Handlers } from './fake-hub-engine';

/**
 * O que o motor responde às leituras da Central "Para revisar": as fixtures do contrato, com uma execução esperando
 * aprovação, um passo do plano sem decisão e um plano de infraestrutura que o motor aceita aplicar.
 */
export const reviewHandlers: Handlers = {
  'run.list': () => runListFixture,
  'modernization.plan': () => modernizationFixture,
  'iac.operations': () => operationsFixture
};

export function fakeReviewEngine(overrides: Handlers = {}) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const handlers: Handlers = { ...reviewHandlers, ...overrides };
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
