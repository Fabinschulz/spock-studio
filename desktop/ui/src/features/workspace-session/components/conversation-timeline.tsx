import { turnRelationLabel } from '@/features/boot';
import { Skeleton } from '@/shared/components';
import type { WorkspaceSessionCrumb, WorkspaceSessionMessage } from '@/shared/schema';
import { Button } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

import styles from './conversation-timeline.module.scss';

interface ConversationTimelineProps {
  messages: readonly WorkspaceSessionMessage[];
  crumbs?: readonly WorkspaceSessionCrumb[];
  /** Boots desta conversa que recuperam outro (`bootId` → `recoversBootId`). */
  recoveries?: Readonly<Record<string, string | null | undefined>>;
  loading?: boolean;
  /** Abre o Boot correlacionado (detalhe / cartão). */
  onOpenBoot?: (bootId: string) => void;
  /** Reabre a tela guardada no crumb. */
  onOpenCrumb?: (route: string) => void;
  busy?: boolean;
  /** O Boot cujo resultado já está na conversa (em `trailing`): a mensagem dele não oferece o botão "Ver resultado". */
  resultBootId?: string | null;
  /** O pedido que ainda não virou mensagem (a pessoa acabou de enviar e o motor trabalha): aparece como a última fala dela. */
  pendingRequest?: string | null;
  /**
   * A vez atual do Spock, no fim da conversa: o andamento, o que falhou ou o resultado com as partes que a pessoa usa (tarefas,
   * conexão que falta, plano). Fica num lugar só, antes e depois de a sessão guardar a mensagem, para não ser remontada.
   */
  trailing?: ReactNode;
  /**
   * O que acompanha uma resposta que a conversa guardou com as leituras feitas (de onde ela veio). Quem desenha é quem chama,
   * para a vez atual e as antigas falarem do mesmo jeito.
   */
  renderReads?: (message: WorkspaceSessionMessage) => ReactNode;
}

/**
 * O formato da conversa enquanto ela abre: a fala da pessoa (curta, à direita) e a resposta do Spock (linhas), no lugar em que
 * vão aparecer. Decorativo: o rótulo lido pelo leitor de tela é o texto.
 */
function ConversationSkeleton() {
  return (
    <div className={styles.skeleton} role="status">
      <span className="visually-hidden">Abrindo a conversa…</span>
      <div className={styles.skeletonMine}>
        <Skeleton width="55%" height="2.25rem" />
      </div>
      <div className={styles.skeletonTheirs}>
        <Skeleton width="85%" delay={1} />
        <Skeleton width="70%" delay={2} />
        <Skeleton width="40%" delay={3} />
      </div>
    </div>
  );
}

/**
 * Linha do tempo da sessão: texto do usuário, refs de anexos, manchete do Boot e chips das telas
 * abertas, sem misturar com o lock do Harness. Continuação/Retomada marcam multi-turno.
 */
export function ConversationTimeline({
  messages,
  crumbs = [],
  recoveries = {},
  loading,
  onOpenBoot,
  onOpenCrumb,
  busy,
  resultBootId,
  pendingRequest,
  trailing,
  renderReads
}: ConversationTimelineProps) {
  const hasTail = Boolean(pendingRequest) || Boolean(trailing);
  if (loading && messages.length === 0 && crumbs.length === 0 && !hasTail) {
    return <ConversationSkeleton />;
  }
  if (messages.length === 0 && crumbs.length === 0 && !hasTail) return null;

  let bootTurnIndex = 0;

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

      {messages.length > 0 || hasTail ? (
        <ol className={styles.timeline} aria-label="Conversa deste projeto">
          {messages.map((message) => {
            const relation =
              message.role === 'assistant' && message.bootId
                ? turnRelationLabel({
                    recoversBootId: recoveries[message.bootId],
                    bootTurnIndex: bootTurnIndex++
                  })
                : null;
            const attachments = message.attachments ?? [];
            // O cartão do resultado já abre com essa manchete: repeti-la na mensagem seria dizer a mesma frase duas vezes seguidas.
            const resultShown = Boolean(message.bootId) && message.bootId === resultBootId;

            return (
              <li key={message.id} className={styles.turn} data-turn>
                {message.role === 'user' ? (
                  <div className={styles.userTurn}>
                    {message.text ? <p className={styles.user}>{message.text}</p> : null}
                    {attachments.length > 0 ? (
                      <ul className={styles.attachments} aria-label="Anexos desta mensagem">
                        {attachments.map((attachment) => (
                          <li key={attachment.id}>
                            <span className={styles.attachment} title={attachment.mediaType ?? undefined}>
                              {attachment.name}
                            </span>
                          </li>
                        ))}
                      </ul>
                    ) : null}
                  </div>
                ) : (
                  <div className={styles.assistant}>
                    {relation ? (
                      <span className={styles.relation} data-testid="turn-relation">
                        {relation}
                      </span>
                    ) : null}
                    {/* Sem Boot, o texto foi escrito pelo modelo no turno de conversa: é a resposta, não a manchete de um cartão. */}
                    {message.text && !resultShown ? (
                      <p className={message.bootId ? styles.headline : styles.answer}>{message.text}</p>
                    ) : null}
                    {renderReads && !message.bootId && message.tools.length > 0 ? renderReads(message) : null}
                    {message.bootId && onOpenBoot && !resultShown ? (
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
            );
          })}
          {pendingRequest ? (
            <li className={styles.turn} data-turn>
              <div className={styles.userTurn}>
                <p className={styles.user}>{pendingRequest}</p>
              </div>
            </li>
          ) : null}
          {trailing ? (
            <li className={styles.turn} data-turn>
              <div className={styles.assistant}>
                <div className={styles.parts}>{trailing}</div>
              </div>
            </li>
          ) : null}
        </ol>
      ) : null}
    </div>
  );
}
