import type { UndoFeedback as UndoFeedbackState } from '@/shared/hooks';
import { Button } from '@mariliz/ui-kit';
import { useEffect, useState } from 'react';

import styles from './UndoFeedback.module.scss';

/** Tempo para a pessoa ver e desfazer; passa em silêncio quando ninguém está com o mouse ou o foco no aviso. */
export const UNDO_VISIBLE_MS = 8000;

interface UndoFeedbackProps {
  feedback: Pick<UndoFeedbackState, 'notice' | 'dismiss'>;
}

/**
 * O aviso discreto depois de tirar um item de uma lista, com "Desfazer" enquanto isso ainda é possível. A região fica
 * sempre na página para o leitor de tela anunciar o texto que entra nela.
 */
export function UndoFeedback({ feedback: { notice, dismiss } }: UndoFeedbackProps) {
  const [paused, setPaused] = useState(false);
  const id = notice?.id;

  useEffect(() => {
    if (id === undefined || paused) return;
    const timer = setTimeout(dismiss, UNDO_VISIBLE_MS);
    return () => clearTimeout(timer);
  }, [id, paused, dismiss]);

  const undo = notice?.undo;

  return (
    <div className={styles.region} role="status" aria-live="polite" aria-atomic="true">
      {notice ? (
        <div
          key={notice.id}
          className={styles.notice}
          onMouseEnter={() => setPaused(true)}
          onMouseLeave={() => setPaused(false)}
          onFocus={() => setPaused(true)}
          onBlur={() => setPaused(false)}
        >
          <span className={styles.message}>{notice.message}</span>
          {undo ? (
            <Button
              variant="text"
              size="small"
              onClick={() => {
                dismiss();
                void undo();
              }}
            >
              Desfazer
            </Button>
          ) : null}
          <Button variant="text" color="inherit" size="small" onClick={dismiss}>
            Fechar
          </Button>
        </div>
      ) : null}
    </div>
  );
}
