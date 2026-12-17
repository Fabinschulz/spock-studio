import { ConversationList, type WorkspaceSessionApi } from '@/features/workspace-session';
import { AppIcon, Disclosure, IconAction } from '@/shared/components';
import { DEFAULT_SESSION_ID } from '@/shared/schema';
import { useState, type ReactNode } from 'react';

import { HomeHistory } from '../home-history';

interface HomeHeaderActionsProps {
  /** Há um pedido em andamento: abrir uma conversa nova espera. */
  busy: boolean;
  api: WorkspaceSessionApi | null;
  projectId: string;
  /** A conversa aberta e a versão dela, que diz à lista quando reler. */
  sessionId: string;
  sessionVersion: number | null;
  onNewConversation: () => void;
  onSelectConversation: (sessionId: string) => void;
  /** O conteúdo de "Pedidos anteriores e atividades"; recebe como fechar a gaveta ao escolher algo. */
  renderHistory: (close: () => void) => ReactNode;
}

/** Nova conversa e a gaveta com as conversas do projeto e o que veio antes. */
export function HomeHeaderActions({
  busy,
  api,
  projectId,
  sessionId,
  sessionVersion,
  onNewConversation,
  onSelectConversation,
  renderHistory
}: HomeHeaderActionsProps) {
  const [historyOpen, setHistoryOpen] = useState(false);
  const close = () => setHistoryOpen(false);
  return (
    <>
      <IconAction label="Nova conversa" size="medium" disabled={busy} onClick={onNewConversation}>
        <AppIcon name="newConversation" />
      </IconAction>
      <HomeHistory open={historyOpen} onOpen={() => setHistoryOpen(true)} onClose={close}>
        {api ? (
          <ConversationList
            api={api}
            projectId={projectId}
            currentSessionId={sessionId}
            refreshKey={sessionVersion}
            onSelect={(next) => {
              close();
              onSelectConversation(next);
            }}
            onRemoved={(removed) => {
              if (removed === sessionId) onSelectConversation(DEFAULT_SESSION_ID);
            }}
          />
        ) : null}
        <Disclosure summary="Pedidos anteriores e atividades">{renderHistory(close)}</Disclosure>
      </HomeHistory>
    </>
  );
}
