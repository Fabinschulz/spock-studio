import { readPreference, savePreference } from '@/shared/utils';
import { useSyncExternalStore } from 'react';

import { USAGE_PROFILES, type UsageProfileId } from './profiles';

const KEY = 'spock.onboarding';

/** `finishedAt` nulo: a pessoa ainda não passou pelo onboarding, ou pediu para refazê-lo. */
export interface OnboardingState {
  profile: UsageProfileId | null;
  finishedAt: string | null;
}

const EMPTY: OnboardingState = { profile: null, finishedAt: null };
const listeners = new Set<() => void>();
// O snapshot precisa ser o mesmo objeto enquanto o texto guardado não mudar.
let cache: { raw: string | null; state: OnboardingState } = { raw: null, state: EMPTY };

function parse(raw: string | null): OnboardingState {
  if (!raw) return EMPTY;
  try {
    const value = JSON.parse(raw) as Partial<OnboardingState>;
    const profile = USAGE_PROFILES.some((item) => item.id === value.profile) ? (value.profile as UsageProfileId) : null;
    const finishedAt = typeof value.finishedAt === 'string' ? value.finishedAt : null;
    return { profile, finishedAt };
  } catch {
    return EMPTY;
  }
}

export function readOnboarding(): OnboardingState {
  const raw = readPreference(KEY);
  if (raw !== cache.raw) cache = { raw, state: parse(raw) };
  return cache.state;
}

/** Nunca guardado: é a primeira abertura do aplicativo neste computador. */
export function isFirstRun(): boolean {
  return readPreference(KEY) === null;
}

function write(state: OnboardingState): boolean {
  const saved = savePreference(KEY, JSON.stringify(state));
  listeners.forEach((listener) => listener());
  return saved;
}

const subscribe = (listener: () => void) => {
  listeners.add(listener);
  return () => void listeners.delete(listener);
};

export function useOnboarding(): OnboardingState {
  return useSyncExternalStore(subscribe, readOnboarding);
}

/** Diz se a escolha foi guardada: sem armazenamento, ela vale só até fechar o aplicativo. */
export function setUsageProfile(profile: UsageProfileId | null): boolean {
  return write({ ...readOnboarding(), profile });
}

export function finishOnboarding(now: Date = new Date()): boolean {
  return write({ ...readOnboarding(), finishedAt: now.toISOString() });
}

/** Volta a mostrar o onboarding sem perder o perfil já escolhido. */
export function restartOnboarding(): boolean {
  return write({ ...readOnboarding(), finishedAt: null });
}
