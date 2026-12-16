import type { Tone } from '@/shared/components';
import { paths } from '@/shared/routing';
import { healthTone } from '@/shared/utils';
import type { FailureExplanation } from './failure-explanation';
import type {
  CloudConnection,
  CloudProvider,
  Connection,
  Connector,
  ModelConnection,
  ProviderConnection
} from '@/shared/schema';

export type HubKind = 'service' | 'cloud' | 'model';

/**
 * `ok` e `stale` estão conectadas (a segunda não é conferida há tempo); `attention` precisa de uma ação da pessoa;
 * `untested` tem credencial que ninguém conferiu; `available` ainda não foi conectada.
 */
export type HubHealth = 'ok' | 'stale' | 'attention' | 'untested' | 'available';

export interface HubFailure {
  code: string;
  message: string;
  at: string;
}

export interface HubEntry {
  /** Único entre os três tipos: o id do motor sozinho poderia se repetir entre eles. */
  id: string;
  kind: HubKind;
  /** O id do provedor no motor ('github', 'azure', 'openai'): é com ele que a tela escolhe a marca. */
  provider: string;
  name: string;
  detail: string;
  health: HubHealth;
  statusLabel: string;
  tone: Tone;
  checkedAt: string | null;
  failure: HubFailure | null;
  /** O que houve e o que fazer quando o motor já explica (serviços); sem isso, a tela traduz `failure`. */
  explanation?: FailureExplanation | null;
  /** Quantos projetos usam esta conexão; nulo quando o conceito não se aplica (modelos de IA). */
  projects: number | null;
  /** A tela que faz tudo o que o hub não faz: credencial, vínculo com projeto, remoção. */
  manageTo: string;
  /** O que conferir no motor; ausente quando não há o que conferir (ainda não conectada). */
  recheck: { kind: HubKind; id: string } | null;
}

export interface HubSources {
  services: { connections: Connection[]; connectors: Connector[] } | null;
  cloud: { connections: CloudConnection[]; providers: CloudProvider[] } | null;
  models: ModelConnection | null;
}

export const KIND_LABEL: Record<HubKind, string> = {
  service: 'Serviço',
  cloud: 'Nuvem',
  model: 'Modelo de IA'
};

export const KIND_LABEL_PLURAL: Record<HubKind, string> = {
  service: 'Serviços',
  cloud: 'Nuvem',
  model: 'Modelos de IA'
};

export const STALE_AFTER_DAYS = 7;
const DAY_MS = 24 * 60 * 60 * 1000;

/** Quantos dias inteiros se passaram; nulo quando a data não é legível. */
export function daysSince(iso: string | null, now: Date): number | null {
  if (iso === null) return null;
  const time = Date.parse(iso);
  if (Number.isNaN(time)) return null;
  return Math.max(0, Math.floor((now.getTime() - time) / DAY_MS));
}

export function agoText(iso: string | null, now: Date): string {
  const days = daysSince(iso, now);
  if (days === null) return 'nunca';
  if (days === 0) return 'hoje';
  return days === 1 ? 'há 1 dia' : `há ${days} dias`;
}

/** Uma conexão que responde, mas que ninguém confere há uma semana, deixa de parecer saudável sem estar com erro. */
function connectedHealth(checkedAt: string | null, now: Date): { health: HubHealth; tone: Tone } {
  const days = daysSince(checkedAt, now);
  return days !== null && days >= STALE_AFTER_DAYS
    ? { health: 'stale', tone: 'warning' }
    : { health: 'ok', tone: 'success' };
}

/** O que houve e o que fazer, quando o motor explicou. */
function explained(health: Connection['health']): FailureExplanation | null {
  return health.message ? { happened: health.message, todo: health.fix ?? '' } : null;
}

function serviceEntry(connection: Connection, connectors: Connector[], now: Date): HubEntry {
  const { health } = connection;
  const connector = connectors.find((entry) => entry.provider === connection.provider);
  const connected = connection.status === 'connected';
  const live = connected ? connectedHealth(connection.checkedAt, now) : null;
  return {
    id: `service:${connection.id}`,
    kind: 'service',
    provider: connection.provider,
    name: connection.name,
    detail: `${connector?.name ?? connection.provider} · ${connection.account}`,
    health: live?.health ?? 'attention',
    statusLabel: live?.health === 'stale' ? 'Conferir de novo' : health.label,
    tone: live?.tone ?? healthTone(health),
    checkedAt: connection.checkedAt,
    failure: connection.lastError,
    explanation: explained(health),
    projects: connection.projects,
    manageTo: paths.integrations,
    recheck: connection.status === 'disconnected' ? null : { kind: 'service', id: connection.id }
  };
}

function cloudEntry(connection: CloudConnection, providers: CloudProvider[], now: Date): HubEntry {
  const { health } = connection;
  const provider = providers.find((entry) => entry.provider === connection.provider);
  const connected = connection.status === 'connected';
  const live = connected ? connectedHealth(connection.checkedAt, now) : null;
  const account = connection.identity?.accountName ?? connection.identity?.account;
  return {
    id: `cloud:${connection.id}`,
    kind: 'cloud',
    provider: connection.provider,
    name: connection.name,
    detail: account ? `${provider?.name ?? connection.provider} · ${account}` : (provider?.name ?? connection.provider),
    health: live?.health ?? 'attention',
    statusLabel: live?.health === 'stale' ? 'Conferir de novo' : health.label,
    tone: live?.tone ?? healthTone(health),
    checkedAt: connection.checkedAt,
    failure: connection.lastError,
    explanation: explained(health),
    projects: connection.projects,
    manageTo: paths.cloud,
    recheck: { kind: 'cloud', id: connection.id }
  };
}

function modelEntry(provider: ProviderConnection, now: Date): HubEntry {
  const { health } = provider;
  const base = {
    id: `model:${provider.id}`,
    kind: 'model' as const,
    provider: provider.id,
    name: provider.name,
    detail: provider.isDefault
      ? `Provedor padrão · ${provider.model}`
      : provider.configured
        ? provider.model
        : 'Sem chave',
    checkedAt: provider.checkedAt,
    failure: provider.lastError,
    explanation: explained(health),
    projects: null,
    manageTo: paths.connectionsModels
  };
  if (!provider.configured)
    return {
      ...base,
      health: 'available',
      statusLabel: 'Disponível',
      tone: 'neutral',
      detail: 'Conecte com uma chave de API',
      recheck: null
    };
  if (provider.status === 'connected') {
    const live = connectedHealth(provider.checkedAt, now);
    return {
      ...base,
      health: live.health,
      statusLabel: live.health === 'stale' ? 'Conferir de novo' : health.label,
      tone: live.tone,
      recheck: { kind: 'model', id: provider.id }
    };
  }
  return {
    ...base,
    health: health.reason === 'untested' ? 'untested' : 'attention',
    statusLabel: health.label,
    tone: healthTone(health),
    recheck: { kind: 'model', id: provider.id }
  };
}

function availableServices(sources: NonNullable<HubSources['services']>): HubEntry[] {
  const used = new Set(sources.connections.map((connection) => connection.provider));
  return sources.connectors
    .filter((connector) => !used.has(connector.provider))
    .map((connector) => ({
      id: `service-available:${connector.provider}`,
      kind: 'service' as const,
      provider: connector.provider,
      name: connector.name,
      detail: connector.impact === 'write' ? 'Lê e altera dados' : 'Só leitura',
      health: 'available' as const,
      statusLabel: 'Disponível',
      tone: 'neutral' as const,
      checkedAt: null,
      failure: null,
      projects: null,
      manageTo: paths.integrations,
      recheck: null
    }));
}

function availableClouds(sources: NonNullable<HubSources['cloud']>): HubEntry[] {
  const used = new Set(sources.connections.map((connection) => connection.provider));
  return sources.providers
    .filter((provider) => !used.has(provider.provider))
    .map((provider) => ({
      id: `cloud-available:${provider.provider}`,
      kind: 'cloud' as const,
      provider: provider.provider,
      name: provider.name,
      detail: 'Consulta somente leitura, com a credencial deste computador',
      health: 'available' as const,
      statusLabel: 'Disponível',
      tone: 'neutral' as const,
      checkedAt: null,
      failure: null,
      projects: null,
      manageTo: paths.cloud,
      recheck: null
    }));
}

/** Uma fonte que o motor não respondeu simplesmente não entra: a tela avisa qual faltou, em vez de inventar o que há nela. */
export function buildEntries(sources: HubSources, now: Date): HubEntry[] {
  const { services, cloud, models } = sources;
  return [
    ...(services?.connections.map((connection) => serviceEntry(connection, services.connectors, now)) ?? []),
    ...(cloud?.connections.map((connection) => cloudEntry(connection, cloud.providers, now)) ?? []),
    ...(models?.providers.map((provider) => modelEntry(provider, now)) ?? []),
    ...(services ? availableServices(services) : []),
    ...(cloud ? availableClouds(cloud) : [])
  ];
}

/** Os que podem ser conferidos agora, na ordem em que a tela os mostra. */
export function recheckable(entries: readonly HubEntry[]): HubEntry[] {
  return entries.filter((entry) => entry.recheck !== null);
}
