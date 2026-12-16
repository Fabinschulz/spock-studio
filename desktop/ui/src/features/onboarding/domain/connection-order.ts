import type { HubEntry } from '@/features/connections-hub';
import { relevantConnection, type UsageProfile } from '@/shared/usage-profile';

export interface ConnectionGroups {
  /** As do perfil: aparecem primeiro, conectadas ou não. */
  relevant: HubEntry[];
  /** As outras que a pessoa já conectou: o estado delas importa mesmo fora do perfil. */
  others: HubEntry[];
}

/** O que não está conectado e não é do perfil fica para a tela Conexões: o onboarding não vira catálogo. */
export function groupConnections(entries: readonly HubEntry[], profile: UsageProfile | null): ConnectionGroups {
  const everything = !profile || profile.connections.length === 0;
  const relevant = entries.filter((entry) => everything || relevantConnection(profile, entry.kind, entry.provider));
  const others = entries.filter((entry) => !relevant.includes(entry) && entry.health !== 'available');
  return { relevant, others };
}

/** Pronta: conectada e respondendo. Pedindo atenção: tem conexão, mas falta uma ação da pessoa. */
export function connectionCounts(entries: readonly HubEntry[]): { ready: number; attention: number } {
  return {
    ready: entries.filter((entry) => entry.health === 'ok' || entry.health === 'stale').length,
    attention: entries.filter((entry) => entry.health === 'attention' || entry.health === 'untested').length
  };
}
