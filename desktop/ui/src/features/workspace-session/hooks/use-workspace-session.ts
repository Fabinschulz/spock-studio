import { errorMessage } from '@/shared/api';
import type { WorkspaceSession } from '@/shared/schema';
import { useCallback, useEffect, useState } from 'react';

import type {
  WorkspaceSessionApi,
  WorkspaceSessionAppendInput,
  WorkspaceSessionCrumbInput
} from '../service/workspace-session-api';

type SessionState =
  | { status: 'idle' }
  | { status: 'loading' }
  | { status: 'ready'; session: WorkspaceSession }
  | { status: 'failed'; message: string };

/**
 * Carrega a sessão do projeto e aceita turnos / crumbs depois do Boot.
 * Falha de gravação não apaga o que já está na tela.
 */
export function useWorkspaceSession(
  api: WorkspaceSessionApi | null,
  projectId: string | null,
  sessionId: string | null = null
) {
  const [state, setState] = useState<SessionState>({ status: 'idle' });

  const load = useCallback(async () => {
    if (!api || !projectId) {
      setState({ status: 'idle' });
      return;
    }
    setState({ status: 'loading' });
    try {
      const session = await api.read(projectId, sessionId);
      setState({ status: 'ready', session });
    } catch (cause) {
      setState({ status: 'failed', message: errorMessage(cause, 'Não foi possível abrir a conversa deste projeto.') });
    }
  }, [api, projectId, sessionId]);

  useEffect(() => {
    // Fora do effect síncrono: evita setState em cascata no mesmo tick do React.
    queueMicrotask(() => void load());
  }, [load]);

  // O motor gravou a conversa sozinho (turno de conversa): lê de novo sem passar por "carregando", que esvaziaria a tela.
  // O projeto vem de quem pediu: o pedido pode ter escolhido o projeto no mesmo envio, antes de esta tela saber dele.
  const refresh = useCallback(
    async (target: string) => {
      if (!api) return null;
      try {
        const session = await api.read(target, sessionId);
        setState({ status: 'ready', session });
        return session;
      } catch {
        return null;
      }
    },
    [api, sessionId]
  );

  const append = useCallback(
    async (messages: readonly WorkspaceSessionAppendInput[]) => {
      if (!api || !projectId || messages.length === 0) return null;
      try {
        const session = await api.append(projectId, messages, [], sessionId);
        setState({ status: 'ready', session });
        return session;
      } catch {
        // O Boot já respondeu; a conversa em memória fica até a próxima leitura.
        return null;
      }
    },
    [api, projectId, sessionId]
  );

  const appendCrumbs = useCallback(
    async (crumbs: readonly WorkspaceSessionCrumbInput[]) => {
      if (!api || !projectId || crumbs.length === 0) return null;
      try {
        const session = await api.append(projectId, [], crumbs, sessionId);
        setState({ status: 'ready', session });
        return session;
      } catch {
        // A navegação já aconteceu (ou vai acontecer); a trilha em memória fica até a próxima leitura.
        return null;
      }
    },
    [api, projectId, sessionId]
  );

  return {
    state,
    append,
    appendCrumbs,
    reload: load,
    refresh,
    messages: state.status === 'ready' ? state.session.messages : [],
    crumbs: state.status === 'ready' ? (state.session.crumbs ?? []) : [],
    available: api !== null && projectId !== null
  };
}
