import type { WorkspaceSessionCrumb, WorkspaceSessionMessage } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';

import styles from './conversation-timeline.module.scss';

interface ConversationTimelineProps {
  messages: readonly WorkspaceSessionMessage[];
  crumbs?: readonly WorkspaceSessionCrumb[];
  loading?: boolean;
  /** Abre o Boot correlacionado (detalhe / cartão). */
  onOpenBoot?: (bootId: string) => void;
  /** Reabre a tela guardada no crumb. */
  onOpenCrumb?: (route: string) => void;
  busy?: boolean;
}

/**
 * Linha do tempo da sessão: texto do usuário, manchete do Boot e chips das telas abertas,
 * sem misturar com o lock do Harness.
 */
export function ConversationTimeline({
  messages,
  crumbs = [],
  loading,
  onOpenBoot,
  onOpenCrumb,
  busy
}: ConversationTimelineProps) {
  if (loading && messages.length === 0 && crumbs.length === 0) {
    return <p className={styles.loading}>Abrindo a conversa…</p>;
  }
  if (messages.length === 0 && crumbs.length === 0) return null;

  return (
    <div className={styles.root}>
      {crumbs.length > 0 ? (
        <ul className={styles.crumbs} aria-label="Telas abertas nesta conversa">
          {crumbs.map((crumb, index) => (
            <li key={`${crumb.at}-${crumb.route}-${index}`}>
              {onOpenCrumb ? (
                <Button
                  className={styles.crumb}
                  variant="outlined"
                  size="small"
                  disabled={busy}
                  onClick={() => onOpenCrumb(crumb.route)}
                >
                  {crumb.label}
                </Button>
              ) : (
                <span className={styles.crumbStatic}>{crumb.label}</span>
              )}
            </li>
          ))}
        </ul>
      ) : null}

      {messages.length > 0 ? (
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
      ) : null}
    </div>
  );
}
