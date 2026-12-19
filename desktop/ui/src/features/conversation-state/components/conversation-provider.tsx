import type { BootSessions } from '@/features/boot';
import { createContext, useContext, useMemo, useState, type ReactNode } from 'react';

import {
  createConversationStore,
  type ConversationStore,
  type ProjectConversation
} from '../domain/conversation-store';

const ConversationContext = createContext<ConversationStore | null>(null);

/**
 * Fica acima das rotas: a conversa de cada projeto continua de pé quando a pessoa vai configurar um serviço e volta.
 */
export function ConversationProvider({
  children,
  store: given
}: {
  children: ReactNode;
  /** Um repositório já criado (os testes remontam a tela sobre o mesmo); sem ele, o provedor cria o seu. */
  store?: ConversationStore;
}) {
  const [own] = useState(createConversationStore);
  return <ConversationContext.Provider value={given ?? own}>{children}</ConversationContext.Provider>;
}

export interface UseConversation extends ProjectConversation {
  /** A conversa de outro projeto, pelo id: um pedido termina na conversa do projeto em que nasceu. */
  of: (projectId: string | null | undefined) => ProjectConversation;
  /** As sessões do Boot, para o `useBoot` pôr cada resultado na conversa certa. */
  bootSessions: BootSessions;
}

/** A conversa do projeto. Sem o provedor (uma tela montada sozinha), ela vale só enquanto a tela existir. */
export function useConversation(projectId: string | null): UseConversation {
  const shared = useContext(ConversationContext);
  const [own] = useState(createConversationStore);
  const store = shared ?? own;
  const current = store.forProject(projectId);
  return useMemo(
    () => ({
      ...current,
      of: (id) => store.forProject(id ?? null),
      bootSessions: { current: current.boot, of: (id) => store.forProject(id ?? null).boot }
    }),
    [store, current]
  );
}
