import { CREDENTIAL_REJECTED, NO_CREDENTIAL } from '@/test/fake-integration-engine';
import cloudCatalogFixture from '@contracts/fixtures/cloud/catalog.json';
import cloudConnectionsFixture from '@contracts/fixtures/cloud/connections.json';
import integrationCatalogFixture from '@contracts/fixtures/integrations/catalog.json';
import connectionsFixture from '@contracts/fixtures/integrations/connections.json';
import modelErrorFixture from '@contracts/fixtures/models/connection-error.json';
import modelFixture from '@contracts/fixtures/models/connection.json';
import { describe, expect, it } from 'vitest';

import {
  cloudCatalogSchema,
  cloudConnectionListSchema,
  connectionListSchema,
  integrationCatalogSchema,
  modelConnectionSchema
} from '@/shared/schema';

import { explainEntry } from '../../domain/failure-explanation';
import { agoText, buildEntries, daysSince, recheckable, type HubSources } from '../../domain/hub-entry';

// Um dia depois das conexões de nuvem e seis depois das demais: nada ainda é antigo.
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

const byId = (id: string, at = NOW, from = sources()) => buildEntries(from, at).find((entry) => entry.id === id)!;

describe('hub · entradas', () => {
  it('uma conexão de serviço que responde está bem, com o provedor e a conta sob o nome', () => {
    expect(byId('service:conn-000000000001')).toMatchObject({
      kind: 'service',
      name: 'GitHub da equipe',
      detail: 'GitHub · octo',
      health: 'ok',
      statusLabel: 'Conectada',
      projects: 1
    });
  });

  it('uma conexão que não é conferida há uma semana deixa de parecer saudável, sem estar com erro', () => {
    const later = new Date('2026-11-18T12:00:00Z');

    expect(byId('service:conn-000000000001', later)).toMatchObject({
      health: 'stale',
      statusLabel: 'Conferir de novo'
    });
    expect(byId('model:openai', later)).toMatchObject({ health: 'stale' });
  });

  it('nuvem sem autenticação ou expirada pede atenção com o motivo e o que fazer que o motor manda', () => {
    expect(byId('cloud:cloud-1a2b3c4d5e6f')).toMatchObject({
      health: 'attention',
      statusLabel: 'Sem credencial',
      failure: { code: 'CLOUD_NOT_AUTHENTICATED' },
      explanation: {
        happened: 'Este computador não está autenticado na conta de nuvem.',
        todo: expect.stringContaining('gcloud auth application-default login')
      }
    });
    expect(byId('cloud:cloud-6f5e4d3c2b1a')).toMatchObject({
      health: 'attention',
      statusLabel: 'Autenticação expirada'
    });
  });

  it('serviço com erro mostra o motivo e o que fazer como o motor diz, não um "com erro" genérico', () => {
    const [first] = connectionListSchema.parse(connectionsFixture).connections;
    const refused = {
      ...first!,
      id: 'conn-r',
      status: 'error' as const,
      lastError: {
        code: 'INTEGRATION_AUTH_FAILED',
        message: 'O provedor recusou a credencial.',
        at: '2026-11-15T12:00:00Z'
      },
      health: CREDENTIAL_REJECTED
    };
    const entry = byId(
      'service:conn-r',
      NOW,
      sources({ services: { ...sources().services!, connections: [refused] } })
    );

    expect(entry).toMatchObject({ health: 'attention', statusLabel: 'Credencial recusada', tone: 'danger' });
    expect(explainEntry(entry)).toEqual({ happened: CREDENTIAL_REJECTED.message, todo: CREDENTIAL_REJECTED.fix });
  });

  it('uma conexão sem credencial pede atenção e não oferece conferir', () => {
    const [first] = connectionListSchema.parse(connectionsFixture).connections;
    const disconnected = { ...first!, id: 'conn-x', status: 'disconnected' as const, health: NO_CREDENTIAL };
    const from = sources({
      services: { ...sources().services!, connections: [disconnected] }
    });

    expect(byId('service:conn-x', NOW, from)).toMatchObject({
      health: 'attention',
      statusLabel: 'Sem credencial',
      recheck: null
    });
  });

  it('provedor de IA: com chave conferida está bem; sem chave é só um disponível; com recusa, atenção', () => {
    expect(byId('model:openai')).toMatchObject({ health: 'ok', recheck: { kind: 'model', id: 'openai' } });
    expect(byId('model:anthropic')).toMatchObject({ health: 'available', recheck: null });

    const refused = buildEntries(sources({ models: modelConnectionSchema.parse(modelErrorFixture) }), NOW);
    expect(refused.find((entry) => entry.id === 'model:openai')).toMatchObject({
      health: 'attention',
      failure: { code: 'MODEL_AUTH_FAILED' }
    });
  });

  it('o que ainda não foi conectado aparece como disponível, só para quem não tem nenhuma conexão', () => {
    const entries = buildEntries(sources(), NOW);

    expect(
      entries.filter((entry) => entry.health === 'available' && entry.kind === 'cloud').map((e) => e.name)
    ).toEqual(['Microsoft Azure']);
    // GitHub e Jira já têm conexão: não se repetem como disponíveis.
    expect(entries.some((entry) => entry.id.startsWith('service-available:'))).toBe(false);
  });

  it('uma fonte que o motor não respondeu não entra, em vez de aparecer vazia', () => {
    const entries = buildEntries(sources({ cloud: null }), NOW);

    expect(entries.some((entry) => entry.kind === 'cloud')).toBe(false);
    expect(entries.some((entry) => entry.kind === 'service')).toBe(true);
  });

  it('só se confere o que está conectado ou já teve credencial', () => {
    const ids = recheckable(buildEntries(sources(), NOW)).map((entry) => entry.id);

    expect(ids).toContain('model:openai');
    expect(ids).not.toContain('model:anthropic');
    expect(ids).not.toContain('cloud-available:azure');
  });
});

describe('hub · tempo', () => {
  it('conta dias inteiros e diz "hoje", "há 1 dia" ou "há N dias"', () => {
    expect(agoText('2026-11-16T01:00:00Z', NOW)).toBe('hoje');
    expect(agoText('2026-11-15T01:00:00Z', NOW)).toBe('há 1 dia');
    expect(agoText('2026-11-10T12:00:00Z', NOW)).toBe('há 6 dias');
  });

  it('data ausente ou ilegível é "nunca", e data no futuro não vira número negativo', () => {
    expect(agoText(null, NOW)).toBe('nunca');
    expect(agoText('não é data', NOW)).toBe('nunca');
    expect(daysSince('2027-01-01T00:00:00Z', NOW)).toBe(0);
  });
});
