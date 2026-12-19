import cloudCatalogFixture from '@contracts/fixtures/cloud/catalog.json';
import cloudConnectionsFixture from '@contracts/fixtures/cloud/connections.json';
import integrationCatalogFixture from '@contracts/fixtures/integrations/catalog.json';
import connectionsFixture from '@contracts/fixtures/integrations/connections.json';
import modelFixture from '@contracts/fixtures/models/connection.json';
import { describe, expect, it } from 'vitest';

import {
  cloudCatalogSchema,
  cloudConnectionListSchema,
  connectionListSchema,
  integrationCatalogSchema,
  modelConnectionSchema
} from '@/shared/schema';

import { attentionCount, attentionLabel } from '../../domain/attention';
import { buildEntries, type HubSources } from '../../domain/hub-entry';
import { countByStatus } from '../../domain/hub-filter';

const NOW = new Date('2026-11-16T12:00:00Z');

const sources = (overrides: Partial<HubSources> = {}): HubSources => ({
  services: {
    connections: connectionListSchema.parse(connectionsFixture).connections,
    connectors: integrationCatalogSchema.parse(integrationCatalogFixture).connectors
  },
  cloud: {
    connections: cloudConnectionListSchema.parse(cloudConnectionsFixture).connections,
    providers: cloudCatalogSchema.parse(cloudCatalogFixture).providers
  },
  models: modelConnectionSchema.parse(modelFixture),
  ...overrides
});

describe('hub · atenção', () => {
  it('conta o mesmo que o grupo "Precisam de atenção" da Visão geral', () => {
    expect(attentionCount(sources(), NOW)).toBe(2);
    expect(attentionCount(sources(), NOW)).toBe(countByStatus(buildEntries(sources(), NOW)).attention);
  });

  it('uma fonte que o motor não respondeu não entra na conta', () => {
    expect(attentionCount(sources({ cloud: null }), NOW)).toBe(0);
    expect(attentionCount(sources({ services: null, cloud: null, models: null }), NOW)).toBe(0);
  });

  it('uma conexão só antiga, sem erro, não pede atenção', () => {
    const later = new Date('2026-11-30T12:00:00Z');

    expect(attentionCount(sources({ cloud: null }), later)).toBe(0);
  });

  it('diz a frase no singular e no plural', () => {
    expect(attentionLabel(1)).toBe('1 conexão precisa de atenção');
    expect(attentionLabel(2)).toBe('2 conexões precisam de atenção');
    expect(attentionLabel(12)).toBe('12 conexões precisam de atenção');
  });
});
