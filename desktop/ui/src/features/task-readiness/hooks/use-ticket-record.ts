import { errorMessage, type EngineClient } from '@/shared/api';
import type { ReadinessTicketPreview, TaskReadinessView } from '@/shared/schema';
import { useCallback, useState } from 'react';

import { previewTicketComment, registerTicketComment } from '../service/task-readiness-api';

export type TicketRecordPhase =
  | { kind: 'closed' }
  | { kind: 'loading' }
  | { kind: 'preview'; preview: ReadinessTicketPreview }
  | { kind: 'sending'; preview: ReadinessTicketPreview }
  | { kind: 'done' }
  | { kind: 'failed'; message: string; preview: ReadinessTicketPreview | null };

/**
 * Registrar a prontidão no ticket em dois tempos: abrir mostra o texto exato (nada é enviado) e só o botão de confirmar escreve. O motor responde com a visão nova,
 * que diz se o comentário chegou ou falhou; nada aqui tenta de novo sozinho.
 */
export function useTicketRecord(
  client: EngineClient,
  projectId: string,
  taskKey: string,
  onView: (view: TaskReadinessView) => void
) {
  const [phase, setPhase] = useState<TicketRecordPhase>({ kind: 'closed' });

  const open = useCallback(() => {
    setPhase({ kind: 'loading' });
    previewTicketComment(client, projectId, taskKey).then(
      (preview) => setPhase({ kind: 'preview', preview }),
      (error: unknown) =>
        setPhase({ kind: 'failed', message: errorMessage(error, 'Não consegui montar o comentário.'), preview: null })
    );
  }, [client, projectId, taskKey]);

  const close = useCallback(() => setPhase({ kind: 'closed' }), []);

  const confirm = useCallback(() => {
    if (phase.kind !== 'preview') return;
    const { preview } = phase;
    setPhase({ kind: 'sending', preview });
    registerTicketComment(client, projectId, taskKey, preview).then(
      (view) => {
        onView(view);
        const ticket = view.record.ticket;
        setPhase(
          ticket.state === 'registered'
            ? { kind: 'done' }
            : { kind: 'failed', message: ticket.reason ?? 'O comentário não foi confirmado pelo ticket.', preview }
        );
      },
      (error: unknown) =>
        setPhase({ kind: 'failed', message: errorMessage(error, 'Não consegui registrar no ticket.'), preview })
    );
  }, [client, onView, phase, projectId, taskKey]);

  return { phase, open, close, confirm };
}
