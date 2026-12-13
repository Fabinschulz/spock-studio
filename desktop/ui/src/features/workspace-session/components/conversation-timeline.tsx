import type { WorkspaceSessionMessage } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';

import styles from './conversation-timeline.module.scss';

interface ConversationTimelineProps {
  messages: readonly WorkspaceSessionMessage[];
  loading?: boolean;
  /** Abre o Boot correlacionado (detalhe / cartão). */
  onOpenBoot?: (bootId: string) => void;
  busy?: boolean;
}

/**
 * Linha do tempo da sessão: texto do usuário e manchete do Boot, sem misturar com o lock do Harness.
 */
export function ConversationTimeline({ messages, loading, onOpenBoot, busy }: ConversationTimelineProps) {
  if (loading && messages.length === 0) {
    return <p className={styles.loading}>Abrindo a conversa…</p>;
  }
  if (messages.length === 0) return null;

  return (
    <ol className={styles.timeline} aria-label="Conversa deste projeto">
      {messages.map((message) => (
        <li key={message.id} className={styles.turn}>
          {message.role === 'user' ? (
            <p className={styles.user}>{message.text ?? ''}</p>
          ) : (
            <div className={styles.assistant}>
              {message.text ? <p className={styles.headline}>{message.text}</p> : null}
              {message.bootId && onOpenBoot ? (
                <Button
                  className={styles.open}
                  variant="text"
                  color="inherit"
                  size="small"
                  disabled={busy}
                  onClick={() => onOpenBoot(message.bootId!)}
                >
                  Ver resultado
                </Button>
              ) : null}
            </div>
          )}
        </li>
      ))}
    </ol>
  );
}
