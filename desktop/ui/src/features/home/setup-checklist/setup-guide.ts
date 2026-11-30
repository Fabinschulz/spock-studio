import { readPreference, writePreference } from '@/shared/utils';
import { useSyncExternalStore } from 'react';

const KEY = 'spock.setup';

export type SetupGuidePreference = 'hidden' | 'shown' | null;

// A tela do Início e o botão Ajuda, que fica no topo do aplicativo, mexem na mesma escolha: o aviso de mudança as mantém
// de acordo.
const listeners = new Set<() => void>();

const read = () => readPreference(KEY) as SetupGuidePreference;

const subscribe = (listener: () => void) => {
  listeners.add(listener);
  return () => void listeners.delete(listener);
};

/** `null` enquanto a pessoa não escolheu: o guia aparece sozinho até todos os passos serem feitos. */
export function useSetupGuidePreference(): SetupGuidePreference {
  return useSyncExternalStore(subscribe, read);
}

export function setSetupGuideVisible(visible: boolean): void {
  writePreference(KEY, visible ? 'shown' : 'hidden');
  listeners.forEach((listener) => listener());
}
