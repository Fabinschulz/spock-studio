import { readPreference, removePreference, savePreference } from '@/shared/utils';
import { useSyncExternalStore } from 'react';

import { isUsageProfileId, normalizeProfiles, type UsageProfileId } from './profiles';

/**
 * A escolha mora no armazenamento local da janela, como as outras preferências de tela (tema, painéis, último projeto): é do
 * computador, não da conta, não tem dado sensível e o motor não precisa dela. O WebView do Tauri guarda esse armazenamento
 * na pasta de dados do aplicativo, então ela sobrevive a fechar e abrir.
 */
const KEY = 'spock.usage-profiles';
/** A chave da primeira versão (um perfil só, seis opções): lida uma vez para quem já tinha escolhido não ter de escolher de novo. */
const LEGACY_KEY = 'spock.onboarding';
const VERSION = 2;

export interface UsageProfileState {
  /** Na ordem canônica, sem repetidos. Vazio enquanto a pessoa não escolheu. */
  profiles: readonly UsageProfileId[];
  /** Quando a escolha foi feita; nulo antes da primeira escolha ou depois de redefinir. */
  configuredAt: string | null;
}

const EMPTY: UsageProfileState = { profiles: [], configuredAt: null };

/** O perfil antigo cai no novo mais próximo; "Outro perfil" não preferia nada, então vê tudo. */
const LEGACY_PROFILES: Record<string, readonly UsageProfileId[]> = {
  engineering: ['engineering'],
  architecture: ['engineering'],
  infrastructure: ['engineering'],
  quality: ['quality'],
  management: ['management'],
  other: ['engineering', 'quality', 'management']
};

function parseCurrent(raw: string): UsageProfileState {
  try {
    const value = JSON.parse(raw) as { version?: unknown; profiles?: unknown; configuredAt?: unknown };
    if (value.version !== VERSION || !Array.isArray(value.profiles)) return EMPTY;
    const profiles = normalizeProfiles(value.profiles);
    const configuredAt = typeof value.configuredAt === 'string' ? value.configuredAt : null;
    return profiles.length > 0 && configuredAt ? { profiles, configuredAt } : EMPTY;
  } catch {
    return EMPTY;
  }
}

function parseLegacy(raw: string | null): UsageProfileState {
  if (!raw) return EMPTY;
  try {
    const value = JSON.parse(raw) as { profile?: unknown; finishedAt?: unknown };
    const profiles = typeof value.profile === 'string' ? LEGACY_PROFILES[value.profile] : undefined;
    if (!profiles) return EMPTY;
    const configuredAt = typeof value.finishedAt === 'string' ? value.finishedAt : 'migrado';
    return { profiles, configuredAt };
  } catch {
    return EMPTY;
  }
}

const listeners = new Set<() => void>();
// O snapshot precisa ser o mesmo objeto enquanto o texto guardado não mudar.
let cache: { raw: string | null; legacy: string | null; state: UsageProfileState } = {
  raw: null,
  legacy: null,
  state: EMPTY
};
// Sem armazenamento (janela privada, dados bloqueados) a escolha fica só na memória: a pessoa entra e não fica presa na escolha.
let unsaved: UsageProfileState | null = null;

export function readUsageProfiles(): UsageProfileState {
  if (unsaved) return unsaved;
  const raw = readPreference(KEY);
  const legacy = raw === null ? readPreference(LEGACY_KEY) : null;
  if (raw !== cache.raw || legacy !== cache.legacy) {
    cache = { raw, legacy, state: raw === null ? parseLegacy(legacy) : parseCurrent(raw) };
  }
  return cache.state;
}

/** Há uma escolha válida: o ambiente principal pode abrir. */
export function isConfigured(state: UsageProfileState): boolean {
  return state.profiles.length > 0 && state.configuredAt !== null;
}

function write(state: UsageProfileState): boolean {
  const saved = savePreference(KEY, JSON.stringify({ version: VERSION, ...state }));
  // A chave antiga já foi lida para a migração; deixá-la faria um "redefinir" ressuscitar a escolha antiga.
  removePreference(LEGACY_KEY);
  unsaved = saved ? null : state;
  listeners.forEach((listener) => listener());
  return saved;
}

const subscribe = (listener: () => void) => {
  listeners.add(listener);
  return () => void listeners.delete(listener);
};

export function useUsageProfiles(): UsageProfileState {
  return useSyncExternalStore(subscribe, readUsageProfiles);
}

/**
 * Guarda a seleção (ao menos um perfil). Diz se ficou guardada: sem armazenamento, ela vale até fechar o aplicativo, e quem
 * chama avisa a pessoa.
 */
export function saveUsageProfiles(profiles: readonly UsageProfileId[], now: Date = new Date()): boolean {
  const normalized = normalizeProfiles(profiles.filter(isUsageProfileId));
  if (normalized.length === 0) throw new Error('Escolha ao menos um perfil.');
  return write({ profiles: normalized, configuredAt: now.toISOString() });
}

/** Volta à primeira abertura: a tela de escolha aparece de novo antes do ambiente principal. */
export function resetUsageProfiles(): boolean {
  return write(EMPTY);
}
