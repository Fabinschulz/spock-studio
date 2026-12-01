import cloudCatalogFixture from '@contracts/fixtures/cloud/catalog.json';
import cloudConnectionsFixture from '@contracts/fixtures/cloud/connections.json';
import integrationCatalogFixture from '@contracts/fixtures/integrations/catalog.json';
import connectionsFixture from '@contracts/fixtures/integrations/connections.json';
import modelFixture from '@contracts/fixtures/models/connection.json';

import type { EngineClient } from '@/shared/api';

export type Handlers = Record<string, (params: Record<string, unknown>) => unknown>;

/** O que o motor responde às leituras da Visão geral de Conexões: as fixtures do contrato, que têm duas conexões a conferir. */
export const hubHandlers: Handlers = {
  'integration.catalog': () => integrationCatalogFixture,
  'connection.list': () => connectionsFixture,
  'cloud.catalog': () => cloudCatalogFixture,
  'cloud.list': () => cloudConnectionsFixture,
  'model.connection': () => modelFixture,
  'connection.test': () => ({ connection: connectionsFixture.connections[0] }),
  'cloud.validate': () => ({ connection: cloudConnectionsFixture.connections[0] }),
  'model.test': () => modelFixture
};

export function fakeHubEngine(overrides: Handlers = {}) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const handlers: Handlers = { ...hubHandlers, ...overrides };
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
