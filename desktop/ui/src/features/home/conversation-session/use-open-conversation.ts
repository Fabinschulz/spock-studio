import { useWorkspaceSession, type WorkspaceSessionApi } from '@/features/workspace-session';
import { DEFAULT_SESSION_ID } from '@/shared/schema';
import { readPreference, savePreference } from '@/shared/utils';
import { useState } from 'react';

// A conversa aberta de cada projeto volta a ser a mesma ao reabrir o app.
const conversationKey = (projectId: string) => `spock.home.conversation.${projectId}`;

const savedConversation = (projectId: string | null) =>
  (projectId ? readPreference(conversationKey(projectId)) : null) ?? DEFAULT_SESSION_ID;

interface OpenConversationOptions {
  api: WorkspaceSessionApi | null;
  projectId: string | null;
  /** Há um pedido em andamento: trocar de conversa ou abrir uma nova espera. */
  busy: () => boolean;
  /** A pessoa trocou de conversa: quem tem estado do pedido anterior o solta. */
  onSwitch: () => void;
  onCreateFailed: () => void;
}

/** A conversa aberta do projeto: qual é, as mensagens dela, e a troca por outra ou por uma nova. */
export function useOpenConversation({ api, projectId, busy, onSwitch, onCreateFailed }: OpenConversationOptions) {
  const [sessionId, setSessionId] = useState(() => savedConversation(projectId));
  const [seenProjectId, setSeenProjectId] = useState(projectId);
  // Cada projeto tem as próprias conversas: trocar de projeto nunca leva a conversa do outro.
  if (projectId !== seenProjectId) {
    setSeenProjectId(projectId);
    setSessionId(savedConversation(projectId));
  }
  const session = useWorkspaceSession(api, projectId, sessionId);

  const select = (next: string) => {
    if (!projectId || busy()) return;
    onSwitch();
    setSessionId(next);
    savePreference(conversationKey(projectId), next);
  };

  // Uma conversa ainda vazia já é a nova: não empilha conversas sem mensagem.
  const start = async () => {
    if (!projectId || !api || busy()) return;
    if (session.state.status === 'ready' && session.messages.length === 0) return;
    try {
      const created = await api.create(projectId);
      select(created.sessionId);
    } catch {
      onCreateFailed();
    }
  };

  return { sessionId, session, select, start };
}
